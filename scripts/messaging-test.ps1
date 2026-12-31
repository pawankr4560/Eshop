param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Config', 'Start', 'Migrate', 'Apps', 'Prepare', 'ArmFailure', 'ClearFailure', 'Status', 'Stop', 'Cleanup')]
    [string] $Action,
    [string] $OrderId
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$envFile = Join-Path $repoRoot '.env.messaging-test'
$composeFile = Join-Path $repoRoot 'docker-compose.messaging-test.yml'
$stateDirectory = Join-Path $repoRoot '.artifacts/messaging-test'

if (-not (Test-Path -LiteralPath $envFile -PathType Leaf)) {
    throw 'Create .env.messaging-test from deploy/messaging-test.env.example and replace the placeholders before using this script.'
}

function Invoke-Compose {
    param([string[]] $Arguments)

    & docker compose --env-file $envFile --project-name eshop-messaging-test --file $composeFile @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "Docker Compose command failed with exit code $LASTEXITCODE."
    }
}

function Get-TestPort {
    param([string] $Name, [int] $Default)

    $line = Get-Content -LiteralPath $envFile | Where-Object { $_ -match "^\s*$([regex]::Escape($Name))\s*=" } | Select-Object -Last 1
    if ($null -eq $line) { return $Default }
    $value = ($line -split '=', 2)[1].Trim().Trim('"').Trim("'")
    $port = 0
    if (-not [int]::TryParse($value, [ref] $port) -or $port -lt 1 -or $port -gt 65535) {
        throw "The test port setting $Name is invalid."
    }
    return $port
}

switch ($Action) {
    'Config' {
        Invoke-Compose -Arguments @('--profile', 'migration', '--profile', 'tooling', 'config', '--quiet')
        Write-Output 'Isolated messaging Compose configuration is valid.'
    }
    'Start' {
        Invoke-Compose -Arguments @('up', '-d', 'sqlserver', 'rabbitmq')
    }
    'Migrate' {
        Invoke-Compose -Arguments @('--profile', 'migration', 'run', '--rm', 'migrate')
    }
    'Apps' {
        Invoke-Compose -Arguments @('up', '-d', 'catalog-api', 'identity-api', 'ordering-api', 'inventory-worker', 'payment-worker', 'notification-worker')
    }
    'Prepare' {
        $catalogPort = Get-TestPort -Name 'MESSAGING_TEST_CATALOG_PORT' -Default 15224
        $identityPort = Get-TestPort -Name 'MESSAGING_TEST_IDENTITY_PORT' -Default 16481
        foreach ($health in @(
            "http://127.0.0.1:$catalogPort/health/ready",
            "http://127.0.0.1:$identityPort/health"
        )) {
            try { Invoke-RestMethod -Uri $health -Method Get -TimeoutSec 5 | Out-Null }
            catch { throw 'Isolated Catalog and Identity APIs must be healthy before preparing disposable test data.' }
        }

        $caseId = [Guid]::NewGuid().ToString('N')
        $email = "messaging-test-$caseId@example.test"
        $password = "MessagingTest!$caseId"
        $authBody = @{ email = $email; password = $password } | ConvertTo-Json -Compress
        try {
            $auth = Invoke-RestMethod -Uri "http://127.0.0.1:$identityPort/api/auth/register" `
                -Method Post -ContentType 'application/json' -Body $authBody -TimeoutSec 15
        }
        catch {
            throw 'Could not register the disposable customer in the isolated Identity database.'
        }
        if ([string]::IsNullOrWhiteSpace($auth.accessToken)) {
            throw 'The isolated Identity registration response did not include an access token.'
        }
        try {
            $login = Invoke-RestMethod -Uri "http://127.0.0.1:$identityPort/api/auth/login" `
                -Method Post -ContentType 'application/json' -Body $authBody -TimeoutSec 15
        }
        catch {
            throw 'Could not authenticate the disposable customer against the isolated Identity API.'
        }
        if ([string]::IsNullOrWhiteSpace($login.accessToken)) {
            throw 'The isolated Identity login response did not include an access token.'
        }

        $jwtPayload = $auth.accessToken.Split('.')[1].Replace('-', '+').Replace('_', '/')
        switch ($jwtPayload.Length % 4) {
            2 { $jwtPayload += '==' }
            3 { $jwtPayload += '=' }
            1 { throw 'The isolated Identity API returned an unreadable access token.' }
        }
        $claims = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($jwtPayload)) | ConvertFrom-Json
        $customerIdClaim = $claims.PSObject.Properties['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier']
        $customerId = if ($null -ne $customerIdClaim) { $customerIdClaim.Value } else { $null }
        if ([string]::IsNullOrWhiteSpace([string] $customerId)) {
            throw 'The test customer identifier was missing from the isolated Identity token.'
        }

        $productBody = @{
            name = "Messaging Test Product $caseId"
            description = 'Disposable product for isolated messaging verification.'
            price = 1.23
            stock = 5
        } | ConvertTo-Json -Compress
        try {
            $product = Invoke-RestMethod -Uri "http://127.0.0.1:$catalogPort/api/v2/products" `
                -Method Post -ContentType 'application/json' -Body $productBody -TimeoutSec 15
        }
        catch {
            throw 'Could not create the disposable product in the isolated Catalog database.'
        }

        Invoke-Compose -Arguments @('--profile', 'tooling', 'run', '--rm', 'inventory-stock-provisioner', 'create', [string] $product.id, '5')

        New-Item -ItemType Directory -Path $stateDirectory -Force | Out-Null
        $state = @{
            caseId = $caseId
            email = $email
            password = $password
            customerId = [string] $customerId
            productId = [int] $product.id
            quantity = 1
            unitPrice = [decimal] $product.price
        }
        $statePath = Join-Path $stateDirectory "case-$caseId.json"
        $json = $state | ConvertTo-Json -Depth 3
        [IO.File]::WriteAllText($statePath, $json, [Text.UTF8Encoding]::new($false))
        Write-Output "Disposable customer and product prepared in the isolated stack. State file: $statePath"
    }
    'ArmFailure' {
        $parsedOrderId = [Guid]::Empty
        if (-not [Guid]::TryParse($OrderId, [ref] $parsedOrderId) -or $parsedOrderId -eq [Guid]::Empty) {
            throw 'ArmFailure requires a non-empty isolated test OrderId.'
        }
        $runningWorker = & docker compose --env-file $envFile --project-name eshop-messaging-test --file $composeFile ps --status running -q inventory-worker
        if ($LASTEXITCODE -ne 0) { throw 'Could not check the isolated inventory worker state.' }
        if (-not [string]::IsNullOrWhiteSpace(($runningWorker | Out-String))) {
            throw 'Stop the isolated inventory-worker before creating the order and arming this failure hook.'
        }
        $contents = [IO.File]::ReadAllText($envFile)
        $pattern = '(?m)^INVENTORY_TEST_FAIL_RESERVATION_ORDER_ID=.*$'
        if (-not [regex]::IsMatch($contents, $pattern)) {
            throw 'The isolated environment file is missing INVENTORY_TEST_FAIL_RESERVATION_ORDER_ID.'
        }
        $updated = [regex]::Replace($contents, $pattern, "INVENTORY_TEST_FAIL_RESERVATION_ORDER_ID=$($parsedOrderId.ToString())")
        [IO.File]::WriteAllText($envFile, $updated, [Text.UTF8Encoding]::new($false))
        Invoke-Compose -Arguments @('up', '-d', '--no-deps', '--force-recreate', 'inventory-worker')
        Write-Output 'The isolated reservation failure hook is armed for the supplied test order.'
    }
    'ClearFailure' {
        $contents = [IO.File]::ReadAllText($envFile)
        $pattern = '(?m)^INVENTORY_TEST_FAIL_RESERVATION_ORDER_ID=.*$'
        if (-not [regex]::IsMatch($contents, $pattern)) {
            throw 'The isolated environment file is missing INVENTORY_TEST_FAIL_RESERVATION_ORDER_ID.'
        }
        $updated = [regex]::Replace($contents, $pattern, 'INVENTORY_TEST_FAIL_RESERVATION_ORDER_ID=')
        [IO.File]::WriteAllText($envFile, $updated, [Text.UTF8Encoding]::new($false))
        Invoke-Compose -Arguments @('up', '-d', '--no-deps', '--force-recreate', 'inventory-worker')
        Write-Output 'The isolated reservation failure hook is cleared.'
    }
    'Status' {
        Invoke-Compose -Arguments @('ps')
        Invoke-Compose -Arguments @('exec', '-T', 'rabbitmq', 'rabbitmqctl', 'list_queues', '-p', '/', 'name', 'messages_ready', 'messages_unacknowledged', 'consumers')
    }
    'Stop' {
        Invoke-Compose -Arguments @('stop')
    }
    'Cleanup' {
        Invoke-Compose -Arguments @('down', '--volumes')
        $resolvedRepo = (Resolve-Path -LiteralPath $repoRoot).Path.TrimEnd('\', '/')
        $resolvedState = [IO.Path]::GetFullPath($stateDirectory).TrimEnd('\', '/')
        if (-not $resolvedState.StartsWith($resolvedRepo + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Refusing to remove messaging test state outside the repository artifact directory.'
        }
        if (Test-Path -LiteralPath $stateDirectory) {
            Remove-Item -LiteralPath $stateDirectory -Recurse -Force
        }
        Write-Output 'Removed only the eshop-messaging-test Compose resources and local test state.'
    }
}

$ErrorActionPreference = 'Stop'

$catalogUri = 'http://localhost:5024/api/v1/products'
$ordersUri = 'http://localhost:5270/api/orders'
Add-Type -AssemblyName System.Net.Http
$httpClient = [System.Net.Http.HttpClient]::new()
$secureToken = $null
$catalogResponse = $null
$tokenBuffer = [IntPtr]::Zero
$token = $null
$orderRequest = $null
$orderResponse = $null

try {
    try {
        $catalogResponse = $httpClient.GetAsync($catalogUri).GetAwaiter().GetResult()
    }
    catch {
        throw 'Could not reach the Catalog API at http://localhost:5024. Start Catalog.API and run the script again.'
    }

    $catalogStatus = [int]$catalogResponse.StatusCode
    $catalogBody = $catalogResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    if (-not $catalogResponse.IsSuccessStatusCode) {
        throw "Catalog API returned HTTP $catalogStatus while listing products."
    }

    try {
        $products = ConvertFrom-Json -InputObject $catalogBody
    }
    catch {
        throw 'Catalog API returned a product list that could not be parsed.'
    }

    $product = @($products) |
        Where-Object { $null -ne $_ -and [int]$_.stock -gt 0 } |
        Select-Object -First 1

    if ($null -eq $product) {
        throw 'Catalog API did not return a product with available stock.'
    }

    $productId = [int]$product.id
    $productPrice = [decimal]$product.price
    $availableStock = [int]$product.stock
    $productQuantity = [Math]::Min(1, $availableStock)
    $formattedPrice = $productPrice.ToString('0.00', [Globalization.CultureInfo]::InvariantCulture)
    Write-Output "Using Catalog product: $($product.name) (ID $productId), unit price $formattedPrice, stock $availableStock, quantity $productQuantity."

    if (-not [string]::IsNullOrWhiteSpace($env:ESHOP_ACCESS_TOKEN)) {
        $token = $env:ESHOP_ACCESS_TOKEN
    }
    else {
        $secureToken = Read-Host -Prompt 'Enter an existing JWT access token' -AsSecureString
        if ($secureToken.Length -eq 0) {
            throw 'A JWT access token is required.'
        }

        $tokenBuffer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureToken)
        $token = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($tokenBuffer)
    }

    $httpClient.DefaultRequestHeaders.Authorization = [System.Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $token)

    $requestBody = @{
        shippingAddress = @{
            fullName = 'Outbox Smoke Test'
            addressLine = '100 Test Street'
            city = 'Test City'
            state = 'Test State'
            country = 'Test Country'
            postalCode = '00000'
        }
        items = @(
            @{
                productId = $productId
                quantity = $productQuantity
            }
        )
    } | ConvertTo-Json -Depth 5

    $orderRequest = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::Post,
        $ordersUri)
    $orderRequest.Content = [System.Net.Http.StringContent]::new(
        $requestBody,
        [System.Text.Encoding]::UTF8,
        'application/json')

    try {
        $orderResponse = $httpClient.SendAsync($orderRequest).GetAwaiter().GetResult()
    }
    catch {
        throw 'Could not reach the Ordering API at http://localhost:5270.'
    }

    $statusCode = [int]$orderResponse.StatusCode
    $responseBody = $orderResponse.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    Write-Output "HTTP status: $statusCode"

    if ($orderResponse.IsSuccessStatusCode) {
        try {
            $createdOrder = $responseBody | ConvertFrom-Json
            if ($createdOrder.orderId) {
                Write-Output "Created Order ID: $($createdOrder.orderId)"
            }
        }
        catch {
            Write-Output 'Created Order ID: unavailable in the response body.'
        }
    }

    Write-Output 'Response body:'
    Write-Output $responseBody
}
finally {
    if ($null -ne $catalogResponse) { $catalogResponse.Dispose() }
    if ($null -ne $orderResponse) { $orderResponse.Dispose() }
    if ($null -ne $orderRequest) { $orderRequest.Dispose() }
    if ($null -ne $httpClient) { $httpClient.Dispose() }
    if ($tokenBuffer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($tokenBuffer)
    }
    $token = $null
    if ($null -ne $secureToken) { $secureToken.Dispose() }
}

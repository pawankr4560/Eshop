# Isolated messaging test environment

This stack has its own SQL Server container, RabbitMQ container, bridge network
and named volumes. It does not reference or join the normal `eshop-data`,
`eshop-edge`, or `eshop-rabbitmq-local` networks. SQL Server and RabbitMQ have
no host-published ports. Catalog, Identity and Ordering are reachable from the
host only through loopback ports for test-data preparation and later order
testing.

The migration runner always migrates all eight contexts. The isolated stack
therefore assigns every context an `EShopMessagingTest*` database name. The
relevant test services use only the matching Catalog, Identity, Ordering,
Inventory, Payment and Notification databases. Identity is included to create
a disposable customer. Marketing and Locations receive isolated databases
because the existing runner requires their connection strings; their APIs are
not started.

## One-time local setup

From the repository root:

```powershell
Copy-Item deploy/messaging-test.env.example .env.messaging-test -NoClobber
```

Replace the placeholders with strong, test-only local values. The root
`.gitignore` excludes `.env.messaging-test`; do not put development or
production credentials in it. The test JWT issuer, audience and signing key
are used only by the isolated Identity and Ordering containers.

## Start and prepare

```powershell
.\scripts\messaging-test.ps1 -Action Config
.\scripts\messaging-test.ps1 -Action Start
.\scripts\messaging-test.ps1 -Action Migrate
.\scripts\messaging-test.ps1 -Action Apps
.\scripts\messaging-test.ps1 -Action Prepare
```

`Prepare` registers a uniquely named disposable customer in isolated Identity,
creates a uniquely named product in isolated Catalog, and uses the existing
stock-provisioning utility to create matching isolated Inventory stock. It
stores test-only login data and IDs under the ignored
`.artifacts/messaging-test` directory and does not create an order or publish a
message. The state file is local test data and must not be copied into source
control or shared deployment assets.

Default host ports are Catalog `15224`, Identity `16481`, and Ordering `15270`,
all bound to `127.0.0.1`. Override them in `.env.messaging-test` if occupied.

## Payment and failure simulation

Payment.Worker uses the existing `PaymentAuthorizationProcessor`, which stores
a local simulated result and does not configure a payment provider. The test
stack sets `PaymentSimulation:DeclinePayments` to `false` by default; set
`MESSAGING_TEST_DECLINE_PAYMENTS=true` only when a controlled decline scenario
is intended.

The existing `Inventory:SimulateFailureForOrderId` hook fails the separate
`order.created` logging consumer. For deterministic reservation-command retry
and DLQ coverage, the isolated worker has a second hook:
`Inventory:SimulateReservationFailureForOrderId`. It is empty by default,
requires the isolated `ASPNETCORE_ENVIRONMENT=MessagingTest`, and matches one
exact order ID.
The hook throws before the reservation processor runs and only for reservation
requests, so it cannot reserve or decrement stock for the targeted failure.
Do not set it in the normal development Compose file or production.

For the later retry/DLQ run, stop the isolated inventory worker before creating
the order so the reservation command remains queued. After the Ordering API
returns that test order ID, arm the targeted hook:

```powershell
docker compose --env-file .env.messaging-test --project-name eshop-messaging-test -f docker-compose.messaging-test.yml stop inventory-worker
.\scripts\messaging-test.ps1 -Action ArmFailure -OrderId '<test-order-guid>'
```

The helper refuses to arm while the worker is running, changes only the
test-only environment file, and recreates only the isolated Inventory Worker.
After verifying its retry and DLQ records, clear the hook with
`.\scripts\messaging-test.ps1 -Action ClearFailure`. No test message is sent
by the setup commands above.

## Inspect and stop

```powershell
.\scripts\messaging-test.ps1 -Action Status
.\scripts\messaging-test.ps1 -Action Stop
```

`Status` reports only this project’s containers and queues. `Stop` preserves
its test databases and RabbitMQ state so a later run can inspect or resume it.

## Remove only isolated test resources

```powershell
.\scripts\messaging-test.ps1 -Action Cleanup
```

This runs `docker compose --project-name eshop-messaging-test --file
docker-compose.messaging-test.yml down --volumes` and removes only the
`.artifacts/messaging-test` state directory. It does not run `volume prune`,
`system prune`, broad container deletion, or commands against the normal
Compose project. It removes the isolated SQL Server and RabbitMQ volumes, so
use it only after the test results are no longer needed.

## Topology and database names

All messaging services connect to the isolated `rabbitmq:5672` service. The
separate broker instance has its own `/` virtual host, credentials, durable
exchanges, queues, retry queues and DLQs. The exchanges and queue names use a
`messaging-test` prefix. The existing production-like broker instance and its
queues are not joined by any test container.

The existing Inventory worker binds both its order-created queue and Saga
command queue to the same configured Inventory dead-letter exchange/routing
key. Accordingly, both paths use the isolated
`messaging-test.inventory.order-created.dlq` queue; a retry test should inspect
the message type and retry headers there rather than assume a separate Saga
DLQ exists.

Dedicated databases are `EShopMessagingTestCatalog`, `EShopMessagingTestIdentity`,
`EShopMessagingTestOrdering`, `EShopMessagingTestInventory`,
`EShopMessagingTestPayment`, `EShopMessagingTestNotification`,
`EShopMessagingTestMarketing`, and `EShopMessagingTestLocations`. The SQL data
and broker state use volumes named `eshop-messaging-test-sqlserver-data` and
`eshop-messaging-test-rabbitmq-data`.

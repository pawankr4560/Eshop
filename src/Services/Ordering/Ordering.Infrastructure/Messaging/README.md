# Ordering transactional outbox

Order creation writes the order and its `OrderCreatedIntegrationEvent` outbox row in one OrderingDB transaction. The background publisher marks a row processed only after RabbitMQ publisher confirmation.

The database commit and RabbitMQ confirmation cannot be one distributed atomic transaction. If RabbitMQ confirms and the process crashes before the processed marker is committed, the row will be published again after its claim expires. Delivery is therefore at least once; downstream consumers must deduplicate using the stable `EventId`.

Publisher instances claim a row with an atomic conditional update and a renewable lease. This prevents concurrent instances from publishing the same unexpired claim. If a process stops unexpectedly, the lease expires and the row becomes eligible again.

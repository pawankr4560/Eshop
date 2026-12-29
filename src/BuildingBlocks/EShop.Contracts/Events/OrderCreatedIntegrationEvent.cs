namespace EShop.Contracts.Events;

/// <summary>Describes an order that was created and is available to other services.</summary>
public sealed record OrderCreatedIntegrationEvent
{
    public const int CurrentSchemaVersion = 1;

    public Guid EventId { get; }

    public Guid OrderId { get; }

    public string CustomerId { get; }

    public decimal TotalAmount { get; }

    public IReadOnlyList<OrderItemCreatedIntegrationEvent> Items { get; }

    public DateTimeOffset OccurredAtUtc { get; }

    public int SchemaVersion { get; }

    public OrderCreatedIntegrationEvent(
        Guid eventId,
        Guid orderId,
        string customerId,
        decimal totalAmount,
        IEnumerable<OrderItemCreatedIntegrationEvent> items,
        DateTimeOffset occurredAtUtc,
        int schemaVersion = CurrentSchemaVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentNullException.ThrowIfNull(items);

        EventId = eventId;
        OrderId = orderId;
        CustomerId = customerId;
        TotalAmount = totalAmount;
        Items = Array.AsReadOnly(items.ToArray());
        OccurredAtUtc = occurredAtUtc;
        SchemaVersion = schemaVersion;
    }
}

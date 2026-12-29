namespace EShop.Contracts.Events;

/// <summary>Describes one product and its quantity in an order-created event.</summary>
public sealed record OrderItemCreatedIntegrationEvent(int ProductId, int Quantity);

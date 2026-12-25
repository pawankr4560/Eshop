namespace Ordering.Application.DTOs;

public sealed class CreateOrderRequest
{
    public AddressRequest? ShippingAddress { get; init; }

    public IReadOnlyCollection<CreateOrderItemRequest>? Items { get; init; }
}

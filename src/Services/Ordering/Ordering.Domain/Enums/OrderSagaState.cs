namespace Ordering.Domain.Enums;

public enum OrderSagaState
{
    AwaitingInventoryReservation,
    AwaitingPayment,
    AwaitingOrderConfirmation,
    CompensatingInventory,
    CompensatingPayment,
    Completed,
    Cancelled,
    NeedsAttention
}

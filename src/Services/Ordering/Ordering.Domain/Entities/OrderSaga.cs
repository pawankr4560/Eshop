using Ordering.Domain.Enums;

namespace Ordering.Domain.Entities;

public sealed class OrderSaga
{
    private const int MaximumErrorLength = 4000;

    private OrderSaga()
    {
    }

    private OrderSaga(Guid sagaId, Guid orderId, Guid reservationId, Guid paymentAttemptId, DateTimeOffset nowUtc)
    {
        RequireId(sagaId, nameof(sagaId));
        RequireId(orderId, nameof(orderId));
        RequireId(reservationId, nameof(reservationId));
        RequireId(paymentAttemptId, nameof(paymentAttemptId));
        RequireUtc(nowUtc, nameof(nowUtc));

        SagaId = sagaId;
        OrderId = orderId;
        ReservationId = reservationId;
        PaymentAttemptId = paymentAttemptId;
        State = OrderSagaState.AwaitingInventoryReservation;
        CreatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    public Guid SagaId { get; private set; }

    public Guid OrderId { get; private set; }

    public OrderSagaState State { get; private set; }

    public Guid ReservationId { get; private set; }

    public Guid PaymentAttemptId { get; private set; }

    public bool CancellationRequested { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public string? LastError { get; private set; }

    public int RetryCount { get; private set; }

    public DateTimeOffset? NextAttemptAtUtc { get; private set; }

    public OrderSagaState? RecoveryState { get; private set; }

    public DateTimeOffset? RecoveredAtUtc { get; private set; }

    /// <summary>Application-managed optimistic concurrency version.</summary>
    public long Version { get; private set; }

    public static OrderSaga Start(Guid orderId, Guid reservationId, Guid paymentAttemptId, DateTimeOffset nowUtc) =>
        new(Guid.NewGuid(), orderId, reservationId, paymentAttemptId, nowUtc);

    public void RequestCancellation(DateTimeOffset nowUtc)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        if (State == OrderSagaState.Cancelled || CancellationRequested)
            return;
        if (State == OrderSagaState.NeedsAttention)
            throw new InvalidOperationException("A Saga needing attention cannot accept a cancellation request.");

        if (State is OrderSagaState.AwaitingOrderConfirmation or OrderSagaState.Completed)
        {
            CancellationRequested = true;
            TransitionTo(OrderSagaState.CompensatingPayment, nowUtc);
            return;
        }

        CancellationRequested = true;
        Touch(nowUtc);
    }

    public void RecordInventoryReservationSucceeded(Guid reservationId, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.AwaitingInventoryReservation);
        RequireMatchingOperationId(reservationId, ReservationId, nameof(reservationId));
        TransitionTo(
            CancellationRequested ? OrderSagaState.CompensatingInventory : OrderSagaState.AwaitingPayment,
            nowUtc);
    }

    public void RecordInventoryReservationFailed(Guid reservationId, string failure, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.AwaitingInventoryReservation);
        RequireMatchingOperationId(reservationId, ReservationId, nameof(reservationId));
        TransitionTo(OrderSagaState.Cancelled, nowUtc, failure);
    }

    public void RecordPaymentAuthorizationSucceeded(Guid paymentAttemptId, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.AwaitingPayment);
        RequireMatchingOperationId(paymentAttemptId, PaymentAttemptId, nameof(paymentAttemptId));
        TransitionTo(
            CancellationRequested ? OrderSagaState.CompensatingPayment : OrderSagaState.AwaitingOrderConfirmation,
            nowUtc);
    }

    /// <summary>Completes the Saga only after payment authorization and Order confirmation both succeeded.</summary>
    public void RecordOrderConfirmed(DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.AwaitingOrderConfirmation);
        TransitionTo(OrderSagaState.Completed, nowUtc);
    }

    public void RecordOrderConfirmationFailed(string failure, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.AwaitingOrderConfirmation);
        TransitionTo(OrderSagaState.CompensatingPayment, nowUtc, failure);
    }

    public void RecordPaymentAuthorizationFailed(Guid paymentAttemptId, string failure, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.AwaitingPayment);
        RequireMatchingOperationId(paymentAttemptId, PaymentAttemptId, nameof(paymentAttemptId));
        TransitionTo(OrderSagaState.CompensatingInventory, nowUtc, failure);
    }

    public void RecordPaymentRefunded(Guid paymentAttemptId, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.CompensatingPayment);
        RequireMatchingOperationId(paymentAttemptId, PaymentAttemptId, nameof(paymentAttemptId));
        TransitionTo(OrderSagaState.CompensatingInventory, nowUtc);
    }

    public void RecordPaymentRefundFailed(Guid paymentAttemptId, string failure, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.CompensatingPayment);
        RequireMatchingOperationId(paymentAttemptId, PaymentAttemptId, nameof(paymentAttemptId));
        TransitionTo(OrderSagaState.NeedsAttention, nowUtc, failure);
    }

    public void RecordInventoryReleased(Guid reservationId, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.CompensatingInventory);
        RequireMatchingOperationId(reservationId, ReservationId, nameof(reservationId));
        TransitionTo(OrderSagaState.Cancelled, nowUtc);
    }

    public void RecordInventoryReleaseFailed(Guid reservationId, string failure, DateTimeOffset nowUtc)
    {
        EnsureState(OrderSagaState.CompensatingInventory);
        RequireMatchingOperationId(reservationId, ReservationId, nameof(reservationId));
        TransitionTo(OrderSagaState.NeedsAttention, nowUtc, failure);
    }

    public void ScheduleRetry(string error, DateTimeOffset nextAttemptAtUtc, DateTimeOffset nowUtc)
    {
        EnsureActive();
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        RequireUtc(nextAttemptAtUtc, nameof(nextAttemptAtUtc));
        RequireUtc(nowUtc, nameof(nowUtc));
        if (nextAttemptAtUtc < nowUtc)
            throw new ArgumentOutOfRangeException(nameof(nextAttemptAtUtc), "Next attempt cannot be earlier than now.");

        RetryCount = checked(RetryCount + 1);
        LastError = Truncate(error);
        NextAttemptAtUtc = nextAttemptAtUtc;
        Touch(nowUtc);
    }

    public void MarkNeedsAttention(string error, DateTimeOffset nowUtc)
    {
        EnsureActive();
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        TransitionTo(OrderSagaState.NeedsAttention, nowUtc, error);
    }

    public void RecoverFromNeedsAttention(DateTimeOffset recoveredAtUtc)
    {
        EnsureState(OrderSagaState.NeedsAttention);
        RequireUtc(recoveredAtUtc, nameof(recoveredAtUtc));
        if (RecoveryState is null || RecoveryState is OrderSagaState.Completed or OrderSagaState.Cancelled or OrderSagaState.NeedsAttention)
            throw new InvalidOperationException("Saga has no valid state to resume.");

        State = RecoveryState.Value;
        RecoveryState = null;
        RecoveredAtUtc = recoveredAtUtc;
        RetryCount = 0;
        NextAttemptAtUtc = null;
        LastError = null;
        Touch(recoveredAtUtc);
    }

    private void TransitionTo(OrderSagaState state, DateTimeOffset nowUtc, string? error = null)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        RecoveryState = state == OrderSagaState.NeedsAttention ? State : null;
        State = state;
        LastError = error is null ? null : Truncate(error);
        NextAttemptAtUtc = null;
        Touch(nowUtc);
    }

    private void Touch(DateTimeOffset nowUtc)
    {
        UpdatedAtUtc = nowUtc;
        Version = checked(Version + 1);
    }

    private void EnsureState(OrderSagaState expected)
    {
        if (State != expected)
            throw new InvalidOperationException($"Saga must be in {expected} state, but is in {State}.");
    }

    private void EnsureActive()
    {
        if (State is OrderSagaState.Completed or OrderSagaState.Cancelled or OrderSagaState.NeedsAttention)
            throw new InvalidOperationException("A terminal Saga cannot schedule retries or change state.");
    }

    private static void RequireId(Guid value, string parameterName)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("Identifier must not be empty.", parameterName);
    }

    private static void RequireUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
            throw new ArgumentException("Timestamp must use UTC (offset zero).", parameterName);
    }

    private static void RequireMatchingOperationId(Guid supplied, Guid expected, string parameterName)
    {
        RequireId(supplied, parameterName);
        if (supplied != expected)
            throw new InvalidOperationException("Result operation ID does not match this Saga.");
    }

    private static string Truncate(string value) =>
        value.Length <= MaximumErrorLength ? value : value[..MaximumErrorLength];
}

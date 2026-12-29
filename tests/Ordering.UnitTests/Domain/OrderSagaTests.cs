using Ordering.Domain.Entities;
using Ordering.Domain.Enums;
using Xunit;

namespace Ordering.UnitTests.Domain;

public sealed class OrderSagaTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid OrderId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ReservationId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid PaymentAttemptId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public void Start_CreatesSagaAwaitingInventoryWithStableOperationIds()
    {
        var saga = Start();

        Assert.NotEqual(Guid.Empty, saga.SagaId);
        Assert.Equal(OrderId, saga.OrderId);
        Assert.Equal(ReservationId, saga.ReservationId);
        Assert.Equal(PaymentAttemptId, saga.PaymentAttemptId);
        Assert.Equal(OrderSagaState.AwaitingInventoryReservation, saga.State);
        Assert.Equal(Now, saga.CreatedAtUtc);
        Assert.Equal(Now, saga.UpdatedAtUtc);
        Assert.Equal(0, saga.Version);
    }

    [Fact]
    public void SuccessfulReservationAndPayment_CompleteSagaAndIncrementVersionForEachMutation()
    {
        var saga = Start();

        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        Assert.Equal(OrderSagaState.AwaitingPayment, saga.State);
        Assert.Equal(1, saga.Version);
        saga.RecordPaymentAuthorizationSucceeded(PaymentAttemptId, Now.AddSeconds(2));
        Assert.Equal(OrderSagaState.AwaitingOrderConfirmation, saga.State);
        saga.RecordOrderConfirmed(Now.AddSeconds(3));

        Assert.Equal(OrderSagaState.Completed, saga.State);
        Assert.Equal(3, saga.Version);
    }

    [Fact]
    public void ReservationFailure_CancelsSaga()
    {
        var saga = Start();
        saga.RecordInventoryReservationFailed(ReservationId, "OUT_OF_STOCK", Now.AddSeconds(1));

        Assert.Equal(OrderSagaState.Cancelled, saga.State);
        Assert.Equal("OUT_OF_STOCK", saga.LastError);
    }

    [Fact]
    public void PaymentFailure_CompensatesInventoryThenCancels()
    {
        var saga = Start();
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        saga.RecordPaymentAuthorizationFailed(PaymentAttemptId, "DECLINED", Now.AddSeconds(2));
        Assert.Equal(OrderSagaState.CompensatingInventory, saga.State);

        saga.RecordInventoryReleased(ReservationId, Now.AddSeconds(3));
        Assert.Equal(OrderSagaState.Cancelled, saga.State);
    }

    [Fact]
    public void OrderConfirmationFailure_RefundsAuthorizedPaymentBeforeInventoryRelease()
    {
        var saga = Start();
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        saga.RecordPaymentAuthorizationSucceeded(PaymentAttemptId, Now.AddSeconds(2));
        saga.RecordOrderConfirmationFailed("ORDER_CONFIRMATION_CONFLICT", Now.AddSeconds(3));
        Assert.Equal(OrderSagaState.CompensatingPayment, saga.State);

        saga.RecordPaymentRefunded(PaymentAttemptId, Now.AddSeconds(4));
        saga.RecordInventoryReleased(ReservationId, Now.AddSeconds(5));
        Assert.Equal(OrderSagaState.Cancelled, saga.State);
    }

    [Fact]
    public void CompletedCancellation_RefundsAndReleasesBeforeBecomingCancelled()
    {
        var saga = CompleteSaga();
        saga.RequestCancellation(Now.AddSeconds(3));
        Assert.Equal(OrderSagaState.CompensatingPayment, saga.State);
        var compensationVersion = saga.Version;
        saga.RequestCancellation(Now.AddSeconds(4));
        Assert.Equal(compensationVersion, saga.Version);
        Assert.Equal(OrderSagaState.CompensatingPayment, saga.State);

        saga.RecordPaymentRefunded(PaymentAttemptId, Now.AddSeconds(5));
        Assert.Equal(OrderSagaState.CompensatingInventory, saga.State);
        saga.RecordInventoryReleased(ReservationId, Now.AddSeconds(6));
        Assert.Equal(OrderSagaState.Cancelled, saga.State);
    }

    [Fact]
    public void CancellationWhileReservationIsPending_ReleasesInventoryAfterSuccess()
    {
        var saga = Start();
        saga.RequestCancellation(Now.AddSeconds(1));
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(2));

        Assert.True(saga.CancellationRequested);
        Assert.Equal(OrderSagaState.CompensatingInventory, saga.State);
    }

    [Fact]
    public void RepeatedCancellation_IsIdempotent()
    {
        var saga = Start();
        saga.RequestCancellation(Now.AddSeconds(1));
        var version = saga.Version;
        var updatedAt = saga.UpdatedAtUtc;

        saga.RequestCancellation(Now.AddSeconds(2));

        Assert.True(saga.CancellationRequested);
        Assert.Equal(version, saga.Version);
        Assert.Equal(updatedAt, saga.UpdatedAtUtc);
    }

    [Fact]
    public void CancelledSaga_IsTerminal()
    {
        var saga = Start();
        saga.RecordInventoryReservationFailed(ReservationId, "OUT_OF_STOCK", Now.AddSeconds(1));
        var version = saga.Version;

        saga.RequestCancellation(Now.AddSeconds(2));
        Assert.Equal(version, saga.Version);
        Assert.Throws<InvalidOperationException>(() => saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(3)));
        Assert.Throws<InvalidOperationException>(() => saga.ScheduleRetry("retry", Now.AddMinutes(1), Now.AddSeconds(3)));
    }

    [Fact]
    public void CompensationFailure_CanRecoverToPreviousCompensationState()
    {
        var saga = Start();
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        saga.RecordPaymentAuthorizationFailed(PaymentAttemptId, "DECLINED", Now.AddSeconds(2));
        saga.RecordInventoryReleaseFailed(ReservationId, "TEMPORARY_FAILURE", Now.AddSeconds(3));
        Assert.Equal(OrderSagaState.NeedsAttention, saga.State);

        var recoveredAt = Now.AddMinutes(1);
        saga.RecoverFromNeedsAttention(recoveredAt);

        Assert.Equal(OrderSagaState.CompensatingInventory, saga.State);
        Assert.Equal(recoveredAt, saga.RecoveredAtUtc);
        Assert.Null(saga.NextAttemptAtUtc);
        Assert.Null(saga.LastError);
        Assert.Equal(0, saga.RetryCount);
        Assert.Equal(ReservationId, saga.ReservationId);
        Assert.Equal(PaymentAttemptId, saga.PaymentAttemptId);
    }

    [Fact]
    public void PaymentRefundFailure_RecoversToPaymentCompensation()
    {
        var saga = CompleteSaga();
        saga.RequestCancellation(Now.AddSeconds(3));
        saga.RecordPaymentRefundFailed(PaymentAttemptId, "TEMPORARY_FAILURE", Now.AddSeconds(4));
        Assert.Equal(OrderSagaState.NeedsAttention, saga.State);

        saga.RecoverFromNeedsAttention(Now.AddMinutes(1));

        Assert.Equal(OrderSagaState.CompensatingPayment, saga.State);
        Assert.Equal(ReservationId, saga.ReservationId);
        Assert.Equal(PaymentAttemptId, saga.PaymentAttemptId);
    }

    [Fact]
    public void NeedsAttentionRecovery_RejectsWrongStateAndNonUtcTime()
    {
        var activeSaga = Start();
        Assert.Throws<InvalidOperationException>(() => activeSaga.RecoverFromNeedsAttention(Now));

        var saga = Start();
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        saga.RecordPaymentAuthorizationFailed(PaymentAttemptId, "DECLINED", Now.AddSeconds(2));
        saga.RecordInventoryReleaseFailed(ReservationId, "TEMPORARY_FAILURE", Now.AddSeconds(3));
        Assert.Throws<ArgumentException>(() => saga.RecoverFromNeedsAttention(Now.ToOffset(TimeSpan.FromHours(1))));
        Assert.Equal(OrderSagaState.NeedsAttention, saga.State);
    }

    [Fact]
    public void NeedsAttentionRecovery_ResetsRetryScheduleAndIncrementsVersion()
    {
        var saga = Start();
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        saga.RecordPaymentAuthorizationFailed(PaymentAttemptId, "DECLINED", Now.AddSeconds(2));
        saga.ScheduleRetry("first retry failed", Now.AddMinutes(1), Now.AddSeconds(3));
        saga.MarkNeedsAttention("retry policy exhausted", Now.AddSeconds(4));
        var priorVersion = saga.Version;

        saga.RecoverFromNeedsAttention(Now.AddMinutes(2));

        Assert.Equal(priorVersion + 1, saga.Version);
        Assert.Equal(0, saga.RetryCount);
        Assert.Null(saga.NextAttemptAtUtc);
    }

    [Fact]
    public void MismatchedOperationIds_AreRejectedWithoutChangingSaga()
    {
        var saga = Start();
        var beforeVersion = saga.Version;
        Assert.Throws<InvalidOperationException>(() => saga.RecordInventoryReservationSucceeded(Guid.NewGuid(), Now.AddSeconds(1)));
        Assert.Equal(beforeVersion, saga.Version);
        Assert.Equal(OrderSagaState.AwaitingInventoryReservation, saga.State);

        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        beforeVersion = saga.Version;
        Assert.Throws<InvalidOperationException>(() => saga.RecordPaymentAuthorizationSucceeded(Guid.NewGuid(), Now.AddSeconds(2)));
        Assert.Equal(beforeVersion, saga.Version);
        Assert.Equal(OrderSagaState.AwaitingPayment, saga.State);

        saga.RecordPaymentAuthorizationSucceeded(PaymentAttemptId, Now.AddSeconds(3));
        saga.RequestCancellation(Now.AddSeconds(4));
        beforeVersion = saga.Version;
        Assert.Throws<InvalidOperationException>(() => saga.RecordPaymentRefunded(Guid.NewGuid(), Now.AddSeconds(5)));
        Assert.Equal(beforeVersion, saga.Version);
        Assert.Equal(OrderSagaState.CompensatingPayment, saga.State);
    }

    [Fact]
    public void InvalidOrOutOfOrderTransitions_AreRejected()
    {
        var saga = Start();

        Assert.Throws<InvalidOperationException>(() => saga.RecordPaymentAuthorizationSucceeded(PaymentAttemptId, Now));
        Assert.Throws<InvalidOperationException>(() => saga.RecordInventoryReleased(ReservationId, Now));
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        Assert.Throws<InvalidOperationException>(() => saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(2)));
        saga.RecordPaymentAuthorizationSucceeded(PaymentAttemptId, Now.AddSeconds(3));
        Assert.Throws<InvalidOperationException>(() => saga.RecordPaymentAuthorizationFailed(PaymentAttemptId, "DECLINED", Now.AddSeconds(4)));
        saga.RecordOrderConfirmed(Now.AddSeconds(5));
        Assert.Throws<InvalidOperationException>(() => saga.ScheduleRetry("late", Now.AddMinutes(1), Now.AddSeconds(6)));
    }

    [Fact]
    public void Start_RejectsEmptyIdsAndNonUtcTime()
    {
        Assert.Throws<ArgumentException>(() => OrderSaga.Start(Guid.Empty, ReservationId, PaymentAttemptId, Now));
        Assert.Throws<ArgumentException>(() => OrderSaga.Start(OrderId, Guid.Empty, PaymentAttemptId, Now));
        Assert.Throws<ArgumentException>(() => OrderSaga.Start(OrderId, ReservationId, Guid.Empty, Now));
        Assert.Throws<ArgumentException>(() => OrderSaga.Start(OrderId, ReservationId, PaymentAttemptId, Now.ToOffset(TimeSpan.FromHours(1))));
    }

    private static OrderSaga Start() => OrderSaga.Start(OrderId, ReservationId, PaymentAttemptId, Now);

    private static OrderSaga CompleteSaga()
    {
        var saga = Start();
        saga.RecordInventoryReservationSucceeded(ReservationId, Now.AddSeconds(1));
        saga.RecordPaymentAuthorizationSucceeded(PaymentAttemptId, Now.AddSeconds(2));
        saga.RecordOrderConfirmed(Now.AddSeconds(3));
        return saga;
    }
}

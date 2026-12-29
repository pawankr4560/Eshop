using System.Text.Json;
using EShop.Contracts.Events;
using Xunit;

namespace Ordering.UnitTests.Contracts;

public sealed class SagaIntegrationContractTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OrderId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OperationId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset OccurredAtUtc = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void InventoryReservationItem_RejectsInvalidProductIdAndQuantity()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new InventoryReservationItem(0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InventoryReservationItem(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InventoryReservationItem(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InventoryReservationItem(1, -1));
    }

    [Fact]
    public void ReservationRequest_RejectsDuplicateProductIds()
    {
        var items = new[] { new InventoryReservationItem(10, 1), new InventoryReservationItem(10, 2) };

        Assert.Throws<ArgumentException>(() => new InventoryReservationRequestedIntegrationEvent(
            EventId, OrderId, OperationId, items, OccurredAtUtc));
    }

    [Fact]
    public void AllSagaEvents_RejectEmptyEventOrderAndOperationIds()
    {
        foreach (var create in EventFactories())
        {
            Assert.Throws<ArgumentException>(() => MakeEvent(create, Guid.Empty, OrderId, OperationId));
            Assert.Throws<ArgumentException>(() => MakeEvent(create, EventId, Guid.Empty, OperationId));
            Assert.Throws<ArgumentException>(() => MakeEvent(create, EventId, OrderId, Guid.Empty));
        }
    }

    [Fact]
    public void AllSagaEvents_RejectNonPositiveSchemaVersionAndNonUtcTimestamp()
    {
        foreach (var create in EventFactories())
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => MakeEvent(create, EventId, OrderId, OperationId, schemaVersion: 0));
            Assert.Throws<ArgumentException>(() => MakeEvent(
                create,
                EventId,
                OrderId,
                OperationId,
                occurredAtUtc: new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.FromHours(1))));
        }
    }

    [Fact]
    public void PaymentEvents_NormalizeCurrencyAndRejectInvalidCurrency()
    {
        foreach (var create in PaymentEventFactories())
        {
            var normalized = create("usd");
            Assert.Equal("USD", GetCurrency(normalized));
            Assert.Throws<ArgumentException>(() => create("US"));
            Assert.Throws<ArgumentException>(() => create("U$D"));
            Assert.Throws<ArgumentException>(() => create("ZZZ"));
            Assert.Throws<ArgumentException>(() => create("   "));
        }
    }

    [Fact]
    public void PaymentEvents_RejectNonPositiveAmounts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentAuthorizationRequestedIntegrationEvent(
            EventId, OrderId, OperationId, 0m, "USD", OccurredAtUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentAuthorizationSucceededIntegrationEvent(
            EventId, OrderId, OperationId, 0m, "USD", OccurredAtUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentRefundRequestedIntegrationEvent(
            EventId, OrderId, OperationId, 0m, "USD", OccurredAtUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentRefundedIntegrationEvent(
            EventId, OrderId, OperationId, 0m, "USD", OccurredAtUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PaymentRefundFailedIntegrationEvent(
            EventId, OrderId, OperationId, 0m, "USD", "DECLINED", null, OccurredAtUtc));
    }

    [Fact]
    public void SagaEvents_KeepJsonRoundTripCompatibility()
    {
        foreach (var value in EventFactories().Select(create => MakeEvent(create, EventId, OrderId, OperationId)))
        {
            var json = JsonSerializer.Serialize(value, value.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var deserialized = JsonSerializer.Deserialize(json, value.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(deserialized);
        }

        var reservation = new InventoryReservationRequestedIntegrationEvent(
            EventId,
            OrderId,
            OperationId,
            [new InventoryReservationItem(10, 2)],
            OccurredAtUtc);
        var reservationJson = JsonSerializer.Serialize(reservation, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var reservationCopy = JsonSerializer.Deserialize<InventoryReservationRequestedIntegrationEvent>(
            reservationJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(10, Assert.Single(Assert.IsType<InventoryReservationRequestedIntegrationEvent>(reservationCopy).Items).ProductId);

        var existingOrderEvent = new OrderCreatedIntegrationEvent(
            EventId,
            OrderId,
            "customer-1",
            25m,
            [new OrderItemCreatedIntegrationEvent(10, 1)],
            OccurredAtUtc);
        Assert.Equal(OrderId, existingOrderEvent.OrderId);
        Assert.Equal(25m, existingOrderEvent.TotalAmount);
    }

    private static IEnumerable<Func<Guid, Guid, Guid, int, DateTimeOffset, object>> EventFactories()
    {
        yield return (eventId, orderId, operationId, schema, occurred) => new InventoryReservationRequestedIntegrationEvent(eventId, orderId, operationId, [new(10, 1)], occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new InventoryReleaseRequestedIntegrationEvent(eventId, orderId, operationId, "Order cancelled", occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new InventoryReservationSucceededIntegrationEvent(eventId, orderId, operationId, occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new InventoryReservationFailedIntegrationEvent(eventId, orderId, operationId, "OUT_OF_STOCK", null, occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new InventoryReleasedIntegrationEvent(eventId, orderId, operationId, occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new InventoryReleaseFailedIntegrationEvent(eventId, orderId, operationId, "NOT_FOUND", null, occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new PaymentAuthorizationRequestedIntegrationEvent(eventId, orderId, operationId, 10m, "USD", occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new PaymentAuthorizationSucceededIntegrationEvent(eventId, orderId, operationId, 10m, "USD", occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new PaymentAuthorizationFailedIntegrationEvent(eventId, orderId, operationId, "DECLINED", null, occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new PaymentRefundRequestedIntegrationEvent(eventId, orderId, operationId, 10m, "USD", occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new PaymentRefundedIntegrationEvent(eventId, orderId, operationId, 10m, "USD", occurred, schema);
        yield return (eventId, orderId, operationId, schema, occurred) => new PaymentRefundFailedIntegrationEvent(eventId, orderId, operationId, 10m, "USD", "DECLINED", null, occurred, schema);
    }

    private static object MakeEvent(
        Func<Guid, Guid, Guid, int, DateTimeOffset, object> create,
        Guid eventId,
        Guid orderId,
        Guid operationId,
        int schemaVersion = 1,
        DateTimeOffset? occurredAtUtc = null) =>
        create(eventId, orderId, operationId, schemaVersion, occurredAtUtc ?? OccurredAtUtc);

    private static IEnumerable<Func<string, object>> PaymentEventFactories()
    {
        yield return currency => new PaymentAuthorizationRequestedIntegrationEvent(EventId, OrderId, OperationId, 10m, currency, OccurredAtUtc);
        yield return currency => new PaymentAuthorizationSucceededIntegrationEvent(EventId, OrderId, OperationId, 10m, currency, OccurredAtUtc);
        yield return currency => new PaymentRefundRequestedIntegrationEvent(EventId, OrderId, OperationId, 10m, currency, OccurredAtUtc);
        yield return currency => new PaymentRefundedIntegrationEvent(EventId, OrderId, OperationId, 10m, currency, OccurredAtUtc);
        yield return currency => new PaymentRefundFailedIntegrationEvent(EventId, OrderId, OperationId, 10m, currency, "DECLINED", null, OccurredAtUtc);
    }

    private static string GetCurrency(object value) => value switch
    {
        PaymentAuthorizationRequestedIntegrationEvent payment => payment.Currency,
        PaymentAuthorizationSucceededIntegrationEvent payment => payment.Currency,
        PaymentRefundRequestedIntegrationEvent payment => payment.Currency,
        PaymentRefundedIntegrationEvent payment => payment.Currency,
        PaymentRefundFailedIntegrationEvent payment => payment.Currency,
        _ => throw new ArgumentOutOfRangeException(nameof(value))
    };
}

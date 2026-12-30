using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.Extensions.Options;
using Ordering.Infrastructure.Messaging;
using Ordering.Infrastructure.Options;
using RabbitMQ.Client.Exceptions;
using Xunit;

namespace Ordering.UnitTests.Infrastructure;

public sealed class RabbitMqIntegrationEventPublisherTests
{
    [Fact]
    public async Task PublishAsync_UsesConfiguredExchangeAndRouteForEachSupportedEvent()
    {
        var transport = new RecordingTransport();
        var options = new RabbitMqOptions
        {
            ExchangeName = "test.order.events",
            OrderCreatedRoutingKey = "test.order.created",
            InventoryReservationRequestedRoutingKey = "test.inventory.reserve",
            InventoryReleaseRequestedRoutingKey = "test.inventory.release",
            PaymentAuthorizationRequestedRoutingKey = "test.payment.authorize"
        };
        var publisher = new RabbitMqIntegrationEventPublisher(transport, Options.Create(options));
        var orderCreated = new OrderCreatedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), "customer-1", 10m,
            [new OrderItemCreatedIntegrationEvent(2, 3)], DateTimeOffset.UtcNow);
        var reservation = new InventoryReservationRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            [new InventoryReservationItem(2, 3)], DateTimeOffset.UtcNow);
        var payment = new PaymentAuthorizationRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            10m, "INR", DateTimeOffset.UtcNow);
        var release = new InventoryReleaseRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "payment authorization failed", DateTimeOffset.UtcNow);

        await publisher.PublishAsync(orderCreated, TestContext.Current.CancellationToken);
        await publisher.PublishAsync(reservation, TestContext.Current.CancellationToken);
        await publisher.PublishAsync(payment, TestContext.Current.CancellationToken);
        await publisher.PublishAsync(release, TestContext.Current.CancellationToken);

        Assert.Collection(transport.Messages,
            message => AssertMessage(message, "test.order.created", orderCreated.EventId, nameof(OrderCreatedIntegrationEvent), "orderId", orderCreated.OrderId),
            message => AssertMessage(message, "test.inventory.reserve", reservation.EventId, nameof(InventoryReservationRequestedIntegrationEvent), "reservationId", reservation.ReservationId),
            message => AssertMessage(message, "test.payment.authorize", payment.EventId, nameof(PaymentAuthorizationRequestedIntegrationEvent), "paymentAttemptId", payment.PaymentAttemptId),
            message => AssertMessage(message, "test.inventory.release", release.EventId, nameof(InventoryReleaseRequestedIntegrationEvent), "reservationId", release.ReservationId));
        Assert.All(transport.Messages, message => Assert.Equal("test.order.events", message.Exchange));
        Assert.All(transport.Messages, message => Assert.True(message.Mandatory));
    }

    [Fact]
    public async Task PublishAsync_WaitsForTransportConfirmation()
    {
        var transport = new RecordingTransport { WaitForConfirmation = true };
        var publisher = new RabbitMqIntegrationEventPublisher(transport, Options.Create(new RabbitMqOptions()));
        var eventId = Guid.NewGuid();
        var integrationEvent = new PaymentAuthorizationRequestedIntegrationEvent(eventId, Guid.NewGuid(), Guid.NewGuid(),
            25m, "INR", DateTimeOffset.UtcNow);

        var publishing = publisher.PublishAsync(integrationEvent, TestContext.Current.CancellationToken);
        Assert.False(publishing.IsCompleted);
        transport.Confirm();
        await publishing;
        Assert.Equal(eventId, transport.Messages.Single().EventId);
    }

    [Fact]
    public async Task PublishAsync_PropagatesPublisherConfirmationFailure()
    {
        var transport = new RecordingTransport { Failure = new IOException("publisher confirm failed") };
        var publisher = new RabbitMqIntegrationEventPublisher(transport, Options.Create(new RabbitMqOptions()));
        var integrationEvent = new InventoryReservationRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            [new InventoryReservationItem(1, 1)], DateTimeOffset.UtcNow);

        var exception = await Assert.ThrowsAsync<IOException>(() => publisher.PublishAsync(integrationEvent, TestContext.Current.CancellationToken));
        Assert.Equal("publisher confirm failed", exception.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PublishAsync_PropagatesRabbitMqReturnAndNackExceptions(bool isReturn)
    {
        var failure = new PublishException(42, isReturn, isReturn ? "unroutable" : "nack");
        var transport = new RecordingTransport { Failure = failure };
        var publisher = new RabbitMqIntegrationEventPublisher(transport, Options.Create(new RabbitMqOptions()));
        var integrationEvent = new InventoryReservationRequestedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            [new InventoryReservationItem(1, 1)], DateTimeOffset.UtcNow);

        var actual = await Assert.ThrowsAsync<PublishException>(() => publisher.PublishAsync(integrationEvent, TestContext.Current.CancellationToken));

        Assert.Same(failure, actual);
        Assert.Equal(isReturn, actual.IsReturn);
    }

    private static void AssertMessage(PublishedMessage message, string routingKey, Guid eventId, string eventType,
        string idProperty, Guid expectedId)
    {
        Assert.Equal(routingKey, message.RoutingKey);
        Assert.Equal(eventId, message.EventId);
        Assert.Equal(eventType, message.EventType);
        using var payload = JsonDocument.Parse(message.Body);
        Assert.Equal(eventId, payload.RootElement.GetProperty("eventId").GetGuid());
        Assert.Equal(expectedId, payload.RootElement.GetProperty(idProperty).GetGuid());
    }

    private sealed record PublishedMessage(string Exchange, string RoutingKey, bool Mandatory, Guid EventId, string EventType, byte[] Body);

    private sealed class RecordingTransport : IRabbitMqMessagePublisher
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<PublishedMessage> Messages { get; } = [];
        public bool WaitForConfirmation { get; init; }
        public Exception? Failure { get; init; }

        public Task PublishAsync(string exchange, string routingKey, Guid eventId, string eventType,
            ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Messages.Add(new PublishedMessage(exchange, routingKey, true, eventId, eventType, body.ToArray()));
            if (Failure is not null) return Task.FromException(Failure);
            return WaitForConfirmation ? _confirmation.Task : Task.CompletedTask;
        }

        public void Confirm() => _confirmation.TrySetResult();
    }
}

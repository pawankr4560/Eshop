using System.Text;
using Inventory.Infrastructure.Saga;
using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using RabbitMQ.Client;

namespace Inventory.Worker.UnitTests;

public sealed class RabbitMqInventorySagaResultPublisherTests
{
    [Fact]
    public async Task PublishAsync_UsesMandatoryPersistentPublishAndWaitsForConfirmation()
    {
        var transport = new RecordingTransport { WaitForConfirmation = true };
        var options = new RabbitMqOptions();
        var publisher = new RabbitMqInventorySagaResultPublisher(transport, options);
        var result = new InventorySagaCommandResult(
            "inventory.reservation.succeeded", "InventoryReservationSucceededIntegrationEvent", "{\"eventId\":\"stable-id\"}");

        var publish = publisher.PublishAsync(result, CancellationToken.None);
        await transport.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.False(publish.IsCompleted);
        Assert.True(transport.Mandatory);
        Assert.Equal(options.ExchangeName, transport.Exchange);
        Assert.Equal(result.RoutingKey, transport.RoutingKey);
        Assert.Equal(DeliveryModes.Persistent, transport.Properties?.DeliveryMode);
        Assert.Equal(result.EventType, transport.Properties?.Type);
        Assert.Equal(result.Payload, Encoding.UTF8.GetString(transport.Body!));

        transport.Confirm();
        await publish;
    }

    [Fact]
    public async Task PublishAsync_PropagatesFailureForUnroutableMandatoryResult()
    {
        var transport = new RecordingTransport { Failure = new IOException("RabbitMQ returned the mandatory publish.") };
        var publisher = new RabbitMqInventorySagaResultPublisher(transport, new RabbitMqOptions());

        await Assert.ThrowsAsync<IOException>(() => publisher.PublishAsync(
            new InventorySagaCommandResult("inventory.reservation.failed", "InventoryReservationFailedIntegrationEvent", "{}"),
            CancellationToken.None));

        Assert.True(transport.Mandatory);
    }

    private sealed class RecordingTransport : IConfirmedRabbitMqPublishTransport
    {
        private readonly TaskCompletionSource _confirmation = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool WaitForConfirmation { get; init; }
        public Exception? Failure { get; init; }
        public TaskCompletionSource PublishStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? Exchange { get; private set; }
        public string? RoutingKey { get; private set; }
        public bool Mandatory { get; private set; }
        public BasicProperties? Properties { get; private set; }
        public byte[]? Body { get; private set; }

        public async Task PublishAsync(
            string exchange,
            string routingKey,
            bool mandatory,
            BasicProperties properties,
            ReadOnlyMemory<byte> body,
            CancellationToken cancellationToken)
        {
            Exchange = exchange;
            RoutingKey = routingKey;
            Mandatory = mandatory;
            Properties = properties;
            Body = body.ToArray();
            PublishStarted.TrySetResult();
            if (Failure is not null)
                throw Failure;
            if (WaitForConfirmation)
                await _confirmation.Task.WaitAsync(cancellationToken);
        }

        public void Confirm() => _confirmation.TrySetResult();
    }
}

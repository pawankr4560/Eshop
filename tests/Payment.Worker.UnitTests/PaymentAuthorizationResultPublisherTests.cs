using System.Text;
using Microsoft.Extensions.Options;
using Payment.Infrastructure.Authorization;
using Payment.Worker.Configuration;
using Payment.Worker.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace Payment.Worker.UnitTests;

public sealed class PaymentAuthorizationResultPublisherTests
{
    [Fact]
    public async Task PublishAsync_UsesMandatoryPersistentPublishAndWaitsForConfirmation()
    {
        var transport = new RecordingTransport { WaitForConfirmation = true };
        var options = new RabbitMqOptions();
        var publisher = new PaymentAuthorizationResultPublisher(transport, Options.Create(options));
        var result = new PaymentAuthorizationProcessingResult(
            "PaymentAuthorizationSucceededIntegrationEvent", "{\"eventId\":\"stable\"}", "payment.authorization.succeeded");

        var publishing = publisher.PublishAsync(result, CancellationToken.None);
        await transport.PublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.False(publishing.IsCompleted);
        Assert.True(transport.Mandatory);
        Assert.Equal(options.ExchangeName, transport.Exchange);
        Assert.Equal(result.RoutingKey, transport.RoutingKey);
        Assert.Equal(DeliveryModes.Persistent, transport.Properties?.DeliveryMode);
        Assert.Equal(result.EventType, transport.Properties?.Type);
        Assert.Equal(result.Payload, Encoding.UTF8.GetString(transport.Body!));

        transport.Confirm();
        await publishing;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PublishAsync_PropagatesNackAndMandatoryReturn(bool isReturn)
    {
        var failure = new PublishException(52, isReturn, isReturn ? "unroutable" : "nack");
        var publisher = new PaymentAuthorizationResultPublisher(
            new RecordingTransport { Failure = failure }, Options.Create(new RabbitMqOptions()));

        var actual = await Assert.ThrowsAsync<PublishException>(() => publisher.PublishAsync(
            new PaymentAuthorizationProcessingResult("PaymentAuthorizationFailedIntegrationEvent", "{}", "payment.authorization.failed"),
            CancellationToken.None));

        Assert.Same(failure, actual);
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

        public async Task PublishAsync(string exchange, string routingKey, bool mandatory, BasicProperties properties,
            ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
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

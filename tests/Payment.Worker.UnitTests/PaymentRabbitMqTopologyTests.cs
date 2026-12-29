using Payment.Worker.Configuration;
using Payment.Worker.Messaging;

namespace Payment.Worker.UnitTests;

public sealed class PaymentRabbitMqTopologyTests
{
    [Fact]
    public void CreateBindings_DeclaresPaymentRequestAndRetryRoutes()
    {
        var options = new RabbitMqOptions();

        var bindings = PaymentRabbitMqTopology.CreateBindings(options);

        Assert.Contains(bindings, binding => binding.QueueName == options.QueueName &&
            binding.ExchangeName == options.ExchangeName &&
            binding.RoutingKey == "payment.authorization.requested");
        Assert.Contains(bindings, binding => binding.QueueName == options.RetryQueueName &&
            binding.ExchangeName == options.RetryExchangeName &&
            binding.RoutingKey == options.RetryRoutingKey);
        Assert.Contains(bindings, binding => binding.QueueName == options.QueueName &&
            binding.ExchangeName == options.RetryExchangeName &&
            binding.RoutingKey == options.RetryReturnRoutingKey);
        Assert.Contains(bindings, binding => binding.QueueName == options.DeadLetterQueueName &&
            binding.ExchangeName == options.DeadLetterExchangeName &&
            binding.RoutingKey == options.DeadLetterRoutingKey);
    }

    [Fact]
    public void QueueArguments_UseConfiguredDelayAndDeadLetterRoutes()
    {
        var options = new RabbitMqOptions { RetryDelayMilliseconds = 4_321 };

        var retryArguments = PaymentRabbitMqTopology.CreateRetryQueueArguments(options);
        var mainArguments = PaymentRabbitMqTopology.CreateMainQueueArguments(options);

        Assert.Equal(4_321L, retryArguments["x-message-ttl"]);
        Assert.Equal(options.RetryExchangeName, retryArguments["x-dead-letter-exchange"]);
        Assert.Equal(options.RetryReturnRoutingKey, retryArguments["x-dead-letter-routing-key"]);
        Assert.Equal(options.DeadLetterExchangeName, mainArguments["x-dead-letter-exchange"]);
        Assert.Equal(options.DeadLetterRoutingKey, mainArguments["x-dead-letter-routing-key"]);
    }
}

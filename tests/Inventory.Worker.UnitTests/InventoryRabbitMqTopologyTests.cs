using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;

namespace Inventory.Worker.UnitTests;

public sealed class InventoryRabbitMqTopologyTests
{
    [Fact]
    public void CreateRetryQueueArguments_UsesInventoryOnlyReturnRoute()
    {
        var options = new RabbitMqOptions();

        var arguments = InventoryRabbitMqTopology.CreateRetryQueueArguments(options);

        Assert.Equal(10_000L, arguments["x-message-ttl"]);
        Assert.Equal("inventory.retry", arguments["x-dead-letter-exchange"]);
        Assert.Equal("inventory.order-created.retry-return", arguments["x-dead-letter-routing-key"]);
    }

    [Fact]
    public void CreateMainQueueArguments_PreservesDeadLetterQueueRouting()
    {
        var options = new RabbitMqOptions();

        var arguments = InventoryRabbitMqTopology.CreateMainQueueArguments(options);

        Assert.Equal("inventory.dlx", arguments["x-dead-letter-exchange"]);
        Assert.Equal("inventory.order-created.dlq", arguments["x-dead-letter-routing-key"]);
    }

    [Fact]
    public void CreateBindings_ReturnsRetryCopiesOnlyToInventoryQueue()
    {
        var options = new RabbitMqOptions();

        var bindings = InventoryRabbitMqTopology.CreateBindings(options);

        Assert.Contains(bindings, binding =>
            binding.QueueName == "inventory.order-created" &&
            binding.ExchangeName == "order.events" &&
            binding.RoutingKey == "order.created");
        Assert.Contains(bindings, binding =>
            binding.QueueName == "inventory.order-created.retry" &&
            binding.ExchangeName == "inventory.retry" &&
            binding.RoutingKey == "inventory.order-created.retry");

        var retryReturnBinding = Assert.Single(bindings, binding =>
            binding.ExchangeName == "inventory.retry" &&
            binding.RoutingKey == "inventory.order-created.retry-return");
        Assert.Equal("inventory.order-created", retryReturnBinding.QueueName);
        Assert.DoesNotContain(bindings, binding => binding.QueueName == "notification.order-created");
    }

    [Fact]
    public void SagaRetryTopology_ReturnsCommandsOnlyToSagaCommandQueue()
    {
        var options = new RabbitMqOptions();
        var retryArguments = InventoryRabbitMqTopology.CreateSagaRetryQueueArguments(options);
        var bindings = InventoryRabbitMqTopology.CreateBindings(options);

        Assert.Equal(10_000L, retryArguments["x-message-ttl"]);
        Assert.Equal("inventory.retry", retryArguments["x-dead-letter-exchange"]);
        Assert.Equal(options.SagaRetryReturnRoutingKey, retryArguments["x-dead-letter-routing-key"]);
        Assert.Contains(bindings, binding => binding.QueueName == options.SagaCommandQueueName &&
            binding.ExchangeName == options.ExchangeName && binding.RoutingKey == options.ReservationRequestedRoutingKey);
        Assert.Contains(bindings, binding => binding.QueueName == options.SagaCommandQueueName &&
            binding.ExchangeName == options.ExchangeName && binding.RoutingKey == options.ReleaseRequestedRoutingKey);
        Assert.Contains(bindings, binding => binding.QueueName == options.SagaCommandQueueName &&
            binding.ExchangeName == options.RetryExchangeName && binding.RoutingKey == options.SagaRetryReturnRoutingKey);
    }
}

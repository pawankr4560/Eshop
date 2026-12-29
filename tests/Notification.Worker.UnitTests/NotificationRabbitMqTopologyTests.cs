using Notification.Worker.Configuration;
using Notification.Worker.Messaging;

namespace Notification.Worker.UnitTests;

public sealed class NotificationRabbitMqTopologyTests
{
    [Fact]
    public void CreateRetryQueueArguments_UsesConfiguredDelayAndPrivateReturnRoute()
    {
        var options = new RabbitMqOptions();

        var arguments = NotificationRabbitMqTopology.CreateRetryQueueArguments(options);

        Assert.Equal(10_000L, arguments["x-message-ttl"]);
        Assert.Equal("notification.retry", arguments["x-dead-letter-exchange"]);
        Assert.Equal("notification.order-created.retry-return", arguments["x-dead-letter-routing-key"]);
    }

    [Fact]
    public void CreateBindings_RetryAndDlqStayOnNotificationSpecificExchanges()
    {
        var options = new RabbitMqOptions();

        var bindings = NotificationRabbitMqTopology.CreateBindings(options);

        Assert.Contains(bindings, binding => binding.ExchangeName == "order.events" && binding.RoutingKey == "order.created");
        Assert.Contains(bindings, binding => binding.ExchangeName == "notification.retry" && binding.QueueName == "notification.order-created");
        Assert.Contains(bindings, binding => binding.ExchangeName == "notification.dlx" && binding.QueueName == "notification.order-created.dlq");
        Assert.DoesNotContain(bindings, binding => binding.ExchangeName == "inventory.retry");
    }
}

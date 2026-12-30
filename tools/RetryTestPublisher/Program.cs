using System.Globalization;
using EShop.Contracts.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Ordering.Infrastructure.Messaging;
using Ordering.Infrastructure.Options;

if (args.Length > 1)
{
    throw new ArgumentException("Usage: RetryTestPublisher [eventId]");
}

var eventId = args.Length == 1
    ? Guid.TryParse(args[0], out var suppliedEventId)
        ? suppliedEventId
        : throw new ArgumentException("The optional eventId must be a valid GUID.", nameof(args))
    : Guid.NewGuid();

var configuration = new ConfigurationBuilder()
    .AddUserSecrets<Program>(optional: false)
    .Build();

var rabbitOptions = new RabbitMqOptions
{
    HostName = configuration["RabbitMq:HostName"] ?? throw new InvalidOperationException("RabbitMq:HostName is missing."),
    Port = int.Parse(configuration["RabbitMq:Port"] ?? throw new InvalidOperationException("RabbitMq:Port is missing."), CultureInfo.InvariantCulture),
    UserName = configuration["RabbitMq:UserName"] ?? throw new InvalidOperationException("RabbitMq:UserName is missing."),
    Password = configuration["RabbitMq:Password"] ?? throw new InvalidOperationException("RabbitMq:Password is missing."),
    ExchangeName = configuration["RabbitMq:ExchangeName"] ?? throw new InvalidOperationException("RabbitMq:ExchangeName is missing.")
};

var integrationEvent = new OrderCreatedIntegrationEvent(
    eventId: eventId,
    orderId: Guid.Parse("11111111-2222-3333-4444-555555555555"),
    customerId: "synthetic-customer-smoke-test",
    totalAmount: 65000m,
    items: [new OrderItemCreatedIntegrationEvent(ProductId: 1, Quantity: 1)],
    occurredAtUtc: DateTimeOffset.UtcNow,
    schemaVersion: 1);

await using var publisher = new RabbitMqIntegrationEventPublisher(Options.Create(rabbitOptions));
await publisher.PublishAsync(integrationEvent, CancellationToken.None);
Console.WriteLine($"Publisher confirmation received for EventId {integrationEvent.EventId}.");

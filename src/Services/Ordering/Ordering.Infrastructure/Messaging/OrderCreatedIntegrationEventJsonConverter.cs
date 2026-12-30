using System.Text.Json;
using System.Text.Json.Serialization;
using EShop.Contracts.Events;

namespace Ordering.Infrastructure.Messaging;

internal sealed class OrderCreatedIntegrationEventJsonConverter : JsonConverter<OrderCreatedIntegrationEvent>
{
    public override OrderCreatedIntegrationEvent Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var items = root.GetProperty("items").Deserialize<List<OrderItemCreatedIntegrationEvent>>(options)
            ?? throw new JsonException("The order-created event item list was empty.");

        return new OrderCreatedIntegrationEvent(
            root.GetProperty("eventId").GetGuid(),
            root.GetProperty("orderId").GetGuid(),
            root.GetProperty("customerId").GetString() ?? throw new JsonException("Customer ID was missing."),
            root.GetProperty("totalAmount").GetDecimal(),
            items,
            root.GetProperty("occurredAtUtc").GetDateTimeOffset(),
            root.TryGetProperty("schemaVersion", out var schemaVersion)
                ? schemaVersion.GetInt32()
                : OrderCreatedIntegrationEvent.CurrentSchemaVersion);
    }

    public override void Write(
        Utf8JsonWriter writer,
        OrderCreatedIntegrationEvent value,
        JsonSerializerOptions options) =>
        throw new NotSupportedException("This converter is only used to read outbox messages.");
}

using Inventory.Worker;
using Inventory.Worker.Configuration;
using Inventory.Worker.Messaging;
using Inventory.Infrastructure;
using Inventory.Infrastructure.Saga;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInventoryInfrastructure(builder.Configuration);

builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .Validate(RabbitMqOptions.IsValid, RabbitMqOptions.ValidationMessage)
    .ValidateOnStart();
builder.Services.AddOptions<InventoryOptions>()
    .Bind(builder.Configuration.GetSection(InventoryOptions.SectionName));

builder.Services.AddSingleton<IOrderCreatedEventProcessor, LoggingOrderCreatedEventProcessor>();
builder.Services.AddSingleton<IInventorySagaCommandProcessor, InventorySagaCommandProcessor>();
builder.Services.AddSingleton<OrderCreatedMessageHandler>();
builder.Services.AddSingleton<InventorySagaCommandMessageHandler>();
builder.Services.AddHostedService<OrderCreatedEventConsumer>();
builder.Services.AddHostedService<InventorySagaCommandEventConsumer>();

await builder.Build().RunAsync();

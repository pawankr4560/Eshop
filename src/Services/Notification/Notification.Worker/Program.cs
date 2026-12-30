using Notification.Worker;
using Notification.Worker.Configuration;
using Notification.Worker.Messaging;
using Notification.Infrastructure;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddNotificationInfrastructure(builder.Configuration);

builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .Validate(RabbitMqOptions.IsValid, RabbitMqOptions.ValidationMessage)
    .ValidateOnStart();

builder.Services.AddSingleton<IOrderCreatedEventProcessor, LoggingOrderCreatedEventProcessor>();
builder.Services.AddSingleton<OrderCreatedMessageHandler>();
builder.Services.AddHostedService<OrderCreatedEventConsumer>();

await builder.Build().RunAsync();

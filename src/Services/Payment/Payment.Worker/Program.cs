using Payment.Infrastructure;
using Payment.Worker;
using Payment.Worker.Configuration;
using Payment.Worker.Messaging;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddPaymentInfrastructure(builder.Configuration);

builder.Services.AddOptions<RabbitMqOptions>()
    .Bind(builder.Configuration.GetSection(RabbitMqOptions.SectionName))
    .Validate(RabbitMqOptions.IsValid, RabbitMqOptions.ValidationMessage)
    .ValidateOnStart();
builder.Services.AddSingleton<PaymentRequestMessageHandler>();
builder.Services.AddHostedService<PaymentAuthorizationRequestConsumer>();

await builder.Build().RunAsync();

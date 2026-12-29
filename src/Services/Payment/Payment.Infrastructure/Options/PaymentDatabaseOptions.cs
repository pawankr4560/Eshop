namespace Payment.Infrastructure.Options;

public sealed class PaymentDatabaseOptions
{
    public const string ConnectionStringName = "PaymentConnection";

    public string ConnectionString { get; set; } = string.Empty;
}

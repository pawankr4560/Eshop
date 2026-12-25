namespace Ordering.Infrastructure.Options;

public sealed class OrderingDatabaseOptions
{
    public const string ConnectionStringName = "OrderingConnection";

    public string ConnectionString { get; set; } = string.Empty;
}

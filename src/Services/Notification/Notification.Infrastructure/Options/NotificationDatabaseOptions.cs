namespace Notification.Infrastructure.Options;

public sealed class NotificationDatabaseOptions
{
    public const string ConnectionStringName = "NotificationConnection";

    public string ConnectionString { get; set; } = string.Empty;
}

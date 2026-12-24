namespace Basket.Infrastructure.Options;

public sealed class RedisOptions
{
    public const string SectionName = "Redis";

    public string Configuration { get; set; } = string.Empty;

    public TimeSpan BasketExpiration { get; set; } = TimeSpan.FromDays(7);
}

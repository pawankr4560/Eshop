namespace Ordering.Infrastructure.Options;

public sealed class CatalogApiOptions
{
    public const string SectionName = "CatalogApi";

    public string BaseUrl { get; set; } = string.Empty;
}

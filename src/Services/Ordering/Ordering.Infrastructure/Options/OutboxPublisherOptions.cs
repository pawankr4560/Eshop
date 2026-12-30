namespace Ordering.Infrastructure.Options;

public sealed class OutboxPublisherOptions
{
    public const string SectionName = "Outbox";

    public int BatchSize { get; set; } = 20;

    public int PollingIntervalSeconds { get; set; } = 5;

    public int InitialRetryDelaySeconds { get; set; } = 1;

    public int MaximumRetryDelaySeconds { get; set; } = 300;

    public int ClaimLeaseSeconds { get; set; } = 60;

    public static bool IsValid(OutboxPublisherOptions options) =>
        options.BatchSize is > 0 and <= 500 &&
        options.PollingIntervalSeconds > 0 &&
        options.InitialRetryDelaySeconds > 0 &&
        options.MaximumRetryDelaySeconds >= options.InitialRetryDelaySeconds &&
        options.ClaimLeaseSeconds >= 3;

    public const string ValidationMessage =
        "Outbox options require a batch size from 1 to 500, positive polling/retry delays, and a claim lease of at least 3 seconds.";
}

namespace Ordering.Infrastructure.Data.Entities;

public sealed class OutboxMessage
{
    private const int MaximumErrorLength = 4000;

    private OutboxMessage()
    {
    }

    public OutboxMessage(Guid id, string eventType, string payload, DateTime occurredAtUtc)
    {
        if (id == Guid.Empty) throw new ArgumentException("Outbox message ID is required.", nameof(id));
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        ArgumentNullException.ThrowIfNull(payload);
        if (occurredAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("OccurredAtUtc must use UTC.", nameof(occurredAtUtc));
        }

        Id = id;
        EventType = eventType;
        Payload = payload;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid Id { get; private set; }

    public string EventType { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public DateTime OccurredAtUtc { get; private set; }

    public DateTime? ProcessedAtUtc { get; private set; }

    public int RetryCount { get; private set; }

    public DateTime? NextAttemptAtUtc { get; private set; }

    public string? LastError { get; private set; }

    public Guid? ClaimToken { get; private set; }

    public DateTime? ClaimExpiresAtUtc { get; private set; }

    public void MarkProcessed(DateTime processedAtUtc)
    {
        if (processedAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("ProcessedAtUtc must use UTC.", nameof(processedAtUtc));
        }

        ProcessedAtUtc = processedAtUtc;
        NextAttemptAtUtc = null;
        LastError = null;
        ClaimToken = null;
        ClaimExpiresAtUtc = null;
    }

    public void RecordFailure(string error, DateTime nextAttemptAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(error);
        if (nextAttemptAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("NextAttemptAtUtc must use UTC.", nameof(nextAttemptAtUtc));
        }

        RetryCount = checked(RetryCount + 1);
        LastError = error.Length <= MaximumErrorLength ? error : error[..MaximumErrorLength];
        NextAttemptAtUtc = nextAttemptAtUtc;
        ClaimToken = null;
        ClaimExpiresAtUtc = null;
    }

    public void Claim(Guid claimToken, DateTime expiresAtUtc)
    {
        if (claimToken == Guid.Empty) throw new ArgumentException("Claim token is required.", nameof(claimToken));
        if (expiresAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Claim expiration must use UTC.", nameof(expiresAtUtc));
        }

        ClaimToken = claimToken;
        ClaimExpiresAtUtc = expiresAtUtc;
    }

    public void RenewClaim(DateTime expiresAtUtc)
    {
        if (ClaimToken is null) throw new InvalidOperationException("An unclaimed outbox message cannot renew its claim.");
        if (expiresAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Claim expiration must use UTC.", nameof(expiresAtUtc));
        }

        ClaimExpiresAtUtc = expiresAtUtc;
    }
}

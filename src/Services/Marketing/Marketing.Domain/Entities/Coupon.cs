namespace Marketing.Domain.Entities;

public sealed class Coupon
{
    public Guid Id { get; }

    public string Code { get; }

    public Guid CampaignId { get; }

    public DateTime ExpiryDateUtc { get; }

    public int MaximumUsageCount { get; }

    public int CurrentUsageCount { get; private set; }

    public bool IsActive { get; private set; }

    public Coupon(string code, Guid campaignId, DateTime expiryDateUtc, int maximumUsageCount)
    {
        Code = NormalizeAndValidateCode(code);
        if (campaignId == Guid.Empty)
        {
            throw new ArgumentException("Campaign ID is required.", nameof(campaignId));
        }

        if (expiryDateUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Coupon expiry must use UTC.", nameof(expiryDateUtc));
        }

        if (maximumUsageCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumUsageCount), "Maximum usage count must be positive.");
        }

        Id = Guid.NewGuid();
        CampaignId = campaignId;
        ExpiryDateUtc = expiryDateUtc;
        MaximumUsageCount = maximumUsageCount;
        CurrentUsageCount = 0;
        IsActive = true;
    }

    public bool IsValidFor(Campaign campaign, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Date and time values must use UTC.", nameof(utcNow));
        }

        return IsActive &&
               CampaignId == campaign.Id &&
               utcNow < ExpiryDateUtc &&
               CurrentUsageCount < MaximumUsageCount &&
               campaign.IsCurrentlyValid(utcNow);
    }

    public void RegisterUsage(Campaign campaign, DateTime utcNow)
    {
        if (!IsValidFor(campaign, utcNow))
        {
            throw new InvalidOperationException("The coupon is not valid for use.");
        }

        CurrentUsageCount = checked(CurrentUsageCount + 1);
    }

    public void Activate()
    {
        if (IsActive)
        {
            throw new InvalidOperationException("The coupon is already active.");
        }

        IsActive = true;
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            throw new InvalidOperationException("The coupon is already inactive.");
        }

        IsActive = false;
    }

    private static string NormalizeAndValidateCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var normalizedCode = code.Trim().ToUpperInvariant();
        if (normalizedCode.Length is < 1 or > 50 ||
            normalizedCode.Any(character =>
                !(character is >= 'A' and <= 'Z' or >= '0' and <= '9' or '-')))
        {
            throw new ArgumentException("Coupon code may contain only letters, digits, and hyphens.", nameof(code));
        }

        return normalizedCode;
    }
}

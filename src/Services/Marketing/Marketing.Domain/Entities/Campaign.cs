using Marketing.Domain.Enums;

namespace Marketing.Domain.Entities;

public sealed class Campaign
{
    private readonly List<Discount> _discounts = [];
    private readonly IReadOnlyCollection<Discount> _readOnlyDiscounts;

    public Guid Id { get; }

    public string Name { get; }

    public string Description { get; }

    public DateTime StartDateUtc { get; }

    public DateTime EndDateUtc { get; }

    public CampaignStatus Status { get; private set; }

    public IReadOnlyCollection<Discount> Discounts => _readOnlyDiscounts;

    private Campaign(string name, string description, DateTime startDateUtc, DateTime endDateUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ValidateUtc(startDateUtc, nameof(startDateUtc));
        ValidateUtc(endDateUtc, nameof(endDateUtc));
        if (endDateUtc <= startDateUtc)
        {
            throw new ArgumentException("Campaign end date must be later than its start date.", nameof(endDateUtc));
        }

        Id = Guid.NewGuid();
        Name = name.Trim();
        Description = description ?? string.Empty;
        StartDateUtc = startDateUtc;
        EndDateUtc = endDateUtc;
        Status = CampaignStatus.Draft;
        _readOnlyDiscounts = _discounts.AsReadOnly();
    }

    public static Campaign Create(string name, string description, DateTime startDateUtc, DateTime endDateUtc) =>
        new(name, description, startDateUtc, endDateUtc);

    public void AddDiscount(Discount discount)
    {
        ArgumentNullException.ThrowIfNull(discount);
        if (discount.CampaignId != Id)
        {
            throw new InvalidOperationException("A discount can only be added to its associated campaign.");
        }

        if (_discounts.Any(existing => existing.Id == discount.Id))
        {
            throw new InvalidOperationException("The discount is already associated with this campaign.");
        }

        _discounts.Add(discount);
    }

    public void Activate(DateTime utcNow)
    {
        ValidateUtc(utcNow, nameof(utcNow));
        if (Status is not (CampaignStatus.Draft or CampaignStatus.Inactive))
        {
            throw new InvalidOperationException("Only draft or inactive campaigns can be activated.");
        }

        if (utcNow >= EndDateUtc)
        {
            throw new InvalidOperationException("An expired campaign cannot be activated.");
        }

        Status = CampaignStatus.Active;
    }

    public void Deactivate()
    {
        if (Status != CampaignStatus.Active)
        {
            throw new InvalidOperationException("Only active campaigns can be deactivated.");
        }

        Status = CampaignStatus.Inactive;
    }

    public void MarkExpired(DateTime utcNow)
    {
        ValidateUtc(utcNow, nameof(utcNow));
        if (Status == CampaignStatus.Expired)
        {
            throw new InvalidOperationException("The campaign is already expired.");
        }

        if (utcNow < EndDateUtc)
        {
            throw new InvalidOperationException("A campaign cannot expire before its end date.");
        }

        Status = CampaignStatus.Expired;
    }

    public bool IsCurrentlyValid(DateTime utcNow)
    {
        ValidateUtc(utcNow, nameof(utcNow));
        return Status == CampaignStatus.Active &&
               utcNow >= StartDateUtc &&
               utcNow < EndDateUtc;
    }

    public decimal CalculateDiscount(Discount discount, decimal orderAmount, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(discount);
        if (discount.CampaignId != Id || !_discounts.Any(existing => existing.Id == discount.Id))
        {
            throw new InvalidOperationException("The discount is not associated with this campaign.");
        }

        if (!IsCurrentlyValid(utcNow))
        {
            throw new InvalidOperationException("An inactive or expired campaign cannot be applied.");
        }

        return discount.CalculateDiscount(orderAmount);
    }

    private static void ValidateUtc(DateTime value, string parameterName)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Date and time values must use UTC.", parameterName);
        }
    }
}

namespace Marketing.Application.Exceptions;

public sealed class CampaignNotFoundException : InvalidOperationException
{
    public CampaignNotFoundException(Guid id)
        : base($"Campaign '{id}' was not found.")
    {
    }
}

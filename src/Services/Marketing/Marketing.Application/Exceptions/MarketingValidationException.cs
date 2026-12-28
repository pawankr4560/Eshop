namespace Marketing.Application.Exceptions;

public sealed class MarketingValidationException : ArgumentException
{
    public MarketingValidationException(string message)
        : base(message)
    {
    }
}

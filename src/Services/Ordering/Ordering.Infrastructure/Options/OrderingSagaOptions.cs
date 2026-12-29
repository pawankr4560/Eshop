namespace Ordering.Infrastructure.Options;

public sealed class OrderingSagaOptions
{
    public const string SectionName = "OrderingSaga";

    public string Currency { get; set; } = "INR";

    public static bool IsValid(OrderingSagaOptions options) =>
        options.Currency is { Length: 3 } currency && currency.All(char.IsAsciiLetter);

    public const string ValidationMessage = "OrderingSaga:Currency must be a three-letter ISO currency code.";
}

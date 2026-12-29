namespace Payment.Infrastructure.Options;

public sealed class PaymentSimulationOptions
{
    public const string SectionName = "PaymentSimulation";

    public bool DeclinePayments { get; set; }

    public string FailureCode { get; set; } = "SIMULATED_DECLINE";

    public string? FailureReason { get; set; } = "Payment authorization was declined by simulation.";

    public static bool IsValid(PaymentSimulationOptions options) =>
        !string.IsNullOrWhiteSpace(options.FailureCode) &&
        options.FailureCode.Length <= 100 &&
        (options.FailureReason is null || options.FailureReason.Length <= 1000);

    public const string ValidationMessage =
        "Payment simulation requires a failure code of at most 100 characters and an optional failure reason of at most 1000 characters.";
}

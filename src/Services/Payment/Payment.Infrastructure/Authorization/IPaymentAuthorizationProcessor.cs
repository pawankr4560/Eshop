using EShop.Contracts.Events;

namespace Payment.Infrastructure.Authorization;

public interface IPaymentAuthorizationProcessor
{
    Task<PaymentAuthorizationProcessingResult> ProcessAsync(
        PaymentAuthorizationRequestedIntegrationEvent request,
        CancellationToken cancellationToken);
}

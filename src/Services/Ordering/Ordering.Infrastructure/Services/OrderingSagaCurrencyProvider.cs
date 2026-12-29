using Microsoft.Extensions.Options;
using Ordering.Application.Interfaces;
using Ordering.Infrastructure.Options;

namespace Ordering.Infrastructure.Services;

public sealed class OrderingSagaCurrencyProvider(IOptions<OrderingSagaOptions> options) : IOrderCurrencyProvider
{
    public string Currency => options.Value.Currency;
}

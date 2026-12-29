namespace Ordering.Application.Interfaces;

/// <summary>Provides the currency used for newly created orders.</summary>
public interface IOrderCurrencyProvider
{
    string Currency { get; }
}

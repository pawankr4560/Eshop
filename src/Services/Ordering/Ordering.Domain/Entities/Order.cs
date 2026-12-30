using Ordering.Domain.Enums;
using Ordering.Domain.ValueObjects;
using System.Globalization;

namespace Ordering.Domain.Entities;

public sealed class Order
{
    private readonly List<OrderItem> _items;
    private readonly IReadOnlyCollection<OrderItem> _readOnlyItems;

    public Guid OrderId { get; }

    public string CustomerId { get; }

    public string Currency { get; private set; } = string.Empty;

    public DateTime OrderDate { get; }

    public Address ShippingAddress { get; }

    public IReadOnlyCollection<OrderItem> Items => _readOnlyItems;

    public OrderStatus OrderStatus { get; private set; }

    public PaymentStatus PaymentStatus { get; private set; }

    public decimal TotalAmount
    {
        get
        {
            var total = 0m;
            foreach (var item in _items)
            {
                total = checked(total + item.LineTotal);
            }

            if (total < 0)
            {
                throw new InvalidOperationException("Order total cannot be negative.");
            }

            return total;
        }
    }

    // Used by EF Core when materializing persisted orders.
    private Order()
    {
        _items = [];
        _readOnlyItems = _items.AsReadOnly();
        CustomerId = string.Empty;
        ShippingAddress = null!;
    }

    private Order(string customerId, Address shippingAddress, IEnumerable<OrderItem> items, string currency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(customerId);
        ArgumentNullException.ThrowIfNull(shippingAddress);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        currency = currency.Trim().ToUpper(CultureInfo.InvariantCulture);
        if (currency.Length != 3 || currency.Any(character => !char.IsAsciiLetter(character)))
        {
            throw new ArgumentException("Currency must be a three-letter ISO currency code.", nameof(currency));
        }

        _items = items.ToList();
        if (_items.Count == 0)
        {
            throw new ArgumentException("An order must contain at least one item.", nameof(items));
        }

        if (_items.Any(item => item is null))
        {
            throw new ArgumentException("Order items cannot contain null values.", nameof(items));
        }

        CustomerId = customerId;
        Currency = currency;
        ShippingAddress = shippingAddress;
        OrderId = Guid.NewGuid();
        OrderDate = DateTime.UtcNow;
        OrderStatus = Enums.OrderStatus.Pending;
        PaymentStatus = PaymentStatus.Pending;
        _readOnlyItems = _items.AsReadOnly();

        _ = TotalAmount;
    }

    public static Order Create(string customerId, Address shippingAddress, IEnumerable<OrderItem> items, string currency) =>
        new(customerId, shippingAddress, items, currency);

    public void Confirm()
    {
        if (OrderStatus != Enums.OrderStatus.Pending)
        {
            throw new InvalidOperationException("Only pending orders can be confirmed.");
        }

        OrderStatus = Enums.OrderStatus.Confirmed;
    }

    public void Cancel()
    {
        if (OrderStatus is not (Enums.OrderStatus.Pending or Enums.OrderStatus.Confirmed))
        {
            throw new InvalidOperationException("Only pending or confirmed orders can be cancelled.");
        }

        OrderStatus = Enums.OrderStatus.Cancelled;
    }

    public void MarkPaymentAsPaid()
    {
        if (PaymentStatus != PaymentStatus.Pending)
        {
            throw new InvalidOperationException("Only pending payments can be marked as paid.");
        }

        PaymentStatus = PaymentStatus.Paid;
    }

    public void MarkPaymentAsFailed()
    {
        if (PaymentStatus != PaymentStatus.Pending)
        {
            throw new InvalidOperationException("Only pending payments can be marked as failed.");
        }

        PaymentStatus = PaymentStatus.Failed;
    }

    public void RefundPayment()
    {
        if (PaymentStatus != PaymentStatus.Paid)
        {
            throw new InvalidOperationException("Only paid payments can be refunded.");
        }

        PaymentStatus = PaymentStatus.Refunded;
    }
}

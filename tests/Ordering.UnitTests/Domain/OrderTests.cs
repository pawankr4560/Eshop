using Xunit;
using Ordering.Domain.Entities;
using Ordering.Domain.Enums;
using Ordering.Domain.ValueObjects;

namespace Ordering.UnitTests.Domain;

public sealed class OrderTests
{
    [Fact]
    public void Create_WithValidDetails_InitializesPendingOrderWithUtcDateAndCalculatedTotal()
    {
        var order = CreateOrder();

        Assert.NotEqual(Guid.Empty, order.OrderId);
        Assert.Equal("customer-1", order.CustomerId);
        Assert.Equal("INR", order.Currency);
        Assert.Equal(DateTimeKind.Utc, order.OrderDate.Kind);
        Assert.Equal(OrderStatus.Pending, order.OrderStatus);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Equal(35m, order.TotalAmount);
        Assert.Equal(2, order.Items.Count);
    }

    [Fact]
    public void Create_RejectsBlankCustomerId()
    {
        Assert.Throws<ArgumentException>(() => Order.Create(" ", AddressValue(), [Item()], "INR"));
    }

    [Fact]
    public void Create_RejectsNullAddressAndEmptyItems()
    {
        Assert.Throws<ArgumentNullException>(() => Order.Create("customer-1", null!, [Item()], "INR"));
        Assert.Throws<ArgumentException>(() => Order.Create("customer-1", AddressValue(), [], "INR"));
    }

    [Theory]
    [InlineData("usd", "USD")]
    [InlineData(" inr ", "INR")]
    public void Create_NormalizesCurrency(string currency, string expected)
    {
        Assert.Equal(expected, Order.Create("customer-1", AddressValue(), [Item()], currency).Currency);
    }

    [Theory]
    [InlineData("")]
    [InlineData("IN")]
    [InlineData("US1")]
    public void Create_RejectsInvalidCurrency(string currency)
    {
        Assert.Throws<ArgumentException>(() => Order.Create("customer-1", AddressValue(), [Item()], currency));
    }

    [Theory]
    [InlineData(0, "name", 1, 1)]
    [InlineData(1, " ", 1, 1)]
    [InlineData(1, "name", 0, 1)]
    [InlineData(1, "name", 1, 0)]
    public void OrderItem_RejectsInvalidValues(int productId, string name, decimal price, int quantity)
    {
        Assert.ThrowsAny<ArgumentException>(() => new OrderItem(productId, name, price, quantity));
    }

    [Fact]
    public void Address_RejectsBlankRequiredFields()
    {
        Assert.Throws<ArgumentException>(() => new Address(" ", "line", "city", "state", "country", "zip"));
        Assert.Throws<ArgumentException>(() => new Address("name", " ", "city", "state", "country", "zip"));
        Assert.Throws<ArgumentException>(() => new Address("name", "line", " ", "state", "country", "zip"));
        Assert.Throws<ArgumentException>(() => new Address("name", "line", "city", " ", "country", "zip"));
        Assert.Throws<ArgumentException>(() => new Address("name", "line", "city", "state", " ", "zip"));
        Assert.Throws<ArgumentException>(() => new Address("name", "line", "city", "state", "country", " "));
    }

    [Fact]
    public void OrderItem_RejectsLineTotalOverflow()
    {
        Assert.Throws<OverflowException>(() => new OrderItem(1, "Product", decimal.MaxValue, 2));
    }

    [Fact]
    public void TotalAmount_RejectsSumOverflow()
    {
        Assert.Throws<OverflowException>(() => Order.Create("customer-1", AddressValue(),
            [new OrderItem(1, "First", decimal.MaxValue, 1), new OrderItem(2, "Second", 1m, 1)], "INR"));
    }

    [Fact]
    public void Items_CannotBeMutatedThroughPublicCollection()
    {
        var order = CreateOrder();
        var collection = Assert.IsAssignableFrom<ICollection<OrderItem>>(order.Items);

        Assert.Throws<NotSupportedException>(() => collection.Add(Item()));
        Assert.Equal(2, order.Items.Count);
    }

    [Fact]
    public void OrderItem_PropertiesAreReadOnly()
    {
        Assert.Null(typeof(OrderItem).GetProperty(nameof(OrderItem.Quantity))!.SetMethod);
        Assert.Null(typeof(OrderItem).GetProperty(nameof(OrderItem.UnitPrice))!.SetMethod);
    }

    [Fact]
    public void Confirm_TransitionsPendingOrderToConfirmed()
    {
        var order = CreateOrder();

        order.Confirm();

        Assert.Equal(OrderStatus.Confirmed, order.OrderStatus);
        Assert.Throws<InvalidOperationException>(order.Confirm);
    }

    [Fact]
    public void Cancel_TransitionsPendingOrConfirmedOrderToCancelled()
    {
        var pending = CreateOrder();
        pending.Cancel();
        Assert.Equal(OrderStatus.Cancelled, pending.OrderStatus);

        var confirmed = CreateOrder();
        confirmed.Confirm();
        confirmed.Cancel();
        Assert.Equal(OrderStatus.Cancelled, confirmed.OrderStatus);
    }

    [Fact]
    public void CancelledOrder_CannotBeConfirmedOrCancelledAgain()
    {
        var order = CreateOrder();
        order.Cancel();

        Assert.Throws<InvalidOperationException>(order.Confirm);
        Assert.Throws<InvalidOperationException>(order.Cancel);
    }

    [Fact]
    public void MarkPaymentAsPaid_TransitionsPendingPaymentToPaid()
    {
        var order = CreateOrder();

        order.MarkPaymentAsPaid();

        Assert.Equal(PaymentStatus.Paid, order.PaymentStatus);
        Assert.Throws<InvalidOperationException>(order.MarkPaymentAsPaid);
        Assert.Throws<InvalidOperationException>(order.MarkPaymentAsFailed);
    }

    [Fact]
    public void MarkPaymentAsFailed_TransitionsPendingPaymentToFailed()
    {
        var order = CreateOrder();

        order.MarkPaymentAsFailed();

        Assert.Equal(PaymentStatus.Failed, order.PaymentStatus);
        Assert.Throws<InvalidOperationException>(order.MarkPaymentAsPaid);
        Assert.Throws<InvalidOperationException>(order.MarkPaymentAsFailed);
        Assert.Throws<InvalidOperationException>(order.RefundPayment);
    }

    [Fact]
    public void RefundPayment_RequiresPaidAndTransitionsToRefunded()
    {
        var pending = CreateOrder();
        Assert.Throws<InvalidOperationException>(pending.RefundPayment);

        var paid = CreateOrder();
        paid.MarkPaymentAsPaid();
        paid.RefundPayment();

        Assert.Equal(PaymentStatus.Refunded, paid.PaymentStatus);
        Assert.Throws<InvalidOperationException>(paid.RefundPayment);
        Assert.Throws<InvalidOperationException>(paid.MarkPaymentAsPaid);
        Assert.Throws<InvalidOperationException>(paid.MarkPaymentAsFailed);
    }

    private static Order CreateOrder() => Order.Create("customer-1", AddressValue(),
        [Item(), new OrderItem(2, "Second", 10m, 2)], "INR");

    private static OrderItem Item() => new(1, "First", 5m, 3);

    private static Address AddressValue() => new("Customer", "123 Main Street", "City", "State", "Country", "12345");
}

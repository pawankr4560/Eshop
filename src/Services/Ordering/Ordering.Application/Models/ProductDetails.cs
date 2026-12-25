namespace Ordering.Application.Models;

public sealed record ProductDetails(int ProductId, string ProductName, decimal UnitPrice, int AvailableStock);

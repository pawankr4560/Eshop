using System.Text.Json;
using EShop.Contracts.Events;
using Microsoft.EntityFrameworkCore;
using Ordering.Application.Interfaces;
using Ordering.Domain.Entities;
using Ordering.Infrastructure.Data;
using Ordering.Infrastructure.Data.Entities;

namespace Ordering.Infrastructure.Repositories;

public sealed class OrderRepository : IOrderRepository
{
    private static readonly JsonSerializerOptions OutboxSerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly OrderingDbContext _context;

    public OrderRepository(OrderingDbContext context)
    {
        _context = context;
    }

    public Task<Order?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return _context.Orders
            .Include(order => order.Items)
            .SingleOrDefaultAsync(order => order.OrderId == orderId, cancellationToken);
    }

    public async Task<IReadOnlyCollection<Order>> GetByCustomerIdAsync(
        string customerId,
        CancellationToken cancellationToken)
    {
        return await _context.Orders
            .AsNoTracking()
            .Where(order => order.CustomerId == customerId)
            .Include(order => order.Items)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Order order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        await _context.Orders.AddAsync(order, cancellationToken);
    }

    public async Task AddOrderWithOutboxAsync(
        Order order,
        OrderCreatedIntegrationEvent integrationEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(integrationEvent);

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _context.Orders.AddAsync(order, cancellationToken);
            await _context.OutboxMessages.AddAsync(
                new OutboxMessage(
                    integrationEvent.EventId,
                    typeof(OrderCreatedIntegrationEvent).FullName!,
                    JsonSerializer.Serialize(integrationEvent, OutboxSerializerOptions),
                    integrationEvent.OccurredAtUtc.UtcDateTime),
                cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task AddOrderSagaWithOutboxAsync(
        Order order,
        OrderSaga saga,
        OrderCreatedIntegrationEvent orderCreatedEvent,
        InventoryReservationRequestedIntegrationEvent reservationRequestedEvent,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(saga);
        ArgumentNullException.ThrowIfNull(orderCreatedEvent);
        ArgumentNullException.ThrowIfNull(reservationRequestedEvent);
        if (saga.OrderId != order.OrderId || orderCreatedEvent.OrderId != order.OrderId || reservationRequestedEvent.OrderId != order.OrderId)
        {
            throw new ArgumentException("Order, Saga, and integration events must use the same OrderId.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await _context.Orders.AddAsync(order, cancellationToken);
            await _context.OrderSagas.AddAsync(saga, cancellationToken);
            await _context.OutboxMessages.AddRangeAsync(
            [
                CreateOutboxMessage(orderCreatedEvent, typeof(OrderCreatedIntegrationEvent)),
                CreateOutboxMessage(reservationRequestedEvent, typeof(InventoryReservationRequestedIntegrationEvent))
            ], cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private static OutboxMessage CreateOutboxMessage<TEvent>(TEvent integrationEvent, Type eventType)
    {
        var eventId = integrationEvent switch
        {
            OrderCreatedIntegrationEvent orderCreated => orderCreated.EventId,
            InventoryReservationRequestedIntegrationEvent reservationRequested => reservationRequested.EventId,
            _ => throw new ArgumentOutOfRangeException(nameof(integrationEvent))
        };
        var occurredAtUtc = integrationEvent switch
        {
            OrderCreatedIntegrationEvent orderCreated => orderCreated.OccurredAtUtc,
            InventoryReservationRequestedIntegrationEvent reservationRequested => reservationRequested.OccurredAtUtc,
            _ => throw new ArgumentOutOfRangeException(nameof(integrationEvent))
        };

        return new OutboxMessage(
            eventId,
            eventType.FullName!,
            JsonSerializer.Serialize(integrationEvent, integrationEvent!.GetType(), OutboxSerializerOptions),
            occurredAtUtc.UtcDateTime);
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}

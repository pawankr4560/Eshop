using Microsoft.EntityFrameworkCore;
using Marketing.Application.Interfaces;
using Marketing.Domain.Entities;
using Marketing.Infrastructure.Data;
using Marketing.Infrastructure.Exceptions;

namespace Marketing.Infrastructure.Repositories;

public sealed class CouponRepository : ICouponRepository
{
    private readonly MarketingDbContext _context;

    public CouponRepository(MarketingDbContext context)
    {
        _context = context;
    }

    public Task<Coupon?> GetByCodeAsync(string code, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var normalizedCode = code.Trim().ToUpperInvariant();
        return _context.Coupons.SingleOrDefaultAsync(
            coupon => coupon.Code == normalizedCode,
            cancellationToken);
    }

    public Task<Coupon?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return _context.Coupons.SingleOrDefaultAsync(coupon => coupon.Id == id, cancellationToken);
    }

    public async Task AddAsync(Coupon coupon, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(coupon);
        await _context.Coupons.AddAsync(coupon, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Coupon coupon, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(coupon);

        var entry = _context.Entry(coupon);
        int expectedUsageCount;
        if (entry.State == EntityState.Detached)
        {
            var persistedUsageCount = await _context.Coupons
                .AsNoTracking()
                .Where(existing => existing.Id == coupon.Id)
                .Select(existing => (int?)existing.CurrentUsageCount)
                .SingleOrDefaultAsync(cancellationToken);
            if (persistedUsageCount is null)
            {
                throw new CouponUsageConcurrencyException(coupon.Id);
            }

            expectedUsageCount = persistedUsageCount.Value;
        }
        else
        {
            expectedUsageCount = entry.OriginalValues.GetValue<int>(nameof(Coupon.CurrentUsageCount));
        }

        var requestedUsageCount = coupon.CurrentUsageCount;
        if (requestedUsageCount < expectedUsageCount ||
            requestedUsageCount > expectedUsageCount && requestedUsageCount - expectedUsageCount != 1)
        {
            throw new CouponUsageConcurrencyException(coupon.Id);
        }

        var isUsageIncrement = requestedUsageCount > expectedUsageCount;
        var query = _context.Coupons.Where(existing =>
            existing.Id == coupon.Id && existing.CurrentUsageCount == expectedUsageCount);
        if (isUsageIncrement)
        {
            query = query.Where(existing => existing.CurrentUsageCount < existing.MaximumUsageCount);
        }

        var affectedRows = await query.ExecuteUpdateAsync(
            setters => setters
                .SetProperty(existing => existing.CurrentUsageCount, requestedUsageCount)
                .SetProperty(existing => existing.IsActive, coupon.IsActive),
            cancellationToken);
        if (affectedRows != 1)
        {
            throw new CouponUsageConcurrencyException(coupon.Id);
        }

        if (entry.State != EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }
    }
}

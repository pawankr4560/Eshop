using Marketing.Domain.Entities;

namespace Marketing.Application.Interfaces;

public interface ICouponRepository
{
    Task<Coupon?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    Task<Coupon?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(Coupon coupon, CancellationToken cancellationToken);

    Task UpdateAsync(Coupon coupon, CancellationToken cancellationToken);
}

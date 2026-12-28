using Marketing.Domain.Entities;

namespace Marketing.Application.Interfaces;

public interface ICampaignRepository
{
    Task<IReadOnlyCollection<Campaign>> GetAllAsync(CancellationToken cancellationToken);

    Task<Campaign?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task AddAsync(Campaign campaign, CancellationToken cancellationToken);

    Task UpdateAsync(Campaign campaign, CancellationToken cancellationToken);
}

using Microsoft.EntityFrameworkCore;
using Marketing.Application.Interfaces;
using Marketing.Domain.Entities;
using Marketing.Infrastructure.Data;

namespace Marketing.Infrastructure.Repositories;

public sealed class CampaignRepository : ICampaignRepository
{
    private readonly MarketingDbContext _context;

    public CampaignRepository(MarketingDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyCollection<Campaign>> GetAllAsync(CancellationToken cancellationToken)
    {
        return await _context.Campaigns
            .AsNoTracking()
            .Include(campaign => campaign.Discounts)
            .ToListAsync(cancellationToken);
    }

    public Task<Campaign?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return _context.Campaigns
            .Include(campaign => campaign.Discounts)
            .SingleOrDefaultAsync(campaign => campaign.Id == id, cancellationToken);
    }

    public async Task AddAsync(Campaign campaign, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        await _context.Campaigns.AddAsync(campaign, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Campaign campaign, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        if (_context.Entry(campaign).State == EntityState.Detached)
        {
            _context.Campaigns.Update(campaign);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}

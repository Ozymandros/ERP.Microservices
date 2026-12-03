using Microsoft.EntityFrameworkCore;
using MyApp.Crm.Domain.Leads;
using MyApp.Shared.Infrastructure.Repositories;

namespace MyApp.Crm.Infrastructure.Data.Repositories;

/// <summary>
/// Provides Lead Repository functionality.
/// </summary>
public class LeadRepository : Repository<Lead, Guid>, ILeadRepository
{
    private readonly CrmDbContext _context;

    /// <summary>base.</summary>
    /// <param name="context">The context.</param>
    public LeadRepository(CrmDbContext context) : base(context)
    {
        _context = context;
    }

    /// <summary>Get By Id Async.</summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public override async Task<Lead?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Leads
            .Include(l => l.Notes)
            .Include(l => l.Tags).ThenInclude(t => t.Tag)
            .AsSplitQuery()
            .FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
    }

    /// <summary>Get By Id For Update Async.</summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<Lead?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _context.Leads.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);
    }

    /// <summary>List Async.</summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    public async Task<IEnumerable<Lead>> ListAsync(CancellationToken cancellationToken = default)
    {
        return await _context.Leads
            .AsNoTracking()
            .ToListAsync(cancellationToken);
    }
}


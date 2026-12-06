using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Investigations;
using Microsoft.EntityFrameworkCore;

namespace IncidentInvestigator.Infrastructure.DataAccess.Investigations;

public class InvestigationRepository(InvestigatorDbContext context, TimeProvider time) : IInvestigationRepository
{
    public async Task AddAsync(Investigation investigation, CancellationToken cancellationToken = default) =>
        await context.Investigations.AddAsync(investigation, cancellationToken);

    public Task<Investigation?> GetAsync(InvestigationId id, CancellationToken cancellationToken = default) =>
        context.Investigations.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<Investigation?> GetByIdempotencyKeyAsync(string key, CancellationToken cancellationToken = default) =>
        context.Investigations.FirstOrDefaultAsync(x => x.IdempotencyKey == key, cancellationToken);

    public Task UpdateAsync(Investigation investigation, CancellationToken cancellationToken = default)
    {
        if (context.Entry(investigation).State == EntityState.Detached) context.Investigations.Update(investigation);
        return Task.CompletedTask;
    }

    public async Task<int> PurgeAsync(TimeSpan olderThan, CancellationToken cancellationToken = default)
    {
        var cutoff = time.GetUtcNow() - olderThan;
        var expired = await context.Investigations.IgnoreQueryFilters()
            .Where(x => x.CompletedAt != null && x.CompletedAt < cutoff).ToListAsync(cancellationToken);
        if (expired.Count == 0) return 0;

        // Children are removed explicitly so providers without cascade support (InMemory) stay consistent.
        var ids = expired.Select(x => x.Id).ToList();
        context.Evidence.RemoveRange(await context.Evidence.IgnoreQueryFilters().Where(x => ids.Contains(x.InvestigationId)).ToListAsync(cancellationToken));
        context.Hypotheses.RemoveRange(await context.Hypotheses.IgnoreQueryFilters().Where(x => ids.Contains(x.InvestigationId)).ToListAsync(cancellationToken));
        context.ToolAudits.RemoveRange(await context.ToolAudits.IgnoreQueryFilters().Where(x => ids.Contains(x.InvestigationId)).ToListAsync(cancellationToken));
        context.Reports.RemoveRange(await context.Reports.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken));
        context.Investigations.RemoveRange(expired);
        await context.SaveChangesAsync(cancellationToken);
        return expired.Count;
    }
}

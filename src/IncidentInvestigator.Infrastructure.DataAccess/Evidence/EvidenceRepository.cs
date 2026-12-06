using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using Microsoft.EntityFrameworkCore;
using DomainEvidence = IncidentInvestigator.Domain.Evidence.Evidence;

namespace IncidentInvestigator.Infrastructure.DataAccess.Evidence;

public class EvidenceRepository(InvestigatorDbContext context) : IEvidenceRepository
{
    public async Task<DomainEvidence> AddOrGetExistingAsync(DomainEvidence evidence, CancellationToken cancellationToken = default)
    {
        var key = evidence.DeduplicationKey();
        var existing = await FindByKeyAsync(evidence.InvestigationId, key, cancellationToken);
        if (existing is not null) return existing;

        await context.Evidence.AddAsync(evidence, cancellationToken);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return evidence;
        }
        catch (DbUpdateException)
        {
            // Lost a race with an equivalent observation: discard ours and return the stored one.
            context.Entry(evidence).State = EntityState.Detached;
            return await FindByKeyAsync(evidence.InvestigationId, key, cancellationToken) ?? throw new InvalidOperationException("Evidence could not be stored.");
        }
    }

    public async Task<IReadOnlyList<DomainEvidence>> ListAsync(InvestigationId id, CancellationToken cancellationToken = default)
    {
        var rows = await context.Evidence.AsNoTracking().Where(x => x.InvestigationId == id).ToListAsync(cancellationToken);
        return rows.OrderBy(e => e.ObservedAt).ThenBy(e => e.Id.Value, StringComparer.Ordinal).ToList();
    }

    public Task<DomainEvidence?> GetAsync(InvestigationId id, EvidenceId evidenceId, CancellationToken cancellationToken = default) =>
        context.Evidence.AsNoTracking().FirstOrDefaultAsync(x => x.InvestigationId == id && x.Id == evidenceId, cancellationToken);

    private Task<DomainEvidence?> FindByKeyAsync(InvestigationId id, string key, CancellationToken ct) =>
        context.Evidence.AsNoTracking().FirstOrDefaultAsync(x => x.InvestigationId == id && x.DedupKey == key, ct);
}

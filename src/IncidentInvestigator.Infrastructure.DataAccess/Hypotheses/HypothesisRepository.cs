using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Hypotheses;
using Microsoft.EntityFrameworkCore;

namespace IncidentInvestigator.Infrastructure.DataAccess.Hypotheses;

public class HypothesisRepository(InvestigatorDbContext context) : IHypothesisRepository
{
    public async Task SaveAllAsync(InvestigationId id, IReadOnlyCollection<Hypothesis> hypotheses, CancellationToken cancellationToken = default)
    {
        var existing = await context.Hypotheses.Where(x => x.InvestigationId == id).ToListAsync(cancellationToken);
        var incoming = hypotheses.Select(h => h.Id).ToHashSet();
        context.Hypotheses.RemoveRange(existing.Where(e => !incoming.Contains(e.Id)));

        foreach (var hypothesis in hypotheses)
        {
            var match = existing.FirstOrDefault(e => e.Id == hypothesis.Id);
            if (match is null) context.Hypotheses.Add(hypothesis);
            else if (!ReferenceEquals(match, hypothesis))
            {
                context.Entry(match).State = EntityState.Detached;
                context.Hypotheses.Update(hypothesis);
            }
        }
    }

    public async Task<IReadOnlyList<Hypothesis>> ListAsync(InvestigationId id, CancellationToken cancellationToken = default)
    {
        var rows = await context.Hypotheses.AsNoTracking().Where(x => x.InvestigationId == id).ToListAsync(cancellationToken);
        return rows.OrderBy(h => h.Id.Value, StringComparer.Ordinal).ToList();
    }
}

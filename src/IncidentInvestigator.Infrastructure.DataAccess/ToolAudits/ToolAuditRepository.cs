using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.ToolAudits;
using Microsoft.EntityFrameworkCore;

namespace IncidentInvestigator.Infrastructure.DataAccess.ToolAudits;

public class ToolAuditRepository(InvestigatorDbContext context) : IToolAuditRepository
{
    public async Task AddAsync(ToolAuditEntry entry, CancellationToken cancellationToken = default) =>
        await context.ToolAudits.AddAsync(entry, cancellationToken);

    public async Task<IReadOnlyList<ToolAuditEntry>> ListAsync(InvestigationId investigationId, CancellationToken cancellationToken = default) =>
        await context.ToolAudits.AsNoTracking().Where(x => x.InvestigationId == investigationId).OrderBy(x => x.Id).ToListAsync(cancellationToken);
}

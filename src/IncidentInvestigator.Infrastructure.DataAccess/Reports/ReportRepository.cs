using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Reports;
using Microsoft.EntityFrameworkCore;

namespace IncidentInvestigator.Infrastructure.DataAccess.Reports;

public class ReportRepository(InvestigatorDbContext context) : IReportRepository
{
    public async Task SaveAsync(IncidentReport report, string markdown, CancellationToken cancellationToken = default)
    {
        var existing = await context.Reports.FirstOrDefaultAsync(x => x.Id == report.InvestigationId, cancellationToken);
        if (existing is null) await context.Reports.AddAsync(new StoredReport(report, markdown), cancellationToken);
        else existing.Replace(report, markdown);
    }

    public Task<StoredReport?> GetAsync(InvestigationId id, CancellationToken cancellationToken = default) =>
        context.Reports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
}

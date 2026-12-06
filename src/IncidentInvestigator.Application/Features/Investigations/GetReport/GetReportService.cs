using IncidentInvestigator.Domain;
using IncidentInvestigator.Application.Exceptions;
using IncidentInvestigator.Application.Features.Investigations.Exceptions;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;

namespace IncidentInvestigator.Application.Features.Investigations.GetReport;

public sealed class GetReportService(IInvestigationRepository investigations, IReportRepository reports) : IGetReportService
{
    public async Task<GetReportResult> GetReportAsync(GetReportQuery query, CancellationToken cancellationToken = default)
    {
        var inv = await investigations.GetAsync(new InvestigationId(query.InvestigationId), cancellationToken)
                  ?? throw new InvestigationNotFoundException(query.InvestigationId);
        var stored = await reports.GetAsync(inv.Id, cancellationToken);
        if (stored is not null) return new GetReportResult(stored.Report, stored.Markdown);
        throw inv.IsTerminal ? new ReportNotFoundException() : (BaseException)new InvestigationNotFinishedException(inv.Status.ToString());
    }
}

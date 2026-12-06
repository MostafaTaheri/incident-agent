using IncidentInvestigator.Domain.Abstractions;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Domain.ToolAudits;

namespace IncidentInvestigator.Domain;

public interface IInvestigatorUnitOfWork : IUnitOfWork
{
    IInvestigationRepository Investigations { get; }
    IEvidenceRepository Evidence { get; }
    IHypothesisRepository Hypotheses { get; }
    IReportRepository Reports { get; }
    IToolAuditRepository ToolAudits { get; }
}

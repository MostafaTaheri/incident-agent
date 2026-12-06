using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Domain.ToolAudits;
using IncidentInvestigator.Infrastructure.DataAccess.Evidence;
using IncidentInvestigator.Infrastructure.DataAccess.Hypotheses;
using IncidentInvestigator.Infrastructure.DataAccess.Investigations;
using IncidentInvestigator.Infrastructure.DataAccess.Reports;
using IncidentInvestigator.Infrastructure.DataAccess.ToolAudits;

namespace IncidentInvestigator.Infrastructure.DataAccess;

public class ApplicationUnitOfWork(InvestigatorDbContext dbContext, TimeProvider time)
    : BaseUnitOfWork(dbContext), IInvestigatorUnitOfWork
{
    private readonly InvestigatorDbContext _dbContext = dbContext;
    private IInvestigationRepository? _investigations;
    private IEvidenceRepository? _evidence;
    private IHypothesisRepository? _hypotheses;
    private IReportRepository? _reports;
    private IToolAuditRepository? _toolAudits;

    public IInvestigationRepository Investigations => _investigations ??= new InvestigationRepository(_dbContext, time);
    public IEvidenceRepository Evidence => _evidence ??= new EvidenceRepository(_dbContext);
    public IHypothesisRepository Hypotheses => _hypotheses ??= new HypothesisRepository(_dbContext);
    public IReportRepository Reports => _reports ??= new ReportRepository(_dbContext);
    public IToolAuditRepository ToolAudits => _toolAudits ??= new ToolAuditRepository(_dbContext);
}

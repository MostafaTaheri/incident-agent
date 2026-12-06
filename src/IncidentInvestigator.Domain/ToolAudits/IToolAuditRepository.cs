namespace IncidentInvestigator.Domain.ToolAudits;

public interface IToolAuditRepository
{
    Task AddAsync(ToolAuditEntry entry, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ToolAuditEntry>> ListAsync(InvestigationId investigationId, CancellationToken cancellationToken = default);
}

namespace IncidentInvestigator.Domain.Abstractions;

public class AuditInfo
{
    public required string OperatorId { get; set; }
    public string? OperatorName { get; set; } = string.Empty;
    public DateTime? At { get; set; } = null;
}
using IncidentInvestigator.Domain.Abstractions;
using IncidentInvestigator.Domain.ToolAudits.Enums;

namespace IncidentInvestigator.Domain.ToolAudits;

/// <summary>Append-only audit row for one tool call; the database generates the numeric id.</summary>
public sealed class ToolAuditEntry : Entity<long>, IAggregateRoot
{
    // For EF Core.
    private ToolAuditEntry() { CallId = null!; ToolName = null!; Arguments = null!; }

    public ToolAuditEntry(InvestigationId investigationId, string callId, string toolName, string arguments,
        ToolExecutionStatus status, string? reason, TimeSpan duration, DateTimeOffset at)
    {
        InvestigationId = investigationId; CallId = callId; ToolName = toolName;
        Arguments = arguments.Length > 2000 ? arguments[..2000] : arguments;
        Status = status; Reason = reason is { Length: > 1000 } r ? r[..1000] : reason; Duration = duration; At = at;
    }

    public InvestigationId InvestigationId { get; private set; }
    public string CallId { get; private set; }
    public string ToolName { get; private set; }
    public string Arguments { get; private set; }
    public ToolExecutionStatus Status { get; private set; }
    public string? Reason { get; private set; }
    public TimeSpan Duration { get; private set; }
    public DateTimeOffset At { get; private set; }
}

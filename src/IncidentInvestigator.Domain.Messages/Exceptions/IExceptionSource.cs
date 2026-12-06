namespace IncidentInvestigator.Domain.Messages;

public sealed record ExceptionRecord(DateTimeOffset At, string Service, string IssueId, string Type, string Message, int Count, string? Culprit, string? Transaction = null, string? CorrelationId = null);

public interface IExceptionSource
{
    Task<IReadOnlyList<ExceptionRecord>> RecentAsync(string service, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct);
    Task<IReadOnlyList<ExceptionRecord>> TopIssuesAsync(string service, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct);
    Task<ExceptionRecord?> GetIssueAsync(string service, string issueId, CancellationToken ct);
    Task<IReadOnlyList<(string Transaction, int Count)>> AffectedTransactionsAsync(string service, string issueId, CancellationToken ct);
}

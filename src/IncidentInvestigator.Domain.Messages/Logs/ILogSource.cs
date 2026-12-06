namespace IncidentInvestigator.Domain.Messages;

public sealed record LogRecord(DateTimeOffset At, string Service, string Level, string Message, string? CorrelationId = null, string? Exception = null);
public sealed record LogQuery(string Service, DateTimeOffset From, DateTimeOffset To, string? Text, string? Level, string? CorrelationId, bool ExceptionsOnly, int Limit);

public interface ILogSource
{
    Task<IReadOnlyList<LogRecord>> SearchAsync(LogQuery query, CancellationToken ct);
}

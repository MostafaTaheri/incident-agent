namespace IncidentInvestigator.Application.Features.Investigations.GetInvestigation;

public sealed record StatisticsResult(int Iterations, int ModelRequests, int ToolCalls, int RejectedToolCalls, long InputTokens, long OutputTokens, decimal EstimatedCostUsd, double DurationSeconds);

public sealed record InvestigationResult(
    Guid Id, string Status, bool IsTerminal, string Title, string ServiceName, string Environment,
    DateTimeOffset From, DateTimeOffset To, DateTimeOffset CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt,
    string? TerminationReason, StatisticsResult Statistics);

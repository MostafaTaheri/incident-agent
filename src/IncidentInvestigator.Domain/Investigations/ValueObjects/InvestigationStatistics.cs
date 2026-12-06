namespace IncidentInvestigator.Domain.Investigations.ValueObjects;

public sealed record InvestigationStatistics
{
    public int Iterations { get; init; }
    public int ModelRequests { get; init; }
    public int ToolCalls { get; init; }
    public int RejectedToolCalls { get; init; }
    public long InputTokens { get; init; }
    public long OutputTokens { get; init; }
    public decimal EstimatedCostUsd { get; init; }
    public TimeSpan Duration { get; init; }
    public long TotalTokens => InputTokens + OutputTokens;
}

namespace IncidentInvestigator.Application.Policies;

/// <summary>Configurable limits and guardrail settings applied to every investigation (TASK-016, TASK-018).</summary>
public sealed record InvestigationExecutionPolicy
{
    public int MaxIterations { get; init; } = 10;
    public int MaxToolCalls { get; init; } = 20;
    public TimeSpan InvestigationTimeout { get; init; } = TimeSpan.FromSeconds(180);
    public TimeSpan ToolTimeout { get; init; } = TimeSpan.FromSeconds(10);
    public int MaxConcurrentToolCalls { get; init; } = 3;
    public int MaxLogRecords { get; init; } = 100;
    public int MaxToolRetries { get; init; } = 1;
    public int MaxModelRequests { get; init; } = 25;
    public long MaxTotalTokens { get; init; } = 200_000;
    public decimal MaxCostUsd { get; init; } = 2.00m;
    public decimal CostPer1KInputTokensUsd { get; init; } = 0m;
    public decimal CostPer1KOutputTokensUsd { get; init; } = 0m;

    // Response sizing (TASK-014, TASK-018)
    public int MaxObservationsPerToolCall { get; init; } = 25;
    public int MaxObservationChars { get; init; } = 600;
    public int MaxToolResultCharsToModel { get; init; } = 6_000;
    public int MaxContextChars { get; init; } = 60_000;

    // Scope guardrails
    public IReadOnlyCollection<string> AllowedEnvironments { get; init; } = ["production", "staging", "development"];
    public IReadOnlyCollection<string>? AllowedTools { get; init; }
    public TimeSpan MaxTimeRange { get; init; } = TimeSpan.FromHours(24);
    public TimeSpan MaxFutureSkew { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Tools the harness itself runs (without the model) to collect initial evidence.</summary>
    public IReadOnlyCollection<string> InitialEvidenceTools { get; init; } =
        ["GetServiceHealth", "GetErrorRate", "GetLatencyMetrics", "GetRecentDeployments", "SearchLogs"];
}

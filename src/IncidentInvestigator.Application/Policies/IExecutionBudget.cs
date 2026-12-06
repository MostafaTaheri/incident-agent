namespace IncidentInvestigator.Application.Policies;

public enum BudgetViolation { None, Iterations, ToolCalls, Timeout, ModelRequests, Tokens, Cost }

/// <summary>Tracks resource consumption of one investigation run.</summary>
public interface IExecutionBudget
{
    int Iterations { get; }
    int ModelRequests { get; }
    int ToolCalls { get; }
    long InputTokens { get; }
    long OutputTokens { get; }
    decimal EstimatedCostUsd { get; }
    TimeSpan Elapsed { get; }
    BudgetViolation Violation { get; }

    /// <summary>Reserves one tool call; false (and records a violation) when the limit is reached.</summary>
    bool TryReserveToolCall();
    bool TryStartIteration();
    bool TryReserveModelRequest();
    void RecordUsage(long inputTokens, long outputTokens);
    /// <summary>Re-evaluates time/tokens/cost limits and returns the first violation.</summary>
    BudgetViolation Check();
}

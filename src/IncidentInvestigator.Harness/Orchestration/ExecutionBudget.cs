using System.Diagnostics;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Harness.Observability;

namespace IncidentInvestigator.Harness.Orchestration;

public sealed class ExecutionBudget : IExecutionBudget
{
    private readonly InvestigationExecutionPolicy _policy;
    private readonly TimeProvider _time;
    private readonly long _startTimestamp;
    private readonly object _gate = new();
    private int _iterations, _modelRequests, _toolCalls;
    private long _in, _out;
    private BudgetViolation _violation = BudgetViolation.None;

    public ExecutionBudget(InvestigationExecutionPolicy policy, TimeProvider time)
    {
        _policy = policy; _time = time; _startTimestamp = time.GetTimestamp();
    }

    public int Iterations { get { lock (_gate) return _iterations; } }
    public int ModelRequests { get { lock (_gate) return _modelRequests; } }
    public int ToolCalls { get { lock (_gate) return _toolCalls; } }
    public long InputTokens { get { lock (_gate) return _in; } }
    public long OutputTokens { get { lock (_gate) return _out; } }
    public BudgetViolation Violation { get { lock (_gate) return _violation; } }
    public TimeSpan Elapsed => _time.GetElapsedTime(_startTimestamp);

    public decimal EstimatedCostUsd
    {
        get { lock (_gate) return _in / 1000m * _policy.CostPer1KInputTokensUsd + _out / 1000m * _policy.CostPer1KOutputTokensUsd; }
    }

    public bool TryReserveToolCall()
    {
        lock (_gate)
        {
            if (_toolCalls >= _policy.MaxToolCalls) { Violate(BudgetViolation.ToolCalls); return false; }
            _toolCalls++; return true;
        }
    }

    public bool TryStartIteration()
    {
        lock (_gate)
        {
            if (_iterations >= _policy.MaxIterations) { Violate(BudgetViolation.Iterations); return false; }
            _iterations++; return true;
        }
    }

    public bool TryReserveModelRequest()
    {
        lock (_gate)
        {
            if (_modelRequests >= _policy.MaxModelRequests) { Violate(BudgetViolation.ModelRequests); return false; }
            _modelRequests++; return true;
        }
    }

    public void RecordUsage(long inputTokens, long outputTokens)
    {
        lock (_gate) { _in += Math.Max(0, inputTokens); _out += Math.Max(0, outputTokens); }
    }

    public BudgetViolation Check()
    {
        lock (_gate)
        {
            if (_violation != BudgetViolation.None) return _violation;
            if (Elapsed >= _policy.InvestigationTimeout) Violate(BudgetViolation.Timeout);
            else if (_in + _out >= _policy.MaxTotalTokens) Violate(BudgetViolation.Tokens);
            else if (_policy.MaxCostUsd > 0 && EstimatedCostUsdUnlocked() >= _policy.MaxCostUsd) Violate(BudgetViolation.Cost);
            return _violation;
        }
    }

    private decimal EstimatedCostUsdUnlocked() => _in / 1000m * _policy.CostPer1KInputTokensUsd + _out / 1000m * _policy.CostPer1KOutputTokensUsd;

    private void Violate(BudgetViolation v)
    {
        if (_violation != BudgetViolation.None) return;
        _violation = v;
        HarnessTelemetry.BudgetViolations.Add(1, new KeyValuePair<string, object?>("kind", v.ToString()));
    }
}

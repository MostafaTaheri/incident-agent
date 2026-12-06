using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace IncidentInvestigator.Harness.Observability;

/// <summary>ActivitySource and Meter for harness telemetry. Prompt and tool-output contents are never attached (TASK-019).</summary>
public static class HarnessTelemetry
{
    public const string Name = "IncidentInvestigator";

    public static readonly ActivitySource ActivitySource = new(Name);
    public static readonly Meter Meter = new(Name);

    public static readonly Histogram<double> InvestigationDuration = Meter.CreateHistogram<double>("investigation.duration", "s", "Investigation wall-clock duration");
    public static readonly Counter<long> InvestigationsCompleted = Meter.CreateCounter<long>("investigation.completed", description: "Investigations by terminal status");
    public static readonly Counter<long> ToolCalls = Meter.CreateCounter<long>("tool.calls", description: "Tool calls by tool and status");
    public static readonly Counter<long> ToolFailures = Meter.CreateCounter<long>("tool.failures", description: "Failed or timed-out tool calls");
    public static readonly Histogram<double> ToolDuration = Meter.CreateHistogram<double>("tool.duration", "ms", "Tool execution latency");
    public static readonly Histogram<double> ModelLatency = Meter.CreateHistogram<double>("model.latency", "ms", "Model request latency");
    public static readonly Counter<long> ModelTokens = Meter.CreateCounter<long>("model.tokens", description: "Model tokens by direction");
    public static readonly Counter<long> BudgetViolations = Meter.CreateCounter<long>("budget.violations", description: "Budget violations by kind");
}

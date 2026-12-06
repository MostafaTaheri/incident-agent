using IncidentInvestigator.Application.Abstractions;

namespace IncidentInvestigator.Harness.Tools;

public sealed class DelegateTool(ToolDefinition definition, Func<ToolExecutionContext, ToolArguments, CancellationToken, Task<ToolOutput>> handler) : IInvestigationTool
{
    public ToolDefinition Definition { get; } = definition;
    public Task<ToolOutput> ExecuteAsync(ToolExecutionContext context, ToolArguments arguments, CancellationToken ct) => handler(context, arguments, ct);
}

internal static class P
{
    public static ToolParameter Service() => new("service", ToolParameterType.String, "Service name (must be in the investigation scope).", Required: true);
    public static ToolParameter From() => new("from", ToolParameterType.DateTime, "Window start (defaults to the investigation window).");
    public static ToolParameter To() => new("to", ToolParameterType.DateTime, "Window end (defaults to the investigation window).");
    public static ToolParameter Limit(string d = "Maximum records to return.") => new("limit", ToolParameterType.Integer, d);
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace IncidentAgent.Tools;

public interface ITool
{
    string Name { get; }
    string Description { get; }
    JsonNode InputSchema { get; }
    /// <summary>True for tools that read production data (their output gets an evidence ID).</summary>
    bool ProducesEvidence => true;
    Task<string> ExecuteAsync(JsonElement input, CancellationToken ct);
}

public sealed record ToolResult(string? EvidenceId, string Content, bool IsError);

/// <summary>Marker for tools that change production. Always routed through the approval gate; never auto-run.</summary>
public interface IActionTool : ITool { }

using System.Text.Json;

namespace IncidentAgent.Llm;

/// <summary>Replays a fixed script of tool calls (offline demo, evals and tests). One script step = one model turn.</summary>
public sealed class ScriptedLlmClient(IEnumerable<IReadOnlyList<(string Tool, JsonElement Input)>> steps) : ILlmClient
{
    private readonly Queue<IReadOnlyList<(string Tool, JsonElement Input)>> _steps = new(steps);
    private int _n;

    public Task<LlmResponse> CompleteAsync(string system, IReadOnlyList<Message> messages,
        IReadOnlyList<ToolDefinition> tools, CancellationToken ct)
    {
        if (_steps.Count == 0)
            return Task.FromResult(new LlmResponse([new TextBlock("(script exhausted)")], "end_turn", 10, 5));
        var calls = _steps.Dequeue();
        var blocks = calls.Select(c => (Block)new ToolUseBlock($"toolu_{++_n}", c.Tool, c.Input)).ToList();
        return Task.FromResult(new LlmResponse(blocks, "tool_use", 100, 50));
    }

    /// <summary>script.json: [[{"tool":"get_alert","input":{}}], [...], ...]</summary>
    public static ScriptedLlmClient FromFile(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var steps = doc.RootElement.EnumerateArray().Select(step =>
            (IReadOnlyList<(string, JsonElement)>)step.EnumerateArray()
                .Select(c => (c.GetProperty("tool").GetString()!, c.GetProperty("input").Clone())).ToList()).ToList();
        return new ScriptedLlmClient(steps);
    }
}

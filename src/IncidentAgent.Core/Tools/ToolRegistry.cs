using System.Text.Json;
using IncidentAgent.Harness;
using IncidentAgent.Llm;

namespace IncidentAgent.Tools;

/// <summary>Allowlist, approval gate, cache, rate limit, timeout, output cap, redaction and injection wrapping for every tool call.</summary>
public sealed class ToolRegistry(IEnumerable<ITool> tools, TimeSpan? timeout = null, int maxOutputChars = 8_000,
    IApprover? approver = null, RateLimiter? limiter = null)
{
    private readonly Dictionary<string, ITool> _tools = tools.ToDictionary(t => t.Name);
    private readonly Dictionary<string, ToolResult> _cache = [];
    private readonly HashSet<string> _issued = [];
    private int _n;

    public int CacheHits { get; private set; }

    public IReadOnlyList<ToolDefinition> Definitions =>
        _tools.Values.Select(t => new ToolDefinition(t.Name, t.Description, t.InputSchema)).ToList();

    public bool IsKnownEvidence(string id) => _issued.Contains(id);

    public async Task<ToolResult> ExecuteAsync(string name, JsonElement input, CancellationToken ct)
    {
        // Allowlist: only registered tools can run.
        if (!_tools.TryGetValue(name, out var tool))
            return new ToolResult(null, $"Tool '{name}' is not available. Available: {string.Join(", ", _tools.Keys)}", true);

        // Anything that changes production needs a human.
        if (tool is IActionTool)
        {
            if (approver is null || !await approver.ApproveAsync(name, input.GetRawText(), ct))
                return new ToolResult(null, $"Action '{name}' was NOT approved by a human. Do not retry; suggest it as a next step instead.", true);
        }

        var key = name + "|" + input.GetRawText();
        if (tool.ProducesEvidence && _cache.TryGetValue(key, out var cached)) { CacheHits++; return cached; }

        if (limiter is not null && !limiter.TryAcquire())
            return new ToolResult(null, "Rate limit exceeded for tool calls; narrow your plan and continue with what you have.", true);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? TimeSpan.FromSeconds(15));
        string output;
        try { output = await tool.ExecuteAsync(input, cts.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { return new ToolResult(null, $"Tool '{name}' timed out.", true); }
        catch (Exception e) when (e is not OperationCanceledException)
        { return new ToolResult(null, $"Tool '{name}' failed: {e.Message}", true); }

        output = Redactor.Redact(output);
        if (output.Length > maxOutputChars)
            output = output[..maxOutputChars] + $"\n[truncated {output.Length - maxOutputChars} chars; narrow your query]";

        if (!tool.ProducesEvidence) return new ToolResult(null, output, false);
        var id = $"E{++_n}";
        _issued.Add(id);
        var result = new ToolResult(id, InjectionGuard.Wrap(id, name, output), false);
        _cache[key] = result;
        return result;
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace IncidentAgent.Tools;

/// <summary>Default log window around the alert start so queries begin at the incident, not at the dawn of time.</summary>
public sealed record TimeWindow(DateTimeOffset From, DateTimeOffset To)
{
    public static readonly TimeSpan MaxRange = TimeSpan.FromHours(6);

    public static TimeWindow? FromAlert(string dir, TimeSpan? pad = null)
    {
        var path = Path.Combine(dir, "alert.json");
        if (!File.Exists(path)) return null;
        using var d = JsonDocument.Parse(File.ReadAllText(path));
        return DateTimeOffset.TryParse(d.RootElement.S("started_at"), out var start) ? Around(start, pad) : null;
    }

    public static TimeWindow Around(DateTimeOffset start, TimeSpan? pad = null)
    {
        var p = pad ?? TimeSpan.FromMinutes(30);
        return new TimeWindow(start - p, start + p);
    }

    /// <summary>Model-supplied from/to (ISO-8601) override the default; the result is always ordered and at most MaxRange wide.</summary>
    public static TimeWindow Resolve(JsonElement input, TimeWindow? dflt, DateTimeOffset? now = null)
    {
        var n = now ?? DateTimeOffset.UtcNow;
        var from = DateTimeOffset.TryParse(input.S("from"), out var f) ? f : dflt?.From ?? n.AddHours(-1);
        var to = DateTimeOffset.TryParse(input.S("to"), out var t) ? t : dflt?.To ?? n;
        if (to <= from) to = from.AddMinutes(1);
        if (to - from > MaxRange) from = to - MaxRange;
        return new TimeWindow(from, to);
    }
}

public sealed class GetTracesTool(string dir) : ITool
{
    public string Name => "get_traces";
    public string Description => "Find slow or erroring spans and the service dependency map. Optional filters: service, errors_only.";
    public JsonNode InputSchema => Schema.Obj(new() { ["service"] = Schema.Str("service name"), ["errors_only"] = new JsonObject { ["type"] = "boolean" } });
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var path = Path.Combine(dir, "traces.json");
        if (!File.Exists(path)) return "No trace data available.";
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path, ct));
        var svc = input.S("service");
        var errorsOnly = input.ValueKind == JsonValueKind.Object && input.TryGetProperty("errors_only", out var eo) && eo.ValueKind == JsonValueKind.True;
        var spans = doc.RootElement.GetProperty("spans").EnumerateArray()
            .Where(s => svc is null || string.Equals(s.S("service"), svc, StringComparison.OrdinalIgnoreCase))
            .Where(s => !errorsOnly || s.S("status") == "error")
            .OrderByDescending(s => s.GetProperty("duration_ms").GetDouble()).Take(20).Select(s => s.GetRawText());
        return "dependencies: " + doc.RootElement.GetProperty("dependencies").GetRawText() + "\nspans (slowest first):\n" + string.Join("\n", spans);
    }
}

public sealed class GetCommitsTool(string dir) : ITool
{
    public string Name => "get_commits";
    public string Description => "Read-only: recent commits for a service (sha, author, files, message). Optional filter: service.";
    public JsonNode InputSchema => Schema.Obj(new() { ["service"] = Schema.Str("service name") });
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var path = Path.Combine(dir, "commits.json");
        if (!File.Exists(path)) return "No commit data available.";
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path, ct));
        var svc = input.S("service");
        return string.Join("\n", doc.RootElement.EnumerateArray()
            .Where(c => svc is null || string.Equals(c.S("service"), svc, StringComparison.OrdinalIgnoreCase)).Select(c => c.GetRawText()));
    }
}

/// <summary>Simulated remediation. Real adapters would implement IActionTool the same way. Never runs without approval.</summary>
public sealed class SimulatedActionTool(string name, string description) : IActionTool
{
    public string Name => name;
    public string Description => description + " REQUIRES HUMAN APPROVAL.";
    public JsonNode InputSchema => Schema.Obj(new() { ["service"] = Schema.Str("target service"), ["reason"] = Schema.Str("why") }, "service", "reason");
    public bool ProducesEvidence => false;
    public Task<string> ExecuteAsync(JsonElement input, CancellationToken ct) =>
        Task.FromResult($"[simulated] {name} executed on {input.S("service")}");

    public static IEnumerable<ITool> Defaults() =>
    [
        new SimulatedActionTool("restart_service", "Restart a service."),
        new SimulatedActionTool("rollback_deploy", "Roll a service back to its previous version."),
        new SimulatedActionTool("scale_service", "Scale a service up."),
    ];
}

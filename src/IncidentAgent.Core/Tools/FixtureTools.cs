using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IncidentAgent.Harness;

namespace IncidentAgent.Tools;

public static class Schema
{
    public static JsonNode Obj(JsonObject props, params string[] required) => new JsonObject
    {
        ["type"] = "object", ["properties"] = props, ["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray()),
    };
    public static JsonObject Str(string desc) => new() { ["type"] = "string", ["description"] = desc };
    public static JsonObject Int(string desc) => new() { ["type"] = "integer", ["description"] = desc };
}

public static class Args
{
    public static string? S(this JsonElement e, string k) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    public static int? I(this JsonElement e, string k) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.TryGetInt32(out var i) ? i : null;
}

public sealed class GetAlertTool(string dir) : ITool
{
    public string Name => "get_alert";
    public string Description => "Fetch the triggering alert/incident record (service, symptom, start time).";
    public JsonNode InputSchema => Schema.Obj([]);
    public Task<string> ExecuteAsync(JsonElement input, CancellationToken ct) => File.ReadAllTextAsync(Path.Combine(dir, "alert.json"), ct);
}

public sealed class QueryLogsTool(string dir, TimeWindow? window = null) : ITool
{
    public string Name => "query_logs";
    public string Description => "Search application logs. Filter by service, level, substring and time window (ISO-8601). Returns at most `limit` lines (default 30). If from/to are omitted the window defaults to the alert start time +/- 30 minutes.";
    public JsonNode InputSchema => Schema.Obj(new()
    {
        ["service"] = Schema.Str("service name"), ["level"] = Schema.Str("ERROR|WARN|INFO"),
        ["contains"] = Schema.Str("case-insensitive substring"), ["from"] = Schema.Str("ISO-8601 start"),
        ["to"] = Schema.Str("ISO-8601 end"), ["limit"] = Schema.Int("max lines"),
    });
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var from = DateTimeOffset.TryParse(input.S("from"), out var f) ? f : (window?.From ?? DateTimeOffset.MinValue);
        var to = DateTimeOffset.TryParse(input.S("to"), out var t) ? t : (window?.To ?? DateTimeOffset.MaxValue);
        var limit = Math.Clamp(input.I("limit") ?? 30, 1, 100);
        var rows = new List<string>();
        var total = 0;
        foreach (var line in await File.ReadAllLinesAsync(Path.Combine(dir, "logs.jsonl"), ct))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var d = JsonDocument.Parse(line);
            var r = d.RootElement;
            var ts = DateTimeOffset.Parse(r.GetProperty("ts").GetString()!);
            if (ts < from || ts > to) continue;
            if (input.S("service") is { } s && !string.Equals(r.S("service"), s, StringComparison.OrdinalIgnoreCase)) continue;
            if (input.S("level") is { } l && !string.Equals(r.S("level"), l, StringComparison.OrdinalIgnoreCase)) continue;
            if (input.S("contains") is { } c && !(r.S("message") ?? "").Contains(c, StringComparison.OrdinalIgnoreCase)) continue;
            total++;
            if (rows.Count < limit) rows.Add($"{r.S("ts")} {r.S("level")} {r.S("service")}: {r.S("message")}");
        }
        return $"{total} matching lines (showing {rows.Count})\n" + string.Join("\n", rows);
    }
}

public sealed class QueryMetricsTool(string dir) : ITool
{
    public string Name => "query_metrics";
    public string Description => "Summarise a metric time series (min/max/avg/last plus anomaly window). Omit `metric` to list available metrics.";
    public JsonNode InputSchema => Schema.Obj(new() { ["metric"] = Schema.Str("metric name") });
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir, "metrics.json"), ct));
        var root = doc.RootElement;
        var name = input.S("metric");
        if (name is null) return "Available metrics: " + string.Join(", ", root.EnumerateObject().Select(p => p.Name));
        if (!root.TryGetProperty(name, out var series)) return $"Unknown metric '{name}'. Available: " + string.Join(", ", root.EnumerateObject().Select(p => p.Name));
        var pts = series.EnumerateArray().Select(p => (Ts: p.GetProperty("ts").GetString()!, V: p.GetProperty("value").GetDouble())).ToList();
        return MetricSummary.Summarise(name, pts);
    }
}

public sealed class ListDeploysTool(string dir) : ITool
{
    public string Name => "list_changes";
    public string Description => "List recent deploys, config changes and feature-flag flips with timestamps and authors.";
    public JsonNode InputSchema => Schema.Obj(new() { ["service"] = Schema.Str("optional service filter") });
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(dir, "deploys.json"), ct));
        var svc = input.S("service");
        var rows = doc.RootElement.EnumerateArray()
            .Where(e => svc is null || string.Equals(e.S("service"), svc, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.GetRawText());
        return string.Join("\n", rows);
    }
}

public sealed class SearchRunbooksTool(string dir) : ITool
{
    public string Name => "search_runbooks";
    public string Description => "Keyword search over runbooks and past postmortems.";
    public JsonNode InputSchema => Schema.Obj(new() { ["query"] = Schema.Str("keywords") }, "query");
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var words = (input.S("query") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var rb = Path.Combine(dir, "runbooks");
        if (!Directory.Exists(rb) || words.Length == 0) return "No runbooks found.";
        var hits = new List<string>();
        foreach (var f in Directory.GetFiles(rb, "*.md"))
        {
            var text = await File.ReadAllTextAsync(f, ct);
            if (words.Any(w => text.Contains(w, StringComparison.OrdinalIgnoreCase)))
                hits.Add($"## {Path.GetFileName(f)}\n{text}");
        }
        return hits.Count == 0 ? "No matching runbooks." : string.Join("\n\n", hits);
    }
}

public sealed class ScratchpadTool(Scratchpad pad) : ITool
{
    public string Name => "scratchpad";
    public string Description => "Record an investigation note. kind: fact | hypothesis | ruled_out. Notes persist across context compaction; cite evidence IDs in the text.";
    public JsonNode InputSchema => Schema.Obj(new() { ["kind"] = Schema.Str("fact|hypothesis|ruled_out"), ["text"] = Schema.Str("the note") }, "kind", "text");
    public bool ProducesEvidence => false;
    public Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var kind = input.S("kind") ?? "";
        if (!Scratchpad.Kinds.Contains(kind)) return Task.FromResult($"Invalid kind. Use one of: {string.Join(", ", Scratchpad.Kinds)}");
        pad.Add(kind, input.S("text") ?? "");
        return Task.FromResult($"Noted ({pad.Count} notes).");
    }
}

/// <summary>min/max/avg/last plus anomaly window (points above 2x the baseline of the first third). Shared by fixture and live metrics tools.</summary>
public static class MetricSummary
{
    public static string Summarise(string name, IReadOnlyList<(string Ts, double V)> pts)
    {
        if (pts.Count == 0) return $"{name}: no data points in the window.";
        var baseline = pts.Take(Math.Max(1, pts.Count / 3)).Average(p => p.V);
        var anomalous = pts.Where(p => baseline > 0 ? p.V > baseline * 2 : p.V > 0).ToList();
        var sb = new StringBuilder($"{name}: n={pts.Count} min={pts.Min(p => p.V):0.##} max={pts.Max(p => p.V):0.##} avg={pts.Average(p => p.V):0.##} last={pts[^1].V:0.##} baseline={baseline:0.##}\n");
        sb.Append(anomalous.Count == 0 ? "No anomaly (no point above 2x baseline)." :
            $"Anomaly: {anomalous.Count} points above 2x baseline from {anomalous[0].Ts} to {anomalous[^1].Ts} (peak {anomalous.Max(p => p.V):0.##}).");
        return sb.ToString();
    }
}

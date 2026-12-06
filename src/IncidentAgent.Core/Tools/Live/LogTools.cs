using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IncidentAgent.Tools.Live;

internal static class LogFormat
{
    public static JsonNode Schema_() => Schema.Obj(new()
    {
        ["service"] = Schema.Str("service name"), ["level"] = Schema.Str("ERROR|WARN|INFO"),
        ["contains"] = Schema.Str("substring (case-sensitive for Loki)"), ["from"] = Schema.Str("ISO-8601 start"),
        ["to"] = Schema.Str("ISO-8601 end (max 6h range)"), ["limit"] = Schema.Int("max lines"),
    });
    public const string Desc = "Search application logs. Filter by service, level, substring and time window (ISO-8601). Returns at most `limit` lines (default 30). If from/to are omitted the window defaults to the alert start time +/- 30 minutes.";
    public static string Render(IReadOnlyList<(DateTimeOffset Ts, string Line)> rows, int limit, long? total = null)
    {
        var shown = rows.OrderBy(r => r.Ts).Take(limit).ToList();
        return $"{total ?? rows.Count} matching lines (showing {shown.Count})\n" +
               string.Join("\n", shown.Select(r => $"{r.Ts:yyyy-MM-ddTHH:mm:ssZ} {r.Line}"));
    }
}

/// <summary>Grafana Loki: GET /loki/api/v1/query_range. The LogQL selector is built from validated parameters only.</summary>
public sealed class LokiLogsTool(HttpBackend http, TimeWindow? window, string? defaultService = null, string serviceLabel = "service") : ITool
{
    public string Name => "query_logs";
    public string Description => LogFormat.Desc;
    public JsonNode InputSchema => LogFormat.Schema_();

    public static string BuildQuery(string label, string service, string? level, string? contains)
    {
        var q = $"{{{QuerySafe.Ident(label, "label")}=\"{QuerySafe.Quoted(QuerySafe.Ident(service, "service"))}\"}}";
        if (level is not null) q += $" |= \"{QuerySafe.Ident(level, "level").ToUpperInvariant()}\"";
        if (!string.IsNullOrEmpty(contains)) q += $" |= \"{QuerySafe.Quoted(contains)}\"";
        return q;
    }

    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var svc = input.S("service") ?? defaultService ?? throw new ArgumentException("service is required");
        var w = TimeWindow.Resolve(input, window);
        var limit = Math.Clamp(input.I("limit") ?? 30, 1, 100);
        var query = BuildQuery(serviceLabel, svc, input.S("level"), input.S("contains"));
        using var doc = await http.GetJsonAsync("loki/api/v1/query_range",
        [
            ("query", query), ("start", NanoSeconds(w.From)), ("end", NanoSeconds(w.To)),
            ("limit", limit.ToString(CultureInfo.InvariantCulture)), ("direction", "forward"),
        ], ct);
        var rows = new List<(DateTimeOffset, string)>();
        foreach (var stream in doc.RootElement.GetProperty("data").GetProperty("result").EnumerateArray())
            foreach (var v in stream.GetProperty("values").EnumerateArray())
            {
                var ns = long.Parse(v[0].GetString()!, CultureInfo.InvariantCulture);
                rows.Add((DateTimeOffset.FromUnixTimeMilliseconds(ns / 1_000_000), $"{svc}: {v[1].GetString()}"));
            }
        return LogFormat.Render(rows, limit);
    }
    private static string NanoSeconds(DateTimeOffset t) => (t.ToUnixTimeMilliseconds() * 1_000_000).ToString(CultureInfo.InvariantCulture);
}

/// <summary>Elasticsearch / OpenSearch: POST {index}/_search with a bool filter. Field names are configurable.</summary>
public sealed class ElasticLogsTool(HttpBackend http, string index, TimeWindow? window, string? defaultService = null,
    IReadOnlyDictionary<string, string>? fields = null) : ITool
{
    public string Name => "query_logs";
    public string Description => LogFormat.Desc;
    public JsonNode InputSchema => LogFormat.Schema_();
    private string F(string k, string d) => fields is not null && fields.TryGetValue(k, out var v) ? v : d;

    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var svc = input.S("service") ?? defaultService ?? throw new ArgumentException("service is required");
        var w = TimeWindow.Resolve(input, window);
        var limit = Math.Clamp(input.I("limit") ?? 30, 1, 100);
        var tsF = F("timestamp", "@timestamp"); var msgF = F("message", "message"); var svcF = F("service", "service"); var lvlF = F("level", "level");
        var filter = new JsonArray
        {
            new JsonObject { ["range"] = new JsonObject { [tsF] = new JsonObject { ["gte"] = w.From.ToString("o"), ["lte"] = w.To.ToString("o") } } },
            new JsonObject { ["term"] = new JsonObject { [svcF] = QuerySafe.Ident(svc, "service") } },
        };
        if (input.S("level") is { } lvl) filter.Add(new JsonObject { ["term"] = new JsonObject { [lvlF] = QuerySafe.Ident(lvl, "level").ToUpperInvariant() } });
        var bool_ = new JsonObject { ["filter"] = filter };
        if (input.S("contains") is { Length: > 0 } c) bool_["must"] = new JsonArray(new JsonObject { ["match_phrase"] = new JsonObject { [msgF] = c } });
        var body = new JsonObject
        {
            ["size"] = limit, ["track_total_hits"] = true,
            ["sort"] = new JsonArray(new JsonObject { [tsF] = "asc" }),
            ["query"] = new JsonObject { ["bool"] = bool_ },
        };
        using var doc = await http.PostJsonAsync($"{QuerySafe.Index(index)}/_search", body.ToJsonString(), ct);
        var hits = doc.RootElement.GetProperty("hits");
        long total = hits.TryGetProperty("total", out var t) ? (t.ValueKind == JsonValueKind.Object ? t.GetProperty("value").GetInt64() : t.GetInt64()) : 0;
        var rows = new List<(DateTimeOffset, string)>();
        foreach (var h in hits.GetProperty("hits").EnumerateArray())
        {
            var src = h.GetProperty("_source");
            if (!DateTimeOffset.TryParse(src.S(tsF), out var ts)) continue;
            rows.Add((ts, $"{src.S(lvlF)} {src.S(svcF) ?? svc}: {src.S(msgF)}"));
        }
        return LogFormat.Render(rows, limit, total);
    }
}

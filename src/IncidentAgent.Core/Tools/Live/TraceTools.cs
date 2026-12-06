using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IncidentAgent.Tools.Live;

internal sealed record SpanRec(string Service, string Op, bool Error, double DurationMs, string SpanId, string? ParentId, string? Detail);

internal static class TraceFormat
{
    public static JsonNode Schema_() => Schema.Obj(new() { ["service"] = Schema.Str("service name (defaults to the alerting service)"), ["errors_only"] = new JsonObject { ["type"] = "boolean" } });
    public const string Desc = "Find slow or erroring spans and the service dependency map. Optional filters: service, errors_only. Window is the alert start +/- 30 minutes.";

    public static bool ErrorsOnly(JsonElement input) =>
        input.ValueKind == JsonValueKind.Object && input.TryGetProperty("errors_only", out var eo) && eo.ValueKind == JsonValueKind.True;

    /// <summary>Same shape as the fixture tool. Dependencies are derived from parent/child spans that cross services.</summary>
    public static string Render(IReadOnlyList<SpanRec> spans, bool errorsOnly)
    {
        if (spans.Count == 0) return "No traces found for the window.";
        var byId = spans.GroupBy(s => s.SpanId).ToDictionary(g => g.Key, g => g.First());
        var deps = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var s in spans)
            if (s.ParentId is not null && byId.TryGetValue(s.ParentId, out var p) && p.Service != s.Service)
            {
                if (!deps.TryGetValue(p.Service, out var set)) deps[p.Service] = set = new SortedSet<string>(StringComparer.Ordinal);
                set.Add(s.Service);
            }
        var lines = spans.Where(s => !errorsOnly || s.Error).OrderByDescending(s => s.DurationMs).Take(20)
            .Select(s => JsonSerializer.Serialize(new { service = s.Service, op = s.Op, status = s.Error ? "error" : "ok", duration_ms = Math.Round(s.DurationMs, 1), error = s.Detail }));
        return "dependencies: " + JsonSerializer.Serialize(deps) + "\nspans (slowest first):\n" + string.Join("\n", lines);
    }
}

/// <summary>Jaeger query API: GET /api/traces. Times are microseconds.</summary>
public sealed class JaegerTracesTool(HttpBackend http, TimeWindow? window, string? defaultService = null) : ITool
{
    public string Name => "get_traces";
    public string Description => TraceFormat.Desc;
    public JsonNode InputSchema => TraceFormat.Schema_();
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var svc = QuerySafe.Ident(input.S("service") ?? defaultService, "service");
        var w = TimeWindow.Resolve(input, window);
        using var doc = await http.GetJsonAsync("api/traces",
        [
            ("service", svc), ("start", (w.From.ToUnixTimeMilliseconds() * 1000).ToString(CultureInfo.InvariantCulture)),
            ("end", (w.To.ToUnixTimeMilliseconds() * 1000).ToString(CultureInfo.InvariantCulture)), ("limit", "20"),
        ], ct);
        var spans = new List<SpanRec>();
        foreach (var trace in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            var procs = trace.GetProperty("processes");
            foreach (var s in trace.GetProperty("spans").EnumerateArray())
            {
                var service = procs.TryGetProperty(s.S("processID") ?? "", out var p) ? p.S("serviceName") ?? "?" : "?";
                var tags = s.TryGetProperty("tags", out var t) ? t.EnumerateArray().ToList() : [];
                string? Tag(string k) => tags.FirstOrDefault(x => x.S("key") == k) is { ValueKind: JsonValueKind.Object } x && x.TryGetProperty("value", out var v) ? v.ToString() : null;
                var status = int.TryParse(Tag("http.status_code"), out var code) ? code : 0;
                var isErr = string.Equals(Tag("error"), "true", StringComparison.OrdinalIgnoreCase) || status >= 500;
                var parent = s.TryGetProperty("references", out var refs)
                    ? refs.EnumerateArray().FirstOrDefault(r => r.S("refType") == "CHILD_OF").S("spanID") : null;
                spans.Add(new SpanRec(service, s.S("operationName") ?? "?", isErr, s.GetProperty("duration").GetDouble() / 1000.0,
                    s.S("spanID") ?? "", parent, isErr ? (Tag("error.message") ?? Tag("exception.type") ?? (status >= 500 ? $"http {status}" : "error")) : null));
            }
        }
        return TraceFormat.Render(spans, TraceFormat.ErrorsOnly(input));
    }
}

/// <summary>Grafana Tempo (also what receives OTLP): TraceQL search, then fetch up to 5 traces. The model never sends TraceQL.</summary>
public sealed class TempoTracesTool(HttpBackend http, TimeWindow? window, string? defaultService = null) : ITool
{
    private const int MaxTraces = 5;
    public string Name => "get_traces";
    public string Description => TraceFormat.Desc;
    public JsonNode InputSchema => TraceFormat.Schema_();
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var svc = QuerySafe.Ident(input.S("service") ?? defaultService, "service");
        var w = TimeWindow.Resolve(input, window);
        var errorsOnly = TraceFormat.ErrorsOnly(input);
        var q = $"{{ resource.service.name = \"{QuerySafe.Quoted(svc)}\"{(errorsOnly ? " && status = error" : "")} }}";
        using var search = await http.GetJsonAsync("api/search",
        [
            ("q", q), ("start", w.From.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            ("end", w.To.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)), ("limit", "20"),
        ], ct);
        var ids = search.RootElement.TryGetProperty("traces", out var tr)
            ? tr.EnumerateArray().Select(t => t.S("traceID")).Where(i => i is not null && i.All(Uri.IsHexDigit)).Take(MaxTraces).ToList() : [];
        var spans = new List<SpanRec>();
        foreach (var id in ids)
        {
            using var doc = await http.GetJsonAsync($"api/traces/{id}", null, ct);
            var batches = doc.RootElement.TryGetProperty("batches", out var b) ? b
                : doc.RootElement.TryGetProperty("resourceSpans", out var rs) ? rs : default;
            if (batches.ValueKind != JsonValueKind.Array) continue;
            foreach (var batch in batches.EnumerateArray())
            {
                var service = batch.TryGetProperty("resource", out var res) && res.TryGetProperty("attributes", out var attrs)
                    ? attrs.EnumerateArray().FirstOrDefault(a => a.S("key") == "service.name").GetStringValue() ?? "?" : "?";
                var scopes = batch.TryGetProperty("scopeSpans", out var ss) ? ss : batch.TryGetProperty("instrumentationLibrarySpans", out var il) ? il : default;
                if (scopes.ValueKind != JsonValueKind.Array) continue;
                foreach (var scope in scopes.EnumerateArray())
                    foreach (var s in scope.GetProperty("spans").EnumerateArray())
                    {
                        var start = double.Parse(s.S("startTimeUnixNano") ?? "0", CultureInfo.InvariantCulture);
                        var end = double.Parse(s.S("endTimeUnixNano") ?? "0", CultureInfo.InvariantCulture);
                        var code = s.TryGetProperty("status", out var st) && st.TryGetProperty("code", out var c)
                            ? (c.ValueKind == JsonValueKind.Number ? c.GetInt32() : c.GetString() == "STATUS_CODE_ERROR" ? 2 : 0) : 0;
                        var parent = s.S("parentSpanId");
                        spans.Add(new SpanRec(service, s.S("name") ?? "?", code == 2, (end - start) / 1_000_000.0, s.S("spanId") ?? "",
                            string.IsNullOrEmpty(parent) ? null : parent, code == 2 ? (st.S("message") ?? "error") : null));
                    }
            }
        }
        return TraceFormat.Render(spans, errorsOnly);
    }
}

internal static class OtlpJson
{
    /// <summary>Value of an OTLP attribute: {"key":..,"value":{"stringValue":..}}.</summary>
    public static string? GetStringValue(this JsonElement attr) =>
        attr.ValueKind == JsonValueKind.Object && attr.TryGetProperty("value", out var v) ? v.S("stringValue") : null;
}

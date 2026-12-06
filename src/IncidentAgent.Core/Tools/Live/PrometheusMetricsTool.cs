using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IncidentAgent.Tools.Live;

/// <summary>
/// Prometheus query_range. The model picks a metric NAME from a configured allowlist; the PromQL behind it is operator-written,
/// with $service substituted from a validated identifier. The model never sends PromQL.
/// </summary>
public sealed class PrometheusMetricsTool(HttpBackend http, IReadOnlyDictionary<string, string> queries, TimeWindow? window, string? defaultService = null) : ITool
{
    public string Name => "query_metrics";
    public string Description => "Summarise a metric time series (min/max/avg/last plus anomaly window). Omit `metric` to list available metrics. Window defaults to the alert start +/- 30 minutes.";
    public JsonNode InputSchema => Schema.Obj(new()
    {
        ["metric"] = Schema.Str("metric name"), ["service"] = Schema.Str("service name (defaults to the alerting service)"),
        ["from"] = Schema.Str("ISO-8601 start"), ["to"] = Schema.Str("ISO-8601 end (max 6h range)"),
    });

    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var name = input.S("metric");
        if (name is null) return "Available metrics: " + string.Join(", ", queries.Keys);
        if (!queries.TryGetValue(name, out var template))
            return $"Unknown metric '{name}'. Available: " + string.Join(", ", queries.Keys);
        var svc = QuerySafe.Ident(input.S("service") ?? defaultService, "service");
        var promql = template.Replace("$service", QuerySafe.Quoted(svc));
        var w = TimeWindow.Resolve(input, window);
        var step = Math.Max(15, (int)((w.To - w.From).TotalSeconds / 120));
        using var doc = await http.GetJsonAsync("api/v1/query_range",
        [
            ("query", promql), ("start", w.From.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            ("end", w.To.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)), ("step", step + "s"),
        ], ct);
        var result = doc.RootElement.GetProperty("data").GetProperty("result");
        if (result.GetArrayLength() == 0) return $"{name}: no series returned for service '{svc}' in the window.";
        var pts = result[0].GetProperty("values").EnumerateArray()
            .Select(v => (Ts: DateTimeOffset.FromUnixTimeSeconds((long)v[0].GetDouble()).ToString("yyyy-MM-ddTHH:mm:ssZ"),
                          V: double.Parse(v[1].GetString()!, CultureInfo.InvariantCulture)))
            .Where(p => double.IsFinite(p.V)).ToList();
        var extra = result.GetArrayLength() > 1 ? $"\n(note: {result.GetArrayLength()} series matched; summarising the first)" : "";
        return MetricSummary.Summarise(name, pts) + extra;
    }
}

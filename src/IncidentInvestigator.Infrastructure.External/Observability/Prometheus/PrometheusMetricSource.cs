using IncidentInvestigator.Domain.Messages;
using System.Globalization;
using System.Text.Json;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Extensions.Options;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.Observability.Prometheus;

public sealed class PrometheusMetricSource(HttpClient http, IOptions<PrometheusOptions> options) : IMetricSource
{
    private readonly PrometheusOptions _o = options.Value;

    public async Task<MetricSeries?> QueryAsync(MetricQuery q, CancellationToken ct)
    {
        var service = Safe.Identifier(q.Service);
        var ns = Safe.Identifier(_o.Namespace, "namespace");
        if (!_o.Queries.TryGetValue(q.Kind.ToString(), out var template)) return null;
        var promql = template.Replace("{service}", service).Replace("{namespace}", ns);

        var points = await RangeAsync(promql, q.From, q.To, ct);
        if (points.Count == 0) return null;

        double? baseline = null;
        var shift = TimeSpan.FromHours(_o.BaselineOffsetHours);
        try
        {
            var past = await RangeAsync(promql, q.From - shift, q.To - shift, ct);
            if (past.Count > 0) baseline = past.Average(p => p.Value);
        }
        catch (Exception ex) when (ex is TransientToolException or InvalidOperationException) { /* baseline is best-effort */ }

        var unit = q.Kind switch
        {
            MetricKind.ErrorRate or MetricKind.Cpu or MetricKind.Availability => "%",
            MetricKind.RequestRate => "req/s", MetricKind.Memory => "MiB", _ => "ms"
        };
        return new MetricSeries(q.Kind, unit, points, baseline);
    }

    private async Task<List<MetricPoint>> RangeAsync(string promql, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var url = $"{_o.BaseUrl.TrimEnd('/')}/api/v1/query_range?query={Uri.EscapeDataString(promql)}" +
                  $"&start={from.ToUnixTimeSeconds()}&end={to.ToUnixTimeSeconds()}&step={Math.Max(15, _o.StepSeconds)}";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(_o.BearerToken)) req.Headers.Authorization = new("Bearer", _o.BearerToken);
        using var doc = await Http.SendJsonAsync(http, req, "Prometheus", ct);
        var list = new List<MetricPoint>();
        if (doc.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("result", out var results) && results.GetArrayLength() > 0
            && results[0].TryGetProperty("values", out var values))
            foreach (var v in values.EnumerateArray())
                if (double.TryParse(v[1].GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d))
                    list.Add(new MetricPoint(DateTimeOffset.FromUnixTimeSeconds((long)v[0].GetDouble()), d));
        return list;
    }
}

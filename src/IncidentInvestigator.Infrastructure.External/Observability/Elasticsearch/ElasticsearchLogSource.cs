using IncidentInvestigator.Domain.Messages;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Extensions.Options;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.Observability.Elasticsearch;

/// <summary>Read-only log search. Queries are built from a fixed template; user values only ever appear as JSON string values.</summary>
public sealed class ElasticsearchLogSource(HttpClient http, IOptions<ElasticsearchOptions> options) : ILogSource
{
    private readonly ElasticsearchOptions _o = options.Value;

    public async Task<IReadOnlyList<LogRecord>> SearchAsync(LogQuery q, CancellationToken ct)
    {
        Safe.Identifier(q.Service);
        var filters = new JsonArray
        {
            new JsonObject { ["range"] = new JsonObject { [_o.TimestampField] = new JsonObject { ["gte"] = q.From.UtcDateTime.ToString("O"), ["lte"] = q.To.UtcDateTime.ToString("O") } } },
            new JsonObject { ["match_phrase"] = new JsonObject { [_o.ServiceField] = q.Service } }
        };
        if (!string.IsNullOrWhiteSpace(q.Level)) filters.Add(new JsonObject { ["match"] = new JsonObject { [_o.LevelField] = q.Level } });
        if (!string.IsNullOrWhiteSpace(q.CorrelationId)) filters.Add(new JsonObject { ["match_phrase"] = new JsonObject { [_o.CorrelationField] = q.CorrelationId } });
        if (!string.IsNullOrWhiteSpace(q.Text)) filters.Add(new JsonObject { ["match_phrase"] = new JsonObject { [_o.MessageField] = q.Text } });
        if (q.ExceptionsOnly) filters.Add(new JsonObject { ["exists"] = new JsonObject { ["field"] = _o.ExceptionField } });

        var body = new JsonObject
        {
            ["size"] = Math.Clamp(q.Limit + 1, 1, 500),
            ["sort"] = new JsonArray(new JsonObject { [_o.TimestampField] = "asc" }),
            ["query"] = new JsonObject { ["bool"] = new JsonObject { ["filter"] = filters } },
            ["_source"] = new JsonArray(_o.TimestampField, _o.ServiceField, _o.LevelField, _o.MessageField, _o.CorrelationField, _o.ExceptionField)
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(_o.BaseUrl.TrimEnd('/') + "/"), $"{Uri.EscapeDataString(_o.IndexPattern).Replace("%2A", "*")}/_search"))
        { Content = JsonContent.Create(body) };
        if (!string.IsNullOrEmpty(_o.ApiKey)) req.Headers.Authorization = new("ApiKey", _o.ApiKey);
        using var doc = await Http.SendJsonAsync(http, req, "Elasticsearch", ct);

        var list = new List<LogRecord>();
        if (doc.RootElement.TryGetProperty("hits", out var hits) && hits.TryGetProperty("hits", out var arr))
            foreach (var hit in arr.EnumerateArray())
            {
                if (!hit.TryGetProperty("_source", out var src)) continue;
                if (!DateTimeOffset.TryParse(Http.Str(src, _o.TimestampField), out var at)) continue;
                list.Add(new LogRecord(at.ToUniversalTime(), Http.Str(src, _o.ServiceField) ?? q.Service, Http.Str(src, _o.LevelField) ?? "info",
                    Http.Str(src, _o.MessageField) ?? "", Http.Str(src, _o.CorrelationField), Http.Str(src, _o.ExceptionField)));
            }
        return list;
    }
}

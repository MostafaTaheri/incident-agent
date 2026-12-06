using System.Text.Json.Nodes;
using System.Text.Json;

namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class ElasticsearchOptions
{
    public const string Section = "Elasticsearch";
    public string BaseUrl { get; set; } = "http://localhost:9200";
    public string IndexPattern { get; set; } = "logs-*";
    /// <summary>Read-only API key; supply via environment variable, never commit.</summary>
    public string? ApiKey { get; set; }
    public string TimestampField { get; set; } = "@timestamp";
    public string ServiceField { get; set; } = "service.name";
    public string LevelField { get; set; } = "log.level";
    public string MessageField { get; set; } = "message";
    public string CorrelationField { get; set; } = "trace.id";
    public string ExceptionField { get; set; } = "error.stack_trace";
}

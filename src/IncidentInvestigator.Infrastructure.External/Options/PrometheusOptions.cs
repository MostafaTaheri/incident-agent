using System.Globalization;
using System.Text.Json;

namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class PrometheusOptions
{
    public const string Section = "Prometheus";
    public string BaseUrl { get; set; } = "http://localhost:9090";
    public string? BearerToken { get; set; }
    public string Namespace { get; set; } = "default";
    public int StepSeconds { get; set; } = 60;
    /// <summary>Hours of history to compare against: the same window shifted back by this many hours is the baseline.</summary>
    public int BaselineOffsetHours { get; set; } = 24;
    /// <summary>PromQL templates; only {service} and {namespace} are substituted, both validated identifiers.</summary>
    public Dictionary<string, string> Queries { get; set; } = new()
    {
        ["ErrorRate"] = "100 * sum(rate(http_server_requests_total{service=\"{service}\",status=~\"5..\"}[2m])) / sum(rate(http_server_requests_total{service=\"{service}\"}[2m]))",
        ["RequestRate"] = "sum(rate(http_server_requests_total{service=\"{service}\"}[2m]))",
        ["LatencyP50"] = "1000 * histogram_quantile(0.50, sum by (le) (rate(http_server_request_duration_seconds_bucket{service=\"{service}\"}[5m])))",
        ["LatencyP95"] = "1000 * histogram_quantile(0.95, sum by (le) (rate(http_server_request_duration_seconds_bucket{service=\"{service}\"}[5m])))",
        ["LatencyP99"] = "1000 * histogram_quantile(0.99, sum by (le) (rate(http_server_request_duration_seconds_bucket{service=\"{service}\"}[5m])))",
        ["Cpu"] = "100 * sum(rate(container_cpu_usage_seconds_total{namespace=\"{namespace}\",pod=~\"{service}-.*\",container!=\"\"}[5m])) / sum(kube_pod_container_resource_limits{namespace=\"{namespace}\",pod=~\"{service}-.*\",resource=\"cpu\"})",
        ["Memory"] = "sum(container_memory_working_set_bytes{namespace=\"{namespace}\",pod=~\"{service}-.*\",container!=\"\"}) / 1048576",
        ["Availability"] = "100 * avg(up{job=\"{service}\"})"
    };
}

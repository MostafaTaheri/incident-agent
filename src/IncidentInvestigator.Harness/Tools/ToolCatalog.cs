using IncidentInvestigator.Domain.Evidence.Enums;
using Microsoft.Extensions.DependencyInjection;
using IncidentInvestigator.Domain.Messages;
using System.Globalization;
using System.Text.RegularExpressions;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain.Evidence;

namespace IncidentInvestigator.Harness.Tools;

/// <summary>Labels recorded as evidence <c>Source</c>; independent sources corroborate each other in confidence scoring.</summary>
public sealed record ToolSourceLabels(
    string Logs = "Elasticsearch", string Metrics = "Prometheus", string Deployments = "Deployments", string Health = "ServiceHealth",
    string Exceptions = "Sentry", string Kubernetes = "Kubernetes", string Database = "SqlServer", string Redis = "Redis",
    string Queue = "RabbitMQ", string Dependencies = "ServiceCatalog")
{
    public static ToolSourceLabels Simulated { get; } = new("Logs(sim)", "Metrics(sim)", "Deployments(sim)", "Health(sim)", "Exceptions(sim)",
        "Kubernetes(sim)", "Database(sim)", "Redis(sim)", "Queue(sim)", "ServiceCatalog(sim)");
}

public sealed record ToolCatalogSources(
    ILogSource Logs, IMetricSource Metrics, IDeploymentSource Deployments, IHealthSource Health,
    IExceptionSource Exceptions, IInfrastructureSource Infrastructure, ToolSourceLabels Labels);

/// <summary>Builds every read-only investigation tool on top of the pluggable data sources.</summary>
public static class ToolCatalog
{
    public static IReadOnlyList<IInvestigationTool> Create(ToolCatalogSources s)
    {
        var t = new List<IInvestigationTool>();
        var L = s.Labels;

        // ---- Health / deployments ---------------------------------------------------------------
        t.Add(Tool("GetServiceHealth", "Current health status of a service.", EvidenceType.Metric, L.Health, [P.Service()], async (c, a, ct) =>
        {
            var h = await s.Health.GetAsync(a.GetString("service")!, ct);
            return h is null ? ToolOutput.Empty("No health information is available for this service.")
                : One($"Service health: {h.Status}{(h.Detail is null ? "" : $" — {h.Detail}")}", h.At, c, a, "GetServiceHealth", h.Service);
        }));

        t.Add(Tool("GetRecentDeployments", "Deployments of the service within the time window.", EvidenceType.Deployment, L.Deployments, [P.Service(), P.From(), P.To()], async (c, a, ct) =>
        {
            var (from, to) = Window(c, a);
            var list = await s.Deployments.ListAsync(a.GetString("service")!, from, to, ct);
            if (list.Count == 0) return ToolOutput.Empty("No deployments occurred in the window.");
            return new ToolOutput(list.Select(d => Obs($"Deployment of {d.Service}: {(d.PreviousVersion is null ? "" : d.PreviousVersion + " → ")}{d.Version}"
                + (d.Change is null ? "" : $"; change: {d.Change}") + (d.DeployedBy is null ? "" : $"; by {d.DeployedBy}"), d.At, c, a, "GetRecentDeployments", d.Service)).ToList());
        }));

        // ---- Logs --------------------------------------------------------------------------------
        t.Add(Tool("SearchLogs", "Search service logs in a time window.", EvidenceType.Log, L.Logs,
            [P.Service(), P.From(), P.To(),
             new("query", ToolParameterType.String, "Text to match in log messages.", FreeText: true),
             new("level", ToolParameterType.String, "Log level.", AllowedValues: ["debug", "info", "warn", "warning", "error", "fatal"]), P.Limit()],
            (c, a, ct) => LogTool(s, c, a, "SearchLogs", exceptionsOnly: false, ct)));
        t.Add(Tool("GetExceptionLogs", "Log records that carry an exception or stack trace.", EvidenceType.Exception, L.Logs, [P.Service(), P.From(), P.To(), P.Limit()],
            (c, a, ct) => LogTool(s, c, a, "GetExceptionLogs", exceptionsOnly: true, ct)));
        t.Add(Tool("GetLogsByCorrelationId", "All log records sharing a correlation or trace id.", EvidenceType.Log, L.Logs,
            [P.Service(), new("correlation_id", ToolParameterType.String, "Correlation or trace id.", Required: true), P.From(), P.To(), P.Limit()],
            (c, a, ct) => LogTool(s, c, a, "GetLogsByCorrelationId", exceptionsOnly: false, ct)));
        t.Add(Tool("GetTopErrorMessages", "Most frequent error messages in the window (grouped).", EvidenceType.Log, L.Logs, [P.Service(), P.From(), P.To(), P.Limit("Maximum groups.")], async (c, a, ct) =>
        {
            var (from, to) = Window(c, a);
            var logs = await s.Logs.SearchAsync(new LogQuery(a.GetString("service")!, from, to, null, "error", null, false, c.Policy.MaxLogRecords * 5), ct);
            if (logs.Count == 0) return ToolOutput.Empty("No error logs in the window.");
            var groups = logs.GroupBy(l => Normalize(l.Message)).OrderByDescending(g => g.Count()).Take(Math.Min(a.GetInt("limit") ?? 5, 10)).ToList();
            return new ToolOutput(groups.Select(g => Obs($"{g.Count()}× error: {g.First().Message} (first {g.Min(x => x.At):HH:mm:ss}Z, last {g.Max(x => x.At):HH:mm:ss}Z)",
                g.Min(x => x.At), c, a, "GetTopErrorMessages", g.First().Service)).ToList());
        }));

        // ---- Metrics -----------------------------------------------------------------------------
        t.Add(MetricTool("GetErrorRate", "Error rate (percentage of failed requests) with baseline comparison.", MetricKind.ErrorRate, "error rate", s, L.Metrics));
        t.Add(MetricTool("GetRequestRate", "Request throughput with baseline comparison.", MetricKind.RequestRate, "request rate", s, L.Metrics));
        t.Add(MetricTool("GetCpuUsage", "CPU utilisation with baseline comparison.", MetricKind.Cpu, "CPU usage", s, L.Metrics));
        t.Add(MetricTool("GetMemoryUsage", "Memory usage with baseline comparison.", MetricKind.Memory, "memory usage", s, L.Metrics));
        t.Add(MetricTool("GetServiceAvailability", "Service availability (percent) with baseline comparison.", MetricKind.Availability, "availability", s, L.Metrics));
        t.Add(Tool("GetLatencyMetrics", "Request latency percentiles (p50/p95/p99) with baseline comparison.", EvidenceType.Metric, L.Metrics,
            [P.Service(), P.From(), P.To(), new("percentile", ToolParameterType.String, "Percentile to query (default p95).", AllowedValues: ["p50", "p95", "p99"])],
            (c, a, ct) => MetricCore(s, c, a, "GetLatencyMetrics", (a.GetString("percentile") ?? "p95").ToLowerInvariant() switch
            { "p50" => MetricKind.LatencyP50, "p99" => MetricKind.LatencyP99, _ => MetricKind.LatencyP95 }, $"latency {(a.GetString("percentile") ?? "p95")}", ct)));

        // ---- Error tracker (Sentry) -----------------------------------------------------------------
        t.Add(Tool("GetRecentExceptions", "Most recent exception events for the service.", EvidenceType.Exception, L.Exceptions, [P.Service(), P.From(), P.To(), P.Limit()], async (c, a, ct) =>
        {
            var (from, to) = Window(c, a);
            var list = await s.Exceptions.RecentAsync(a.GetString("service")!, from, to, Math.Min(a.GetInt("limit") ?? 10, 25), ct);
            return list.Count == 0 ? ToolOutput.Empty("No exceptions recorded in the window.")
                : new ToolOutput(list.Select(e => ExObs(e, c, a, "GetRecentExceptions")).ToList());
        }));
        t.Add(Tool("GetTopIssues", "Most frequent error-tracker issues for the service.", EvidenceType.Exception, L.Exceptions, [P.Service(), P.From(), P.To(), P.Limit()], async (c, a, ct) =>
        {
            var (from, to) = Window(c, a);
            var list = await s.Exceptions.TopIssuesAsync(a.GetString("service")!, from, to, Math.Min(a.GetInt("limit") ?? 5, 10), ct);
            return list.Count == 0 ? ToolOutput.Empty("No issues recorded in the window.")
                : new ToolOutput(list.Select(e => ExObs(e, c, a, "GetTopIssues")).ToList());
        }));
        t.Add(Tool("GetIssueDetails", "Details of one error-tracker issue.", EvidenceType.Exception, L.Exceptions,
            [P.Service(), new("issue_id", ToolParameterType.String, "Issue id.", Required: true)], async (c, a, ct) =>
        {
            var e = await s.Exceptions.GetIssueAsync(a.GetString("service")!, a.GetString("issue_id")!, ct);
            return e is null ? ToolOutput.Empty("Issue not found.") : new ToolOutput([ExObs(e, c, a, "GetIssueDetails")]);
        }));
        t.Add(Tool("GetAffectedTransactions", "Transactions/endpoints affected by an issue.", EvidenceType.Exception, L.Exceptions,
            [P.Service(), new("issue_id", ToolParameterType.String, "Issue id.", Required: true)], async (c, a, ct) =>
        {
            var tx = await s.Exceptions.AffectedTransactionsAsync(a.GetString("service")!, a.GetString("issue_id")!, ct);
            return tx.Count == 0 ? ToolOutput.Empty("No transaction data for this issue.")
                : One($"Issue {a.GetString("issue_id")} affects: {string.Join(", ", tx.Take(10).Select(x => $"{x.Transaction} ({x.Count})"))}", c.Scope.To, c, a, "GetAffectedTransactions", a.GetString("service")!);
        }));

        // ---- Infrastructure -----------------------------------------------------------------------------
        void Infra(string name, string desc, string kind, EvidenceType type, string source) =>
            t.Add(Tool(name, desc, type, source, [P.Service(), P.From(), P.To()], async (c, a, ct) =>
            {
                if (!s.Infrastructure.Supports(kind)) return ToolOutput.Empty($"This deployment has no data source for {kind}.");
                var (from, to) = Window(c, a);
                var list = await s.Infrastructure.QueryAsync(new InfraQuery(kind, a.GetString("service")!, from, to), ct);
                return list.Count == 0 ? ToolOutput.Empty("No data was returned.")
                    : new ToolOutput(list.Take(25).Select(o => Obs(o.Summary, o.At, c, a, name, o.Service, o.CorrelationId)).ToList(), Truncated: list.Count > 25);
            }));
        Infra("GetPodStatus", "Kubernetes pod phase, readiness and last termination state.", "k8s.pods", EvidenceType.InfrastructureEvent, L.Kubernetes);
        Infra("GetPodRestartCount", "Container restart counts and reasons.", "k8s.restarts", EvidenceType.InfrastructureEvent, L.Kubernetes);
        Infra("GetDeploymentStatus", "Kubernetes deployment replica status and rollout state.", "k8s.deployment", EvidenceType.InfrastructureEvent, L.Kubernetes);
        Infra("GetKubernetesEvents", "Kubernetes events (OOMKilled, BackOff, Evicted, ...).", "k8s.events", EvidenceType.InfrastructureEvent, L.Kubernetes);
        Infra("GetContainerResourceUsage", "Container CPU/memory usage versus requests and limits.", "k8s.resources", EvidenceType.InfrastructureEvent, L.Kubernetes);
        Infra("GetDatabaseWaitStats", "Top database wait types (predefined diagnostic query).", "db.waits", EvidenceType.DatabaseObservation, L.Database);
        Infra("GetBlockingSessions", "Blocking chains and deadlocks (predefined diagnostic query).", "db.blocking", EvidenceType.DatabaseObservation, L.Database);
        Infra("GetDatabaseConnectionMetrics", "Connection pool and session counts.", "db.connections", EvidenceType.DatabaseObservation, L.Database);
        Infra("GetRedisHealth", "Redis server health, memory, connected clients, evictions.", "redis.health", EvidenceType.DependencyObservation, L.Redis);
        Infra("GetRedisLatency", "Redis latency and slow-command statistics.", "redis.latency", EvidenceType.DependencyObservation, L.Redis);
        Infra("GetQueueBacklog", "Message queue depth and age.", "queue.backlog", EvidenceType.DependencyObservation, L.Queue);
        Infra("GetQueueConsumerStatus", "Queue consumer counts and utilisation.", "queue.consumers", EvidenceType.DependencyObservation, L.Queue);
        Infra("GetServiceDependencies", "Downstream and upstream dependencies of the service and their status.", "dependencies", EvidenceType.DependencyObservation, L.Dependencies);
        return t;
    }

    // ---- helpers -------------------------------------------------------------------------------------

    private static IInvestigationTool Tool(string name, string desc, EvidenceType type, string source, IReadOnlyList<ToolParameter> ps,
        Func<ToolExecutionContext, ToolArguments, CancellationToken, Task<ToolOutput>> run) =>
        new DelegateTool(new ToolDefinition(name, desc, ps, type, source), run);

    private static (DateTimeOffset From, DateTimeOffset To) Window(ToolExecutionContext c, ToolArguments a) =>
        (a.GetDateTime("from") ?? c.Scope.From, a.GetDateTime("to") ?? c.Scope.To);

    private static string Ref(string source, string tool, ToolArguments a) => $"{source}:{tool}?{a.Canonical()}";

    private static ToolObservation Obs(string text, DateTimeOffset at, ToolExecutionContext c, ToolArguments a, string tool, string service, string? corr = null, EvidenceType? type = null) =>
        new(text, at, Ref("tool", tool, a), service, corr, type);

    private static ToolOutput One(string text, DateTimeOffset at, ToolExecutionContext c, ToolArguments a, string tool, string service) =>
        new([Obs(text, at, c, a, tool, service)]);

    private static ToolObservation ExObs(ExceptionRecord e, ToolExecutionContext c, ToolArguments a, string tool) =>
        Obs($"Issue {e.IssueId}: {e.Type}: {e.Message} ({e.Count} events){(e.Culprit is null ? "" : $" in {e.Culprit}")}{(e.Transaction is null ? "" : $" during {e.Transaction}")}",
            e.At, c, a, tool, e.Service, e.CorrelationId);

    private static async Task<ToolOutput> LogTool(ToolCatalogSources s, ToolExecutionContext c, ToolArguments a, string tool, bool exceptionsOnly, CancellationToken ct)
    {
        var (from, to) = Window(c, a);
        var limit = Math.Clamp(a.GetInt("limit") ?? c.Policy.MaxLogRecords, 1, c.Policy.MaxLogRecords);
        var logs = await s.Logs.SearchAsync(new LogQuery(a.GetString("service")!, from, to, a.GetString("query"), a.GetString("level"),
            a.GetString("correlation_id"), exceptionsOnly, limit), ct);
        if (logs.Count == 0) return ToolOutput.Empty("No matching log records.");
        var obs = logs.Take(limit).Select(l => Obs($"[{l.Level.ToUpperInvariant()}] {l.Message}{(l.Exception is null ? "" : " | " + l.Exception)}",
            l.At, c, a, tool, l.Service, l.CorrelationId, l.Exception is not null ? EvidenceType.Exception : null)).ToList();
        return new ToolOutput(obs, Truncated: logs.Count > limit);
    }

    private static IInvestigationTool MetricTool(string name, string desc, MetricKind kind, string label, ToolCatalogSources s, string source) =>
        Tool(name, desc, EvidenceType.Metric, source, [P.Service(), P.From(), P.To()], (c, a, ct) => MetricCore(s, c, a, name, kind, label, ct));

    private static async Task<ToolOutput> MetricCore(ToolCatalogSources s, ToolExecutionContext c, ToolArguments a, string tool, MetricKind kind, string label, CancellationToken ct)
    {
        var (from, to) = Window(c, a);
        var service = a.GetString("service")!;
        var series = await s.Metrics.QueryAsync(new MetricQuery(service, kind, from, to), ct);
        if (series is null || series.Points.Count == 0) return ToolOutput.Empty($"No {label} data is available for {service} in the window.");

        var pts = series.Points;
        var max = pts.MaxBy(p => p.Value)!;
        var min = pts.MinBy(p => p.Value)!;
        var avg = pts.Average(p => p.Value);
        var last = pts[^1];
        var u = series.Unit;
        string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture) + u;
        var higherIsWorse = kind is not (MetricKind.Availability or MetricKind.RequestRate);
        var worst = higherIsWorse ? max : min;
        var text = $"{Cap(label)} for {service}: avg {F(avg)}, {(higherIsWorse ? "peak" : "lowest")} {F(worst.Value)} at {worst.At:HH:mm}Z, latest {F(last.Value)}";
        var anomalous = false;
        ToolObservation? onset = null;
        if (series.Baseline is { } b)
        {
            text += $"; historical baseline {F(b)}";
            if (b > 0) text += $" (worst point is {worst.Value / b:0.#}× baseline)";
            var factor = kind is MetricKind.Cpu or MetricKind.Memory ? 1.5 : 3;
            bool Off(double v) => kind switch
            {
                MetricKind.Availability => v < b - 1,
                MetricKind.RequestRate => v < b * 0.5 || v > b * 2,
                _ => v > Math.Max(b * factor, b + (kind == MetricKind.ErrorRate ? 1 : 0))
            };
            anomalous = Off(worst.Value);
            var first = pts.FirstOrDefault(p => Off(p.Value));
            if (first is not null)
                onset = Obs($"Elevated/abnormal {label} began around {first.At:HH:mm}Z for {service}: {F(first.Value)} versus baseline {F(b)}.", first.At, c, a, tool, service);
        }
        if (anomalous) text += ". Elevated compared with baseline";
        var list = new List<ToolObservation> { Obs(text + ".", worst.At, c, a, tool, service) };
        if (onset is not null) list.Add(onset);
        return new ToolOutput(list);
    }

    private static string Cap(string s) => char.ToUpperInvariant(s[0]) + s[1..];
    private static string Normalize(string m) => Regex.Replace(Regex.Replace(m, @"[0-9a-fA-F]{8}-[0-9a-fA-F-]{27}", "<id>"), @"\d+", "N");
}

public static class ToolCatalogServiceCollectionExtensions
{
    /// <summary>Builds the investigation tools from the registered data sources (labels differ for simulated vs real sources).</summary>
    public static IServiceCollection AddInvestigationTools(this IServiceCollection services, bool simulated)
    {
        services.AddSingleton(sp => new ToolCatalogSources(
            sp.GetRequiredService<ILogSource>(), sp.GetRequiredService<IMetricSource>(), sp.GetRequiredService<IDeploymentSource>(),
            sp.GetRequiredService<IHealthSource>(), sp.GetRequiredService<IExceptionSource>(), sp.GetRequiredService<IInfrastructureSource>(),
            simulated ? ToolSourceLabels.Simulated : new ToolSourceLabels()));
        services.AddSingleton<IEnumerable<IInvestigationTool>>(sp => ToolCatalog.Create(sp.GetRequiredService<ToolCatalogSources>()));
        return services;
    }
}

using IncidentInvestigator.Domain.Messages;
using System.Reflection;
using IncidentInvestigator.Infrastructure.External.Sources;

namespace IncidentInvestigator.Infrastructure.External.Simulation;

/// <summary>Provides the dataset the simulated sources read from.</summary>
public interface ISimulationDataProvider
{
    SimulationDataset Current { get; }
}

public sealed class StaticSimulationDataProvider(SimulationDataset dataset) : ISimulationDataProvider
{
    public SimulationDataset Current { get; } = dataset;

    public static StaticSimulationDataProvider FromEmbedded(string name = "default")
    {
        var asm = typeof(StaticSimulationDataProvider).Assembly;
        var res = asm.GetManifestResourceNames().First(n => n.EndsWith($".{name}.json", StringComparison.OrdinalIgnoreCase));
        using var s = asm.GetManifestResourceStream(res)!;
        using var r = new StreamReader(s);
        return new StaticSimulationDataProvider(SimulationDataset.Parse(r.ReadToEnd()));
    }
}

public sealed class SimulatedSources(ISimulationDataProvider data) :
    ILogSource, IMetricSource, IDeploymentSource, IHealthSource, IExceptionSource, IInfrastructureSource
{
    private SimulationDataset D => data.Current;
    private DateTimeOffset At(double t) => D.Anchor.AddMinutes(t);
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    public Task<IReadOnlyList<LogRecord>> SearchAsync(LogQuery q, CancellationToken ct)
    {
        IEnumerable<LogRecord> logs = D.Logs.Where(l => Same(l.Service ?? q.Service, q.Service))
            .Select(l => new LogRecord(At(l.T), l.Service ?? q.Service, l.Level, l.Message, l.CorrelationId, l.Exception))
            .Where(l => l.At >= q.From && l.At <= q.To);
        if (!string.IsNullOrWhiteSpace(q.Level)) logs = logs.Where(l => Same(l.Level, q.Level));
        if (!string.IsNullOrWhiteSpace(q.CorrelationId)) logs = logs.Where(l => Same(l.CorrelationId, q.CorrelationId));
        if (q.ExceptionsOnly) logs = logs.Where(l => l.Exception is not null);
        if (!string.IsNullOrWhiteSpace(q.Text))
            logs = logs.Where(l => l.Message.Contains(q.Text, StringComparison.OrdinalIgnoreCase) || (l.Exception?.Contains(q.Text, StringComparison.OrdinalIgnoreCase) ?? false));
        return Task.FromResult<IReadOnlyList<LogRecord>>(logs.OrderBy(l => l.At).Take(q.Limit + 1).ToList());
    }

    public Task<MetricSeries?> QueryAsync(MetricQuery q, CancellationToken ct)
    {
        var name = q.Kind switch
        {
            MetricKind.ErrorRate => "error_rate", MetricKind.RequestRate => "request_rate", MetricKind.LatencyP50 => "latency_p50",
            MetricKind.LatencyP95 => "latency_p95", MetricKind.LatencyP99 => "latency_p99", MetricKind.Cpu => "cpu",
            MetricKind.Memory => "memory", _ => "availability"
        };
        var m = D.Metrics.FirstOrDefault(x => Same(x.Service, q.Service) && Same(x.Metric, name));
        if (m is null) return Task.FromResult<MetricSeries?>(null);
        var pts = m.Points.Select(p => new MetricPoint(At(p.T), p.V)).Where(p => p.At >= q.From && p.At <= q.To).ToList();
        var unit = q.Kind switch
        {
            MetricKind.ErrorRate or MetricKind.Cpu or MetricKind.Availability => "%",
            MetricKind.RequestRate => "req/s", MetricKind.Memory => "MiB", _ => "ms"
        };
        return Task.FromResult<MetricSeries?>(new MetricSeries(q.Kind, unit, pts, m.Baseline));
    }

    public Task<IReadOnlyList<DeploymentRecord>> ListAsync(string service, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DeploymentRecord>>(D.Deployments.Where(d => Same(d.Service, service))
            .Select(d => new DeploymentRecord(At(d.T), d.Service, d.Version, d.PreviousVersion, d.Change, d.DeployedBy))
            .Where(d => d.At >= from && d.At <= to).OrderBy(d => d.At).ToList());

    public Task<HealthRecord?> GetAsync(string service, CancellationToken ct)
    {
        var h = D.Health.FirstOrDefault(x => Same(x.Service, service));
        return Task.FromResult(h is null ? null : new HealthRecord(At(h.T), h.Service, h.Status, h.Detail));
    }

    private IEnumerable<ExceptionRecord> Ex(string service, DateTimeOffset from, DateTimeOffset to) =>
        D.Exceptions.Where(e => Same(e.Service, service))
            .Select(e => new ExceptionRecord(At(e.T), e.Service, e.IssueId, e.Type, e.Message, e.Count, e.Culprit, e.Transaction, e.CorrelationId))
            .Where(e => e.At >= from && e.At <= to);

    public Task<IReadOnlyList<ExceptionRecord>> RecentAsync(string service, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ExceptionRecord>>(Ex(service, from, to).OrderByDescending(e => e.At).Take(limit).ToList());

    public Task<IReadOnlyList<ExceptionRecord>> TopIssuesAsync(string service, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ExceptionRecord>>(Ex(service, from, to).OrderByDescending(e => e.Count).Take(limit).ToList());

    public Task<ExceptionRecord?> GetIssueAsync(string service, string issueId, CancellationToken ct) =>
        Task.FromResult(Ex(service, DateTimeOffset.MinValue, DateTimeOffset.MaxValue).FirstOrDefault(e => Same(e.IssueId, issueId)));

    public Task<IReadOnlyList<(string Transaction, int Count)>> AffectedTransactionsAsync(string service, string issueId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<(string, int)>>(Ex(service, DateTimeOffset.MinValue, DateTimeOffset.MaxValue)
            .Where(e => Same(e.IssueId, issueId) && e.Transaction is not null).GroupBy(e => e.Transaction!)
            .Select(g => (g.Key, g.Sum(e => e.Count))).OrderByDescending(x => x.Item2).ToList());

    public bool Supports(string kind) => true;

    public Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery q, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InfraObservation>>(D.Observations
            .Where(o => string.Equals(o.Kind, q.Kind, StringComparison.OrdinalIgnoreCase) && (q.Kind == "dependencies" || Same(o.Service, q.Service) || Same(o.Service, "*")))
            .Select(o => new InfraObservation(At(o.T), o.Service == "*" ? q.Service : o.Service, o.Summary, o.CorrelationId))
            .Where(o => q.Kind is "dependencies" or "k8s.pods" or "k8s.deployment" or "redis.health" or "queue.consumers" || (o.At >= q.From && o.At <= q.To))
            .OrderBy(o => o.At).ToList());
}

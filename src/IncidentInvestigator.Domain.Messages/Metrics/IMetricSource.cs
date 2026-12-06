namespace IncidentInvestigator.Domain.Messages;

public enum MetricKind { ErrorRate, RequestRate, LatencyP50, LatencyP95, LatencyP99, Cpu, Memory, Availability }
public sealed record MetricQuery(string Service, MetricKind Kind, DateTimeOffset From, DateTimeOffset To);
public sealed record MetricPoint(DateTimeOffset At, double Value);
public sealed record MetricSeries(MetricKind Kind, string Unit, IReadOnlyList<MetricPoint> Points, double? Baseline);

public interface IMetricSource
{
    Task<MetricSeries?> QueryAsync(MetricQuery query, CancellationToken ct);
}

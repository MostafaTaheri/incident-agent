using System.Text.Json;
using System.Text.Json.Serialization;

namespace IncidentInvestigator.Infrastructure.External.Simulation;

// All times are minutes ("T") relative to the dataset's Anchor timestamp.
public sealed record SimLog(double T, string Level, string Message, string? Service = null, string? CorrelationId = null, string? Exception = null);
public sealed record SimMetric(string Service, string Metric, double? Baseline, List<SimPoint> Points);
public sealed record SimPoint(double T, double V);
public sealed record SimDeployment(double T, string Service, string Version, string? PreviousVersion = null, string? Change = null, string? DeployedBy = null);
public sealed record SimHealth(string Service, string Status, string? Detail = null, double T = 0);
public sealed record SimException(double T, string Service, string IssueId, string Type, string Message, int Count, string? Culprit = null, string? Transaction = null, string? CorrelationId = null);
public sealed record SimObservation(double T, string Service, string Kind, string Summary, string? CorrelationId = null);

public sealed class SimulationDataset
{
    public string Name { get; set; } = "empty";
    public DateTimeOffset Anchor { get; set; } = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    public List<SimLog> Logs { get; set; } = [];
    public List<SimMetric> Metrics { get; set; } = [];
    public List<SimDeployment> Deployments { get; set; } = [];
    public List<SimHealth> Health { get; set; } = [];
    public List<SimException> Exceptions { get; set; } = [];
    public List<SimObservation> Observations { get; set; } = [];

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static SimulationDataset Parse(string json) =>
        JsonSerializer.Deserialize<SimulationDataset>(json, Json) ?? new SimulationDataset();
}

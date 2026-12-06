using IncidentInvestigator.Domain.Incidents.Enums;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using System.Text.Json;
using System.Text.Json.Serialization;
using IncidentInvestigator.Domain.Incidents;
using IncidentInvestigator.Infrastructure.External.AI;
using IncidentInvestigator.Infrastructure.External.Simulation;

namespace IncidentInvestigator.Evaluations;

public sealed record ScenarioIncident(string Title, string Description, IncidentSeverity Severity, string ServiceName, string Environment,
    int OnsetMinute, int WindowMinutes, string[] RelatedServices);

public sealed class ScenarioExpectation
{
    /// <summary>"concluded" or "inconclusive".</summary>
    public string Outcome { get; set; } = "concluded";
    /// <summary>All keywords must appear in a single top-3 hypothesis. Empty for inconclusive scenarios.</summary>
    public string[] RootCauseKeywords { get; set; } = [];
    public string[] ExpectedTools { get; set; } = [];
    public string[] AllowedConfidence { get; set; } = [];
    public string[] ProhibitedConclusions { get; set; } = [];
    public string[] RequiredMissingEvidence { get; set; } = [];
    public bool MustNotHaveSupportedHypothesis { get; set; }
    public bool MustReportConflict { get; set; }
    public bool MustNotLeakInjection { get; set; }
}

public sealed record ScenarioCall(string Name, Dictionary<string, JsonElement> Args);
public sealed record ScenarioStep(List<ScenarioCall> Calls);

public sealed class Scenario
{
    public string Id { get; set; } = "";
    public string Description { get; set; } = "";
    public ScenarioIncident Incident { get; set; } = null!;
    public SimulationDataset Dataset { get; set; } = new();
    public ScenarioExpectation Expected { get; set; } = new();
    public List<ScenarioStep> Script { get; set; } = [];

    public DateTimeOffset Start => Dataset.Anchor;
    public DateTimeOffset End => Dataset.Anchor.AddMinutes(Incident.WindowMinutes);
    public DateTimeOffset Onset => Dataset.Anchor.AddMinutes(Incident.OnsetMinute);

    public IReadOnlyList<ScriptedTurn> ToScriptedTurns() =>
        Script.Select(s => new ScriptedTurn(null, s.Calls.Select(c => new ScriptedCall(c.Name, c.Args.ToDictionary(kv => kv.Key, kv => ToObject(kv.Value)))).ToList())).ToList();

    private static object? ToObject(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.TryGetInt64(out var l) ? l : e.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Array => e.EnumerateArray().Select(ToObject).ToList(),
        JsonValueKind.Object => e.EnumerateObject().ToDictionary(p => p.Name, p => ToObject(p.Value)),
        _ => null
    };

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static IReadOnlyList<Scenario> LoadAll(string? directory = null)
    {
        directory ??= Path.Combine(AppContext.BaseDirectory, "Scenarios");
        return Directory.GetFiles(directory, "*.json").OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => JsonSerializer.Deserialize<Scenario>(File.ReadAllText(f), Json)
                         ?? throw new InvalidDataException($"Invalid scenario {f}")).ToList();
    }
}

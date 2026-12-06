using IncidentInvestigator.Domain.Evidence.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Domain.ToolAudits.Enums;
using System.Text.Json;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Investigations;

namespace IncidentInvestigator.Application.Abstractions;

public enum ToolParameterType { String, Integer, Number, Boolean, DateTime }

public sealed record ToolParameter(
    string Name, ToolParameterType Type, string Description, bool Required = false,
    IReadOnlyList<string>? AllowedValues = null, bool FreeText = false);

public sealed record ToolDefinition(
    string Name,
    string Description,
    IReadOnlyList<ToolParameter> Parameters,
    EvidenceType EvidenceType,
    string Source,
    bool ReadOnly = true,
    /// <summary>Whether the tool takes `service` / `from` / `to` arguments that are validated against scope.</summary>
    bool ScopedToService = true);

/// <summary>Validated tool arguments with typed accessors.</summary>
public sealed class ToolArguments
{
    private readonly IReadOnlyDictionary<string, JsonElement> _values;
    public ToolArguments(IReadOnlyDictionary<string, JsonElement>? values = null) => _values = values ?? new Dictionary<string, JsonElement>();

    public static ToolArguments From(IEnumerable<KeyValuePair<string, object?>>? raw)
    {
        var d = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        if (raw is not null)
            foreach (var (k, v) in raw)
                d[k] = v switch
                {
                    null => JsonSerializer.SerializeToElement<object?>(null),
                    JsonElement je => je,
                    _ => JsonSerializer.SerializeToElement(v)
                };
        return new ToolArguments(d);
    }

    public IEnumerable<string> Names => _values.Keys;
    public bool Has(string name) => _values.TryGetValue(name, out var v) && v.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);
    public JsonElement? Raw(string name) => Has(name) ? _values[name] : null;

    public string? GetString(string name) => Has(name) ? (_values[name].ValueKind == JsonValueKind.String ? _values[name].GetString() : _values[name].ToString()) : null;
    public int? GetInt(string name) => Has(name) && int.TryParse(_values[name].ToString(), out var i) ? i : null;
    public double? GetDouble(string name) => Has(name) && double.TryParse(_values[name].ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
    public bool? GetBool(string name) => Has(name) && bool.TryParse(_values[name].ToString(), out var b) ? b : null;
    public DateTimeOffset? GetDateTime(string name) =>
        Has(name) && DateTimeOffset.TryParse(_values[name].ToString(), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var d) ? d.ToUniversalTime() : null;

    /// <summary>Canonical text used for duplicate-call detection and auditing.</summary>
    public string Canonical() => string.Join("&", _values.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)
        .Select(k => $"{k.Key.ToLowerInvariant()}={k.Value.ToString().Trim().ToLowerInvariant()}"));

    public IReadOnlyDictionary<string, string> ToDisplayDictionary() =>
        _values.ToDictionary(k => k.Key, k => k.Value.ToString(), StringComparer.OrdinalIgnoreCase);
}

public sealed record ToolExecutionContext(
    InvestigationId InvestigationId,
    InvestigationScope Scope,
    InvestigationExecutionPolicy Policy,
    IExecutionBudget Budget,
    string CallId);

/// <summary>One normalized observation a tool returns; the executor turns it into an <see cref="Evidence"/> record.</summary>
public sealed record ToolObservation(
    string Description,
    DateTimeOffset ObservedAt,
    string SourceReference,
    string ServiceName,
    string? CorrelationId = null,
    EvidenceType? TypeOverride = null);

public sealed record ToolOutput(IReadOnlyList<ToolObservation> Observations, string? Note = null, bool Truncated = false)
{
    public static ToolOutput Empty(string note) => new([], note);
}

public interface IInvestigationTool
{
    ToolDefinition Definition { get; }
    Task<ToolOutput> ExecuteAsync(ToolExecutionContext context, ToolArguments arguments, CancellationToken cancellationToken);
}

public sealed record ToolExecutionResult(
    string CallId,
    string ToolName,
    ToolExecutionStatus Status,
    IReadOnlyList<Evidence> Evidence,
    string? Note,
    string? Error,
    TimeSpan Duration,
    bool Truncated = false)
{
    public bool Succeeded => Status == ToolExecutionStatus.Succeeded;
}

public interface IToolRegistry
{
    IReadOnlyCollection<IInvestigationTool> All { get; }
    bool TryGet(string name, out IInvestigationTool tool);
}

public interface IToolExecutor
{
    Task<ToolExecutionResult> ExecuteAsync(ToolExecutionContext context, string toolName, ToolArguments arguments, CancellationToken cancellationToken);
}

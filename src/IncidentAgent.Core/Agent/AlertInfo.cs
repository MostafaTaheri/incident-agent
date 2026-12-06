using System.Text.Json;
using IncidentAgent.Tools;

namespace IncidentAgent.Agent;

/// <summary>The triggering alert for a live run (comes from the webhook payload instead of fixtures/alert.json).</summary>
public sealed record AlertInfo(string Id, string Service, string Symptom, DateTimeOffset StartedAt, string? Severity = null)
{
    public TimeWindow Window => TimeWindow.Around(StartedAt);

    public string ToJson() => JsonSerializer.Serialize(new Dictionary<string, string?>
    {
        ["id"] = Id, ["service"] = Service, ["symptom"] = Symptom, ["started_at"] = StartedAt.ToString("o"), ["severity"] = Severity,
    });

    /// <summary>Validates a webhook payload. IDs and service names become query parameters, so only a safe charset is accepted.</summary>
    public static bool TryParse(JsonElement e, out AlertInfo? alert, out string error)
    {
        alert = null; error = "";
        var id = e.S("id"); var svc = e.S("service"); var sym = e.S("symptom") ?? "";
        if (string.IsNullOrEmpty(id) || !id.All(c => char.IsLetterOrDigit(c) || c is '-' or '_')) { error = "missing or invalid id"; return false; }
        if (string.IsNullOrEmpty(svc) || svc.Length > 100 || !svc.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.')) { error = "missing or invalid service"; return false; }
        if (!DateTimeOffset.TryParse(e.S("started_at"), out var start)) { error = "missing or invalid started_at"; return false; }
        if (sym.Length > 500) sym = sym[..500];
        alert = new AlertInfo(id, svc, sym, start, e.S("severity") is { Length: <= 20 } sev ? sev : null);
        return true;
    }
}

/// <summary>Returns the live alert payload (output is wrapped as untrusted data by the registry like any tool result).</summary>
public sealed class PayloadAlertTool(AlertInfo alert) : ITool
{
    public string Name => "get_alert";
    public string Description => "Fetch the triggering alert/incident record (service, symptom, start time).";
    public System.Text.Json.Nodes.JsonNode InputSchema => Schema.Obj([]);
    public Task<string> ExecuteAsync(JsonElement input, CancellationToken ct) => Task.FromResult(alert.ToJson());
}

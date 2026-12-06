using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using IncidentAgent.Agent;

namespace IncidentAgent.Integration;

/// <summary>Posts text to a Slack incoming webhook.</summary>
public sealed class SlackNotifier(string webhookUrl, HttpClient? http = null)
{
    private readonly HttpClient _http = http ?? new HttpClient();
    public async Task PostAsync(string text, CancellationToken ct)
    {
        using var resp = await _http.PostAsJsonAsync(webhookUrl, new { text }, ct);
        resp.EnsureSuccessStatusCode();
    }
}

/// <summary>Receives alert webhooks, investigates, and notifies. Localhost only.
/// Body is {"incident_id":"..."} (fixtures) or, when live backends are enabled, {"id","service","symptom","started_at"}.</summary>
public sealed class AlertServer(Func<string, CancellationToken, Task<Report>> investigate,
    Func<string, CancellationToken, Task> notify, string? sharedSecret = null,
    Func<AlertInfo, CancellationToken, Task<Report>>? investigateLive = null)
{
    public async Task<(int Status, string Body)> HandleAsync(string method, string path, string? secretHeader, string body, CancellationToken ct)
    {
        if (method != "POST" || path != "/alert") return (404, "{\"error\":\"not found\"}");
        if (sharedSecret is not null && secretHeader != sharedSecret) return (401, "{\"error\":\"unauthorized\"}");
        JsonElement root;
        try { using var d = JsonDocument.Parse(body); root = d.RootElement.Clone(); }
        catch (JsonException) { return (400, "{\"error\":\"invalid json\"}"); }
        if (root.ValueKind != JsonValueKind.Object) return (400, "{\"error\":\"invalid json\"}");
        var id = root.TryGetProperty("incident_id", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        AlertInfo? alert = null;
        if (id is null && investigateLive is not null)
        {
            if (!AlertInfo.TryParse(root, out alert, out var err)) return (400, JsonSerializer.Serialize(new { error = err }));
            id = alert!.Id;
        }
        // Incident IDs become folder names: allow only a safe charset.
        if (string.IsNullOrEmpty(id) || !id.All(c => char.IsLetterOrDigit(c) || c is '-' or '_'))
            return (400, "{\"error\":\"missing or invalid incident_id\"}");
        try
        {
            var report = alert is not null ? await investigateLive!(alert, ct) : await investigate(id, ct);
            await notify(ReportRenderer.Slack(report), ct);
            return (200, JsonSerializer.Serialize(new { outcome = report.Outcome, root_cause = report.RootCause }));
        }
        catch (DirectoryNotFoundException) { return (404, "{\"error\":\"unknown incident\"}"); }
        catch (Exception e) { return (500, JsonSerializer.Serialize(new { error = e.Message })); }
    }

    public async Task RunAsync(int port, CancellationToken ct)
    {
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        using var _ = ct.Register(listener.Stop);
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); } catch (Exception) when (ct.IsCancellationRequested) { break; }
            using var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            var body = await reader.ReadToEndAsync(ct);
            var (status, resp) = await HandleAsync(ctx.Request.HttpMethod, ctx.Request.Url!.AbsolutePath,
                ctx.Request.Headers["X-Agent-Secret"], body, ct);
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(resp), ct);
            ctx.Response.Close();
        }
    }
}

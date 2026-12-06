using IncidentInvestigator.Domain.Messages;
using System.Text.Json;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Extensions.Options;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.Observability.Sentry;

/// <summary>Reads issues from Sentry. Each service maps to the Sentry project with the same slug.</summary>
public sealed class SentryExceptionSource(HttpClient http, IOptions<SentryOptions> options) : IExceptionSource
{
    private readonly SentryOptions _o = options.Value;

    public Task<IReadOnlyList<ExceptionRecord>> RecentAsync(string service, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        IssuesAsync(service, from, to, "date", limit, ct);

    public Task<IReadOnlyList<ExceptionRecord>> TopIssuesAsync(string service, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct) =>
        IssuesAsync(service, from, to, "freq", limit, ct);

    private async Task<IReadOnlyList<ExceptionRecord>> IssuesAsync(string service, DateTimeOffset from, DateTimeOffset to, string sort, int limit, CancellationToken ct)
    {
        Safe.Identifier(service);
        var url = $"{_o.BaseUrl.TrimEnd('/')}/api/0/projects/{Uri.EscapeDataString(_o.Organization)}/{Uri.EscapeDataString(service)}/issues/" +
                  $"?start={Uri.EscapeDataString(from.UtcDateTime.ToString("s"))}&end={Uri.EscapeDataString(to.UtcDateTime.ToString("s"))}&sort={sort}&limit={Math.Clamp(limit, 1, 25)}";
        using var doc = await Send(url, ct);
        return doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().Select(i => Map(i, service)).ToList() : [];
    }

    public async Task<ExceptionRecord?> GetIssueAsync(string service, string issueId, CancellationToken ct)
    {
        Safe.Identifier(issueId, "issue id");
        using var doc = await Send($"{_o.BaseUrl.TrimEnd('/')}/api/0/organizations/{Uri.EscapeDataString(_o.Organization)}/issues/{Uri.EscapeDataString(issueId)}/", ct);
        return doc.RootElement.ValueKind == JsonValueKind.Object ? Map(doc.RootElement, service) : null;
    }

    public async Task<IReadOnlyList<(string Transaction, int Count)>> AffectedTransactionsAsync(string service, string issueId, CancellationToken ct)
    {
        Safe.Identifier(issueId, "issue id");
        using var doc = await Send($"{_o.BaseUrl.TrimEnd('/')}/api/0/organizations/{Uri.EscapeDataString(_o.Organization)}/issues/{Uri.EscapeDataString(issueId)}/tags/transaction/", ct);
        if (!doc.RootElement.TryGetProperty("topValues", out var top)) return [];
        return top.EnumerateArray().Select(v => (v.GetProperty("value").GetString() ?? "unknown", v.TryGetProperty("count", out var c) ? c.GetInt32() : 0)).ToList();
    }

    private async Task<JsonDocument> Send(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrEmpty(_o.Token)) req.Headers.Authorization = new("Bearer", _o.Token);
        return await Http.SendJsonAsync(http, req, "Sentry", ct);
    }

    private static ExceptionRecord Map(JsonElement i, string service)
    {
        var type = Http.Str(i, "metadata.type") ?? Http.Str(i, "title") ?? "Error";
        var message = Http.Str(i, "metadata.value") ?? Http.Str(i, "title") ?? "";
        _ = int.TryParse(Http.Str(i, "count"), out var count);
        _ = DateTimeOffset.TryParse(Http.Str(i, "lastSeen"), out var seen);
        return new ExceptionRecord(seen.ToUniversalTime(), service, Http.Str(i, "shortId") ?? Http.Str(i, "id") ?? "?", type, message, count, Http.Str(i, "culprit"));
    }
}

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace IncidentAgent.Tools.Live;

public static class GitHubRepos
{
    public static string Resolve(IReadOnlyDictionary<string, string> repos, string? service)
    {
        if (service is null) throw new ArgumentException("service is required");
        if (!repos.TryGetValue(service, out var repo))
            throw new ArgumentException($"No repository mapped for service '{service}'. Mapped: {string.Join(", ", repos.Keys)}");
        // Config-supplied, but validate anyway: owner/name only.
        var parts = repo.Split('/');
        if (parts.Length != 2 || !repo.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '/'))
            throw new ArgumentException("Invalid repository mapping.");
        return repo;
    }
    public static HttpBackend Configure(HttpBackend h) => h.WithHeader("Accept", "application/vnd.github+json").WithHeader("X-GitHub-Api-Version", "2022-11-28");
}

/// <summary>GitHub Deployments API as list_changes (deploys up to the end of the window; newest first).</summary>
public sealed class GitHubChangesTool(HttpBackend http, IReadOnlyDictionary<string, string> repos, TimeWindow? window, string? defaultService = null) : ITool
{
    public string Name => "list_changes";
    public string Description => "List recent deploys with timestamps and authors (GitHub Deployments). Optional service filter; defaults to the alerting service.";
    public JsonNode InputSchema => Schema.Obj(new() { ["service"] = Schema.Str("service name") });
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var svc = input.S("service") ?? defaultService;
        var repo = GitHubRepos.Resolve(repos, svc);
        using var doc = await http.GetJsonAsync($"repos/{repo}/deployments", [("per_page", "30")], ct);
        var to = window?.To ?? DateTimeOffset.MaxValue;
        var rows = doc.RootElement.EnumerateArray()
            .Where(d => DateTimeOffset.TryParse(d.S("created_at"), out var t) && t <= to)
            .Take(15)
            .Select(d => JsonSerializer.Serialize(new
            {
                ts = d.S("created_at"), service = svc, type = "deploy", version = d.S("ref"), sha = d.S("sha") is { Length: >= 7 } s ? s[..7] : d.S("sha"),
                environment = d.S("environment"), author = d.TryGetProperty("creator", out var c) ? c.S("login") : null, note = d.S("description"),
            }));
        var text = string.Join("\n", rows);
        return text.Length == 0 ? "No deployments found." : text;
    }
}

/// <summary>GitHub commits API as get_commits (the 24h before the end of the window). File lists need one call per commit and are omitted.</summary>
public sealed class GitHubCommitsTool(HttpBackend http, IReadOnlyDictionary<string, string> repos, TimeWindow? window, string? defaultService = null) : ITool
{
    public string Name => "get_commits";
    public string Description => "Read-only: recent commits for a service (sha, author, date, message). Optional filter: service; defaults to the alerting service.";
    public JsonNode InputSchema => Schema.Obj(new() { ["service"] = Schema.Str("service name") });
    public async Task<string> ExecuteAsync(JsonElement input, CancellationToken ct)
    {
        var svc = input.S("service") ?? defaultService;
        var repo = GitHubRepos.Resolve(repos, svc);
        var until = window?.To ?? DateTimeOffset.UtcNow;
        using var doc = await http.GetJsonAsync($"repos/{repo}/commits",
            [("since", until.AddHours(-24).ToString("o", CultureInfo.InvariantCulture)), ("until", until.ToString("o", CultureInfo.InvariantCulture)), ("per_page", "20")], ct);
        var rows = doc.RootElement.EnumerateArray().Select(c =>
        {
            var commit = c.GetProperty("commit");
            var msg = commit.S("message") ?? "";
            return JsonSerializer.Serialize(new
            {
                service = svc, sha = c.S("sha") is { Length: >= 7 } s ? s[..7] : c.S("sha"),
                author = c.TryGetProperty("author", out var a) && a.ValueKind == JsonValueKind.Object ? a.S("login") : commit.GetProperty("author").S("name"),
                date = commit.GetProperty("author").S("date"), message = msg.Split('\n')[0],
            });
        });
        var text = string.Join("\n", rows);
        return text.Length == 0 ? "No commits in the window." : text;
    }
}

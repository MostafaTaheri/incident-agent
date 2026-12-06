using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace IncidentAgent.Tools.Live;

/// <summary>Read-only HTTP access to one backend: fixed base URL, optional bearer token, short timeout, capped response size.</summary>
public sealed class HttpBackend
{
    public const int MaxResponseBytes = 1_000_000;
    private readonly HttpClient _http;

    public HttpBackend(string baseUrl, string? token = null, HttpMessageHandler? handler = null, string authScheme = "Bearer")
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            throw new ArgumentException($"Invalid backend url '{baseUrl}'.");
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.BaseAddress = new Uri(uri.ToString().TrimEnd('/') + "/");
        _http.Timeout = TimeSpan.FromSeconds(10);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("incident-agent/1.0");
        if (!string.IsNullOrEmpty(token)) _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(authScheme, token);
    }

    public HttpBackend WithHeader(string name, string value) { _http.DefaultRequestHeaders.TryAddWithoutValidation(name, value); return this; }

    /// <summary>GET relative path + query. Errors report the status code only (bodies may echo secrets).</summary>
    public async Task<JsonDocument> GetJsonAsync(string relative, IEnumerable<(string K, string V)>? query, CancellationToken ct)
    {
        var url = relative.TrimStart('/');
        if (query is not null) url += "?" + string.Join("&", query.Select(q => $"{Uri.EscapeDataString(q.K)}={Uri.EscapeDataString(q.V)}"));
        return await SendAsync(new HttpRequestMessage(HttpMethod.Get, url), ct);
    }

    /// <summary>POST a JSON body (used for query APIs such as Elasticsearch _search; still read-only).</summary>
    public async Task<JsonDocument> PostJsonAsync(string relative, string json, CancellationToken ct) =>
        await SendAsync(new HttpRequestMessage(HttpMethod.Post, relative.TrimStart('/'))
        { Content = new StringContent(json, Encoding.UTF8, "application/json") }, ct);

    private async Task<JsonDocument> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"backend returned HTTP {(int)resp.StatusCode}");
        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buf = new byte[16 * 1024];
        int n;
        while ((n = await stream.ReadAsync(buf, ct)) > 0)
        {
            ms.Write(buf, 0, n);
            if (ms.Length > MaxResponseBytes) throw new InvalidOperationException("backend response too large; narrow the query");
        }
        ms.Position = 0;
        return await JsonDocument.ParseAsync(ms, cancellationToken: ct);
    }
}

/// <summary>Validation and escaping for values that end up inside backend query languages.</summary>
public static class QuerySafe
{
    /// <summary>Service names, levels etc. Anything outside this charset is rejected rather than escaped.</summary>
    public static string Ident(string? value, string what)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 100 || !value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.'))
            throw new ArgumentException($"Invalid {what}: use letters, digits, '-', '_' or '.'.");
        return value;
    }
    /// <summary>Elasticsearch index pattern: letters, digits, - _ . and the * , wildcards.</summary>
    public static string Index(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 200 || !value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '*' or ','))
            throw new ArgumentException("Invalid index pattern.");
        return value;
    }
    /// <summary>Escape for a double-quoted literal in LogQL / PromQL.</summary>
    public static string Quoted(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ");
}

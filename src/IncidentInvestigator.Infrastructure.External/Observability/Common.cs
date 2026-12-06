using IncidentInvestigator.Domain.Messages;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace IncidentInvestigator.Infrastructure.External.Observability;

internal static partial class Safe
{
    /// <summary>Service names are interpolated into queries; only plain identifiers are allowed.</summary>
    public static string Identifier(string value, string what = "service")
    {
        if (!Ident().IsMatch(value)) throw new ArgumentException($"Invalid {what} name.");
        return value;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")] private static partial Regex Ident();
}

internal static class Http
{
    /// <summary>Sends a request; HTTP 5xx / network errors become transient (bounded retry), 4xx become permanent failures. Bodies are never echoed (they may contain secrets).</summary>
    public static async Task<JsonDocument> SendJsonAsync(HttpClient client, HttpRequestMessage request, string system, CancellationToken ct)
    {
        HttpResponseMessage response;
        try { response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct); }
        catch (HttpRequestException ex) { throw new TransientToolException($"{system} is unreachable.", ex); }
        using (response)
        {
            if ((int)response.StatusCode >= 500) throw new TransientToolException($"{system} returned HTTP {(int)response.StatusCode}.");
            if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"{system} returned HTTP {(int)response.StatusCode}.");
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new MemoryStream();
            var limit = 4 * 1024 * 1024; // response size cap
            var chunk = new byte[16 * 1024]; int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > limit) throw new InvalidOperationException($"{system} response exceeded the size limit.");
                buffer.Write(chunk, 0, read);
            }
            buffer.Position = 0;
            return await JsonDocument.ParseAsync(buffer, cancellationToken: ct);
        }
    }

    public static JsonElement? Path(JsonElement el, string path)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(path, out var direct)) return direct; // flattened key
        var cur = el;
        foreach (var part in path.Split('.'))
        {
            if (cur.ValueKind != JsonValueKind.Object || !cur.TryGetProperty(part, out cur)) return null;
        }
        return cur;
    }

    public static string? Str(JsonElement el, string path) => Path(el, path) is { } v && v.ValueKind != JsonValueKind.Null ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString()) : null;
}

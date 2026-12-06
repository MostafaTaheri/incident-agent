using System.Text.Json;

namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class SentryOptions
{
    public const string Section = "Sentry";
    public string BaseUrl { get; set; } = "https://sentry.io";
    public string Organization { get; set; } = "";
    /// <summary>Read-only auth token (project:read, event:read); supply via environment variable.</summary>
    public string? Token { get; set; }
}

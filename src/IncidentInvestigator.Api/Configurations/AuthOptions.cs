namespace IncidentInvestigator.Api.Configurations;

public sealed class ApiKeyEntry
{
    public string Name { get; set; } = "";
    /// <summary>Supply through user-secrets or environment variables (Auth__Keys__0__Key); never commit real keys.</summary>
    public string Key { get; set; } = "";
    /// <summary>"Investigator" (create/read/cancel) and/or "Reader" (read-only).</summary>
    public string[] Roles { get; set; } = ["Reader"];
}

public sealed class AuthOptions
{
    public const string Section = "Auth";
    public List<ApiKeyEntry> Keys { get; set; } = [];
    /// <summary>Only honoured in Development: lets requests through as a local Investigator when no keys are configured.</summary>
    public bool AllowAnonymousInDevelopment { get; set; }
}

public static class Roles
{
    public const string Investigator = "Investigator";
    public const string Reader = "Reader";
}

public static class Policies
{
    public const string Read = "investigations:read";
    public const string Write = "investigations:write";
}

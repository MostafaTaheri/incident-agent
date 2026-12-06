namespace IncidentAgent.Config;

/// <summary>One data source (section Backends:&lt;Tool&gt;). Type "fixture" (default) reads fixtures/; anything else is a live adapter.</summary>
public sealed class BackendSpec
{
    public string Type { get; set; } = "fixture";
    public string? Url { get; set; }
    public string? Index { get; set; }
    /// <summary>Credential. Leave empty in checked-in files; supply it with an environment variable such as Backends__Logs__Token.</summary>
    public string? Token { get; set; }
    public Dictionary<string, string> Queries { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Repos { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Fields { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool IsLive => !string.Equals(Type, "fixture", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Section "Backends".</summary>
public sealed class BackendsConfig
{
    public const string SectionName = "Backends";
    public BackendSpec Logs { get; set; } = new();
    public BackendSpec Metrics { get; set; } = new();
    public BackendSpec Traces { get; set; } = new();
    public BackendSpec Changes { get; set; } = new();
    public BackendSpec Commits { get; set; } = new();
    /// <summary>Folder holding a "runbooks" subfolder, used for live runs (fixtures supply their own).</summary>
    public string RunbooksDir { get; set; } = ".";

    public bool AnyLive => new[] { Logs, Metrics, Traces, Changes, Commits }.Any(b => b.IsLive);

    /// <summary>Startup validation: returns one message per problem (empty when valid).</summary>
    public IEnumerable<string> Validate()
    {
        var known = new (string Name, BackendSpec Spec, string[] Types)[]
        {
            ("Logs", Logs, ["fixture", "loki", "elastic"]), ("Metrics", Metrics, ["fixture", "prometheus"]),
            ("Traces", Traces, ["fixture", "tempo", "jaeger"]), ("Changes", Changes, ["fixture", "github"]),
            ("Commits", Commits, ["fixture", "github"]),
        };
        foreach (var (name, s, types) in known)
        {
            if (!types.Contains(s.Type, StringComparer.OrdinalIgnoreCase))
                yield return $"Backends:{name}:Type '{s.Type}' is unknown ({string.Join("|", types)}).";
            else if (s.IsLive && !s.Type.Equals("github", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(s.Url))
                yield return $"Backends:{name}:Url is required for type '{s.Type}'.";
        }
        if (Logs.Type.Equals("elastic", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(Logs.Index))
            yield return "Backends:Logs:Index is required for elastic.";
        if (Metrics.Type.Equals("prometheus", StringComparison.OrdinalIgnoreCase) && Metrics.Queries.Count == 0)
            yield return "Backends:Metrics:Queries (name -> PromQL) is required for prometheus.";
    }
}

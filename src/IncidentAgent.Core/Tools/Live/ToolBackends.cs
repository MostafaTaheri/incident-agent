using IncidentAgent.Config;

namespace IncidentAgent.Tools.Live;

/// <summary>Chooses fixture or live ITool per data source from config. Unset means fixture, so offline eval and CI never touch the network.</summary>
public static class ToolBackends
{
    public static List<ITool> Build(BackendsConfig cfg, string? fixtureDir, TimeWindow? window, string? defaultService, HttpMessageHandler? handler = null)
    {
        string Fx() => fixtureDir is not null && Directory.Exists(fixtureDir) ? fixtureDir
            : throw new InvalidOperationException("A data source is set to 'fixture' but there is no fixture folder for this run. Configure a live backend for it.");
        string Need(BackendSpec s, string what) => !string.IsNullOrWhiteSpace(s.Url) ? s.Url! : throw new InvalidOperationException($"backends.{what}.url is required for type '{s.Type}'.");
        HttpBackend Http(BackendSpec s, string what, string scheme = "Bearer") => new(Need(s, what), s.Token, handler, scheme);

        var tools = new List<ITool>();
        var t = cfg.Logs.Type.ToLowerInvariant();
        tools.Add(t switch
        {
            "fixture" => new QueryLogsTool(Fx(), window),
            "loki" => new LokiLogsTool(Http(cfg.Logs, "logs"), window, defaultService, cfg.Logs.Fields.GetValueOrDefault("service", "service")),
            "elastic" => new ElasticLogsTool(Http(cfg.Logs, "logs", "ApiKey"), cfg.Logs.Index ?? throw new InvalidOperationException("backends.logs.index is required for elastic."), window, defaultService, cfg.Logs.Fields),
            _ => throw new InvalidOperationException($"Unknown logs backend '{cfg.Logs.Type}' (fixture|loki|elastic)."),
        });
        tools.Add(cfg.Metrics.Type.ToLowerInvariant() switch
        {
            "fixture" => new QueryMetricsTool(Fx()),
            "prometheus" => cfg.Metrics.Queries.Count > 0
                ? new PrometheusMetricsTool(Http(cfg.Metrics, "metrics"), cfg.Metrics.Queries, window, defaultService)
                : throw new InvalidOperationException("backends.metrics.queries (name -> PromQL) is required for prometheus."),
            _ => throw new InvalidOperationException($"Unknown metrics backend '{cfg.Metrics.Type}' (fixture|prometheus)."),
        });
        tools.Add(cfg.Traces.Type.ToLowerInvariant() switch
        {
            "fixture" => new GetTracesTool(Fx()),
            "tempo" => new TempoTracesTool(Http(cfg.Traces, "traces"), window, defaultService),
            "jaeger" => new JaegerTracesTool(Http(cfg.Traces, "traces"), window, defaultService),
            _ => throw new InvalidOperationException($"Unknown traces backend '{cfg.Traces.Type}' (fixture|tempo|jaeger)."),
        });
        tools.Add(cfg.Changes.Type.ToLowerInvariant() switch
        {
            "fixture" => new ListDeploysTool(Fx()),
            "github" => new GitHubChangesTool(GitHubRepos.Configure(new HttpBackend(cfg.Changes.Url ?? "https://api.github.com", cfg.Changes.Token, handler)), cfg.Changes.Repos, window, defaultService),
            _ => throw new InvalidOperationException($"Unknown changes backend '{cfg.Changes.Type}' (fixture|github)."),
        });
        tools.Add(cfg.Commits.Type.ToLowerInvariant() switch
        {
            "fixture" => new GetCommitsTool(Fx()),
            "github" => new GitHubCommitsTool(GitHubRepos.Configure(new HttpBackend(cfg.Commits.Url ?? "https://api.github.com", cfg.Commits.Token, handler)),
                cfg.Commits.Repos.Count > 0 ? cfg.Commits.Repos : cfg.Changes.Repos, window, defaultService),
            _ => throw new InvalidOperationException($"Unknown commits backend '{cfg.Commits.Type}' (fixture|github)."),
        });
        return tools;
    }
}

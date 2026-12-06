using IncidentAgent.Llm;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace IncidentAgent.Config;

/// <summary>Reads configuration the standard .NET way and registers the validated options and model clients.</summary>
public static class AgentHost
{
    /// <summary>
    /// Layers, lowest to highest: appsettings.json, appsettings.{Environment}.json, appsettings.local.json, environment variables
    /// (Section__Key). With no environment selected only the base file is read, so a run never picks up Production by default.
    /// <paramref name="env"/> replaces the process environment (for tests).
    /// </summary>
    public static IHost Build(string? basePath, string? environment, IReadOnlyDictionary<string, string?>? env, out string? resolvedEnvironment)
    {
        Func<string, string?> lookup = env is null ? System.Environment.GetEnvironmentVariable : k => env.GetValueOrDefault(k);
        var name = AgentConfig.ResolveEnvironment(environment, lookup);
        resolvedEnvironment = name;
        var root = Path.GetFullPath(basePath ?? Directory.GetCurrentDirectory());
        // The empty builder adds no files, logging or environment of its own, so nothing is read implicitly.
        var b = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { ContentRootPath = root, EnvironmentName = name ?? "Default" });
        b.Configuration.SetBasePath(root);
        b.Configuration.AddJsonFile("appsettings.json", optional: true);
        if (name is not null) b.Configuration.AddJsonFile($"appsettings.{name}.json", optional: true);
        b.Configuration.AddJsonFile("appsettings.local.json", optional: true);
        if (env is null) b.Configuration.AddEnvironmentVariables(); else b.Configuration.AddInMemoryCollection(env);
        b.Services.AddAgentServices(b.Configuration);
        return b.Build();
    }

    /// <summary>Starts the host, which runs ValidateOnStart. Failures become an InvalidOperationException naming the keys.</summary>
    public static void Start(IHost host)
    {
        try { host.Start(); }
        catch (OptionsValidationException e) { throw new InvalidOperationException("Invalid configuration: " + string.Join(" ", e.Failures), e); }
    }

    public static IServiceCollection AddAgentServices(this IServiceCollection services, IConfiguration config)
    {
        services.AddOptions<AgentSettings>().Bind(config.GetSection(AgentSettings.SectionName))
            .Validate(o => o.Port is > 0 and < 65536, "Agent:Port must be 1-65535.")
            .Validate(o => o.MaxSteps > 0 && o.MaxTokens > 0 && o.MaxToolCallsPerMinute > 0, "Agent:MaxSteps, MaxTokens and MaxToolCallsPerMinute must be positive.")
            .Validate(o => o.MaxCostUsd is null or > 0, "Agent:MaxCostUsd must be positive (or omitted).")
            .Validate(o => o.InputPricePerMTok >= 0 && o.OutputPricePerMTok >= 0, "Agent:InputPricePerMTok and OutputPricePerMTok must not be negative.")
            .ValidateOnStart();

        services.AddOptions<LlmOptions>().Bind(config.GetSection(LlmOptions.SectionName))
            .Validate(o => o.IsOllama || o.IsAnthropic, "Llm:Provider must be Ollama or Anthropic.")
            .ValidateOnStart();

        services.AddOptions<OllamaOptions>().Bind(config.GetSection(OllamaOptions.SectionName))
            .Validate(o => IsHttpUrl(o.BaseUrl), "Ollama:BaseUrl must be an absolute http or https URL.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Model), "Ollama:Model is required.")
            .Validate(o => o.TimeoutSeconds > 0, "Ollama:TimeoutSeconds must be positive.")
            .ValidateOnStart();

        services.AddOptions<AnthropicOptions>().Bind(config.GetSection(AnthropicOptions.SectionName))
            .Validate(o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback)),
                "Anthropic:BaseUrl must be an absolute https URL (http only for localhost).")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Model), "Anthropic:Model is required.")
            .Validate(o => !string.IsNullOrWhiteSpace(o.Version), "Anthropic:Version is required.")
            .ValidateOnStart();   // ApiKey is checked when a run needs it, so offline commands work without one.

        services.AddOptions<SlackOptions>().Bind(config.GetSection(SlackOptions.SectionName));

        services.AddOptions<BackendsConfig>().Bind(config.GetSection(BackendsConfig.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<BackendsConfig>, BackendsValidator>();

        // Typed clients: the base address and timeout come from the options, as in the AIPRACTICE project.
        services.AddHttpClient<OllamaLlmClient>((sp, c) =>
        {
            var o = sp.GetRequiredService<IOptions<OllamaOptions>>().Value;
            c.BaseAddress = new Uri(o.BaseUrl);
            c.Timeout = TimeSpan.FromSeconds(o.TimeoutSeconds);
        });
        services.AddHttpClient<AnthropicLlmClient>((sp, c) =>
        {
            c.BaseAddress = new Uri(sp.GetRequiredService<IOptions<AnthropicOptions>>().Value.BaseUrl);
            c.Timeout = TimeSpan.FromSeconds(120);
        });
        services.AddTransient<ILlmClient>(sp => sp.GetRequiredService<IOptions<LlmOptions>>().Value.IsAnthropic
            ? sp.GetRequiredService<AnthropicLlmClient>()
            : sp.GetRequiredService<OllamaLlmClient>());
        return services;
    }

    private static bool IsHttpUrl(string? s) =>
        Uri.TryCreate(s, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);
}

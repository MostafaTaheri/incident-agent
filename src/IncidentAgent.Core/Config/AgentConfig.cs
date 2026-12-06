using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace IncidentAgent.Config;

/// <summary>Section "Agent": run budgets and the webhook listener.</summary>
public sealed class AgentSettings
{
    public const string SectionName = "Agent";
    public int MaxSteps { get; set; } = 20;
    public int MaxTokens { get; set; } = 200_000;
    public double? MaxCostUsd { get; set; } = 1.0;
    public double InputPricePerMTok { get; set; } = 3;
    public double OutputPricePerMTok { get; set; } = 15;
    public int MaxToolCallsPerMinute { get; set; } = 60;
    public int Port { get; set; } = 8088;
    /// <summary>Require this value in the X-Agent-Secret header. Supply by environment variable (Agent__SharedSecret).</summary>
    public string? SharedSecret { get; set; }
}

/// <summary>Section "Llm": which model provider runs the investigation.</summary>
public sealed class LlmOptions
{
    public const string SectionName = "Llm";
    public const string Ollama = "Ollama";
    public const string Anthropic = "Anthropic";
    /// <summary>"Ollama" (local, no key) or "Anthropic".</summary>
    public string Provider { get; set; } = Ollama;
    public bool IsOllama => string.Equals(Provider, Ollama, StringComparison.OrdinalIgnoreCase);
    public bool IsAnthropic => string.Equals(Provider, Anthropic, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Section "Ollama": a local model server (no API key).</summary>
public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";
    public string BaseUrl { get; set; } = "http://localhost:11434/";
    public string Model { get; set; } = "qwen2.5:7b";
    public double Temperature { get; set; } = 0;
    public int TimeoutSeconds { get; set; } = 120;
}

/// <summary>Section "Anthropic". Leave ApiKey empty in checked-in files and supply it as Anthropic__ApiKey.</summary>
public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";
    public string? ApiKey { get; set; }
    public string BaseUrl { get; set; } = "https://api.anthropic.com/";
    public string Version { get; set; } = "2023-06-01";
    public string Model { get; set; } = "claude-sonnet-5-5";
}

/// <summary>Section "Slack". Supply WebhookUrl as Slack__WebhookUrl.</summary>
public sealed class SlackOptions
{
    public const string SectionName = "Slack";
    public string? WebhookUrl { get; set; }
}

sealed class BackendsValidator : IValidateOptions<BackendsConfig>
{
    public ValidateOptionsResult Validate(string? name, BackendsConfig o) =>
        o.Validate().ToList() is { Count: > 0 } errs ? ValidateOptionsResult.Fail(errs) : ValidateOptionsResult.Success;
}

/// <summary>The resolved settings of one run, read from the options (IOptions) the host validated.</summary>
public sealed class AgentConfig
{
    public string? Environment { get; private init; }
    public AgentSettings Agent { get; private init; } = new();
    public LlmOptions Llm { get; private init; } = new();
    public OllamaOptions Ollama { get; private init; } = new();
    public AnthropicOptions Anthropic { get; private init; } = new();
    public SlackOptions Slack { get; private init; } = new();
    public BackendsConfig Backends { get; private init; } = new();

    /// <summary>The model of the active provider.</summary>
    public string ActiveModel => Llm.IsAnthropic ? Anthropic.Model : Ollama.Model;

    public void SetActiveModel(string model) { if (Llm.IsAnthropic) Anthropic.Model = model; else Ollama.Model = model; }

    /// <summary>Environment names become file names, so only letters and digits are accepted.</summary>
    public static string? ResolveEnvironment(string? explicitName, Func<string, string?> env)
    {
        var name = explicitName ?? env("DOTNET_ENVIRONMENT");
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (name.Length > 30 || !name.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException($"Invalid environment name '{name}': use letters and digits only (for example Development, Staging, Production).");
        return name;
    }

    /// <summary>Reads every options object, which also validates it.</summary>
    public static AgentConfig From(IServiceProvider sp, string? environment) => new()
    {
        Environment = environment,
        Agent = sp.GetRequiredService<IOptions<AgentSettings>>().Value,
        Llm = sp.GetRequiredService<IOptions<LlmOptions>>().Value,
        Ollama = sp.GetRequiredService<IOptions<OllamaOptions>>().Value,
        Anthropic = sp.GetRequiredService<IOptions<AnthropicOptions>>().Value,
        Slack = sp.GetRequiredService<IOptions<SlackOptions>>().Value,
        Backends = sp.GetRequiredService<IOptions<BackendsConfig>>().Value,
    };

    /// <summary>Convenience for tests and tools: builds a host, validates it, and returns the settings.</summary>
    public static AgentConfig Load(string? basePath = null, string? environment = null, IReadOnlyDictionary<string, string?>? env = null)
    {
        using var host = AgentHost.Build(basePath, environment, env, out var name);
        AgentHost.Start(host);
        return From(host.Services, name);
    }
}

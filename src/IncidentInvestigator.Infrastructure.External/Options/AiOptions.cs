namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class AiOptions
{
    public const string Section = "Ai";
    /// <summary>Ollama (default, local) or OpenAI.</summary>
    public string Provider { get; set; } = "Ollama";
    public OllamaOptions Ollama { get; set; } = new();
    public OpenAiOptions OpenAI { get; set; } = new();
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(120);
    public decimal CostPer1KInputTokensUsd { get; set; }
    public decimal CostPer1KOutputTokensUsd { get; set; }
}

public sealed class OllamaOptions
{
    public string Endpoint { get; set; } = "http://localhost:11434";
    public string Model { get; set; } = "qwen2.5:7b";
}

public sealed class OpenAiOptions
{
    /// <summary>Supply via environment variable Ai__OpenAI__ApiKey or a secret store; never commit.</summary>
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "gpt-4o-mini";
    public string? Endpoint { get; set; }
}

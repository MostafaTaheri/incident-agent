using IncidentInvestigator.Infrastructure.External.Options;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace IncidentInvestigator.Infrastructure.External.AI;

public static class ChatClientFactory
{
    /// <summary>Creates the configured model client. Sensitive prompt content is never recorded in telemetry.</summary>
    public static IChatClient Create(AiOptions o, HttpClient? httpClient = null)
    {
        IChatClient inner = o.Provider.ToLowerInvariant() switch
        {
            "ollama" => new OllamaApiClient(httpClient ?? new HttpClient { BaseAddress = new Uri(o.Ollama.Endpoint), Timeout = o.RequestTimeout }, o.Ollama.Model),
            "openai" => CreateOpenAi(o.OpenAI),
            _ => throw new InvalidOperationException($"Unknown AI provider '{o.Provider}'. Use Ollama or OpenAI.")
        };
        return inner.AsBuilder().UseOpenTelemetry(sourceName: "IncidentInvestigator.Model", configure: c => c.EnableSensitiveData = false).Build();
    }

    private static IChatClient CreateOpenAi(OpenAiOptions o)
    {
        if (string.IsNullOrWhiteSpace(o.ApiKey)) throw new InvalidOperationException("Ai:OpenAI:ApiKey is required for the OpenAI provider.");
        var opts = new OpenAI.OpenAIClientOptions();
        if (!string.IsNullOrWhiteSpace(o.Endpoint)) opts.Endpoint = new Uri(o.Endpoint);
        return new OpenAI.Chat.ChatClient(o.Model, new System.ClientModel.ApiKeyCredential(o.ApiKey), opts).AsIChatClient();
    }
}

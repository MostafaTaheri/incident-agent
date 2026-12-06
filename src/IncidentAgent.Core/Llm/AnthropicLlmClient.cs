using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using IncidentAgent.Config;
using Microsoft.Extensions.Options;

namespace IncidentAgent.Llm;

/// <summary>Minimal Messages API client over a typed HttpClient (no SDK dependency). Settings come from the Anthropic options.</summary>
public sealed class AnthropicLlmClient(HttpClient http, IOptions<AnthropicOptions> options) : ILlmClient
{
    private const int MaxOutputTokens = 4096;
    private readonly HttpClient _http = http;
    private readonly AnthropicOptions _o = options.Value;

    public async Task<LlmResponse> CompleteAsync(string system, IReadOnlyList<Message> messages,
        IReadOnlyList<ToolDefinition> tools, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_o.ApiKey))
            throw new InvalidOperationException("Anthropic:ApiKey is not set (environment variable Anthropic__ApiKey).");
        var body = new JsonObject
        {
            ["model"] = _o.Model,
            ["max_tokens"] = MaxOutputTokens,
            ["system"] = system,
            ["tools"] = new JsonArray(tools.Select(t => (JsonNode)new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["input_schema"] = t.InputSchema.DeepClone(),
            }).ToArray()),
            ["messages"] = new JsonArray(messages.Select(ToJson).ToArray()),
        };

        using var req = new HttpRequestMessage(HttpMethod.Post, "v1/messages") { Content = JsonContent.Create(body) };
        req.Headers.Add("x-api-key", _o.ApiKey);
        req.Headers.Add("anthropic-version", _o.Version);
        using var resp = await _http.SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"Anthropic API returned HTTP {(int)resp.StatusCode}.");

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        var blocks = new List<Block>();
        foreach (var b in root.GetProperty("content").EnumerateArray())
        {
            switch (b.GetProperty("type").GetString())
            {
                case "text": blocks.Add(new TextBlock(b.GetProperty("text").GetString() ?? "")); break;
                case "tool_use":
                    blocks.Add(new ToolUseBlock(b.GetProperty("id").GetString()!, b.GetProperty("name").GetString()!, b.GetProperty("input").Clone()));
                    break;
            }
        }
        var usage = root.GetProperty("usage");
        return new LlmResponse(blocks, root.GetProperty("stop_reason").GetString() ?? "",
            usage.GetProperty("input_tokens").GetInt32(), usage.GetProperty("output_tokens").GetInt32());
    }

    private static JsonNode ToJson(Message m) => new JsonObject
    {
        ["role"] = m.Role,
        ["content"] = new JsonArray(m.Content.Select(BlockToJson).ToArray()),
    };

    private static JsonNode BlockToJson(Block b) => b switch
    {
        TextBlock t => new JsonObject { ["type"] = "text", ["text"] = t.Text },
        ToolUseBlock u => new JsonObject { ["type"] = "tool_use", ["id"] = u.Id, ["name"] = u.Name, ["input"] = JsonNode.Parse(u.Input.GetRawText()) },
        ToolResultBlock r => new JsonObject { ["type"] = "tool_result", ["tool_use_id"] = r.ToolUseId, ["content"] = r.Content, ["is_error"] = r.IsError },
        _ => throw new NotSupportedException(),
    };
}

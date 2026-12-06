using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using IncidentAgent.Config;
using Microsoft.Extensions.Options;

namespace IncidentAgent.Llm;

/// <summary>Chat client for a local Ollama server (POST api/chat, tool calling, no API key). Settings come from the Ollama options.</summary>
public sealed class OllamaLlmClient(HttpClient http, IOptions<OllamaOptions> options) : ILlmClient
{
    private readonly OllamaOptions _o = options.Value;

    public async Task<LlmResponse> CompleteAsync(string system, IReadOnlyList<Message> messages,
        IReadOnlyList<ToolDefinition> tools, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["model"] = _o.Model,
            ["stream"] = false,
            ["messages"] = BuildMessages(system, messages),
            ["options"] = new JsonObject { ["temperature"] = _o.Temperature },
        };
        if (tools.Count > 0)
            body["tools"] = new JsonArray(tools.Select(t => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["parameters"] = t.InputSchema.DeepClone() },
            }).ToArray());

        HttpResponseMessage resp;
        try { resp = await http.PostAsJsonAsync("api/chat", body, ct); }
        catch (HttpRequestException e) { throw new HttpRequestException($"Cannot reach Ollama at {_o.BaseUrl}. Is 'ollama serve' running and is model '{_o.Model}' pulled?", e); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new TimeoutException($"Ollama did not answer within {_o.TimeoutSeconds}s (Ollama:TimeoutSeconds)."); }
        using (resp)
        {
            // The body is not returned: only the status code.
            if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"Ollama returned HTTP {(int)resp.StatusCode} for model '{_o.Model}'.");
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            return Parse(doc.RootElement);
        }
    }

    internal static JsonArray BuildMessages(string system, IReadOnlyList<Message> messages)
    {
        var arr = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = system } };
        // Ollama tool results are matched by tool name, so remember which name each call id had.
        var names = messages.SelectMany(m => m.Content).OfType<ToolUseBlock>().GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First().Name);
        foreach (var m in messages)
        {
            var text = string.Join("\n", m.Content.OfType<TextBlock>().Select(t => t.Text));
            if (m.Role == "assistant")
            {
                var msg = new JsonObject { ["role"] = "assistant", ["content"] = text };
                var calls = m.Content.OfType<ToolUseBlock>().ToList();
                if (calls.Count > 0)
                    msg["tool_calls"] = new JsonArray(calls.Select(c => (JsonNode)new JsonObject
                    {
                        ["function"] = new JsonObject { ["name"] = c.Name, ["arguments"] = JsonNode.Parse(c.Input.GetRawText()) },
                    }).ToArray());
                arr.Add(msg);
                continue;
            }
            foreach (var r in m.Content.OfType<ToolResultBlock>())
                arr.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_name"] = names.GetValueOrDefault(r.ToolUseId, ""),
                    ["content"] = r.IsError ? "ERROR: " + r.Content : r.Content,
                });
            if (text.Length > 0) arr.Add(new JsonObject { ["role"] = "user", ["content"] = text });
        }
        return arr;
    }

    internal static LlmResponse Parse(JsonElement root)
    {
        var blocks = new List<Block>();
        var msg = root.TryGetProperty("message", out var m) ? m : default;
        if (msg.ValueKind == JsonValueKind.Object)
        {
            if (msg.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(c.GetString()))
                blocks.Add(new TextBlock(c.GetString()!));
            if (msg.TryGetProperty("tool_calls", out var calls) && calls.ValueKind == JsonValueKind.Array)
                foreach (var call in calls.EnumerateArray())
                {
                    var fn = call.GetProperty("function");
                    var args = fn.TryGetProperty("arguments", out var a) ? a : default;
                    // Some models send the arguments as a JSON string.
                    if (args.ValueKind == JsonValueKind.String) { using var d = JsonDocument.Parse(args.GetString()!); args = d.RootElement.Clone(); }
                    if (args.ValueKind != JsonValueKind.Object) { using var d = JsonDocument.Parse("{}"); args = d.RootElement.Clone(); }
                    blocks.Add(new ToolUseBlock("call_" + Guid.NewGuid().ToString("N")[..10], fn.GetProperty("name").GetString()!, args.Clone()));
                }
        }
        var reason = root.TryGetProperty("done_reason", out var dr) ? dr.GetString() : null;
        var stop = blocks.OfType<ToolUseBlock>().Any() ? "tool_use" : reason == "length" ? "max_tokens" : "end_turn";
        int Tok(string n) => root.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
        return new LlmResponse(blocks, stop, Tok("prompt_eval_count"), Tok("eval_count"));
    }
}

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using IncidentAgent.Config;
using IncidentAgent.Llm;
using Microsoft.Extensions.Options;
using Xunit;

namespace IncidentAgent.Tests;

public class LlmClientTests
{
    sealed class Stub(Func<HttpRequestMessage, (HttpStatusCode, string)> reply) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests = [];
        public List<string> Bodies = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Requests.Add(req);
            Bodies.Add(req.Content is null ? "" : await req.Content.ReadAsStringAsync(ct));
            var (code, body) = reply(req);
            return new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    static OllamaLlmClient Ollama(Stub stub, OllamaOptions? o = null)
    {
        o ??= new OllamaOptions { Model = "qwen-test", Temperature = 0.2 };
        return new OllamaLlmClient(new HttpClient(stub) { BaseAddress = new Uri(o.BaseUrl) }, Options.Create(o));
    }

    static readonly ToolDefinition Tool = new("query_logs", "Search logs", JsonNode.Parse("{\"type\":\"object\",\"properties\":{}}")!);

    [Fact]
    public async Task Ollama_SendsChatRequest_WithToolsAndSettings()
    {
        var stub = new Stub(_ => (HttpStatusCode.OK, "{\"message\":{\"role\":\"assistant\",\"content\":\"hi\"},\"done\":true,\"done_reason\":\"stop\",\"prompt_eval_count\":7,\"eval_count\":3}"));
        var r = await Ollama(stub).CompleteAsync("SYS", [new Message("user", [new TextBlock("start")])], [Tool], default);
        Assert.Equal("http://localhost:11434/api/chat", stub.Requests[0].RequestUri!.ToString());
        var body = JsonNode.Parse(stub.Bodies[0])!;
        Assert.Equal("qwen-test", (string?)body["model"]);
        Assert.False((bool)body["stream"]!);
        Assert.Equal(0.2, (double)body["options"]!["temperature"]!);
        Assert.Equal("system", (string?)body["messages"]![0]!["role"]); Assert.Equal("SYS", (string?)body["messages"]![0]!["content"]);
        Assert.Equal("user", (string?)body["messages"]![1]!["role"]);
        Assert.Equal("query_logs", (string?)body["tools"]![0]!["function"]!["name"]);
        Assert.Equal("function", (string?)body["tools"]![0]!["type"]);
        Assert.Equal("end_turn", r.StopReason); Assert.Equal(7, r.InputTokens); Assert.Equal(3, r.OutputTokens);
        Assert.Equal("hi", Assert.IsType<TextBlock>(Assert.Single(r.Content)).Text);
    }

    [Fact]
    public async Task Ollama_ToolCalls_BecomeToolUseBlocks_WithGeneratedIds()
    {
        var stub = new Stub(_ => (HttpStatusCode.OK, "{\"message\":{\"role\":\"assistant\",\"content\":\"\",\"tool_calls\":[{\"function\":{\"name\":\"query_logs\",\"arguments\":{\"level\":\"error\"}}},{\"function\":{\"name\":\"get_alert\",\"arguments\":\"{}\"}}]},\"done\":true}"));
        var r = await Ollama(stub).CompleteAsync("s", [new Message("user", [new TextBlock("go")])], [Tool], default);
        var calls = r.Content.OfType<ToolUseBlock>().ToList();
        Assert.Equal("tool_use", r.StopReason);
        Assert.Equal(["query_logs", "get_alert"], calls.Select(c => c.Name));
        Assert.Equal("error", calls[0].Input.GetProperty("level").GetString());
        Assert.Equal(JsonValueKind.Object, calls[1].Input.ValueKind);          // string arguments are parsed
        Assert.NotEqual(calls[0].Id, calls[1].Id);
        Assert.All(calls, c => Assert.StartsWith("call_", c.Id));
    }

    [Fact]
    public async Task Ollama_RoundTrip_SendsAssistantToolCalls_AndToolResultsByName()
    {
        var stub = new Stub(_ => (HttpStatusCode.OK, "{\"message\":{\"content\":\"done\"},\"done\":true}"));
        var input = JsonDocument.Parse("{\"level\":\"error\"}").RootElement.Clone();
        var msgs = new List<Message>
        {
            new("user", [new TextBlock("go")]),
            new("assistant", [new ToolUseBlock("c1", "query_logs", input)]),
            new("user", [new ToolResultBlock("c1", "line", false), new ToolResultBlock("c2", "boom", true)]),
        };
        await Ollama(stub).CompleteAsync("s", msgs, [], default);
        var m = JsonNode.Parse(stub.Bodies[0])!["messages"]!.AsArray();
        Assert.Equal("assistant", (string?)m[2]!["role"]);
        Assert.Equal("query_logs", (string?)m[2]!["tool_calls"]![0]!["function"]!["name"]);
        Assert.Equal("error", (string?)m[2]!["tool_calls"]![0]!["function"]!["arguments"]!["level"]);
        Assert.Equal("tool", (string?)m[3]!["role"]); Assert.Equal("query_logs", (string?)m[3]!["tool_name"]); Assert.Equal("line", (string?)m[3]!["content"]);
        Assert.StartsWith("ERROR:", (string?)m[4]!["content"]);
        Assert.Null(JsonNode.Parse(stub.Bodies[0])!["tools"]);                  // no tools key when none are offered
    }

    [Fact]
    public async Task Ollama_LengthMapsToMaxTokens_AndHttpErrorsHideTheBody()
    {
        var len = new Stub(_ => (HttpStatusCode.OK, "{\"message\":{\"content\":\"cut\"},\"done\":true,\"done_reason\":\"length\"}"));
        Assert.Equal("max_tokens", (await Ollama(len).CompleteAsync("s", [new Message("user", [new TextBlock("x")])], [], default)).StopReason);
        var bad = new Stub(_ => (HttpStatusCode.NotFound, "model 'qwen-test' not found SECRET-DETAIL"));
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => Ollama(bad).CompleteAsync("s", [new Message("user", [new TextBlock("x")])], [], default));
        Assert.Contains("404", ex.Message); Assert.DoesNotContain("SECRET-DETAIL", ex.Message);
    }

    [Fact]
    public async Task Anthropic_UsesConfiguredBaseUrl_Version_Key_AndModel()
    {
        var stub = new Stub(_ => (HttpStatusCode.OK, "{\"content\":[{\"type\":\"text\",\"text\":\"ok\"}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":1,\"output_tokens\":2}}"));
        var o = new AnthropicOptions { ApiKey = "k-123", Version = "2099-01-01", Model = "m-test", BaseUrl = "https://gw.example/" };
        var c = new AnthropicLlmClient(new HttpClient(stub) { BaseAddress = new Uri(o.BaseUrl) }, Options.Create(o));
        await c.CompleteAsync("s", [new Message("user", [new TextBlock("x")])], [], default);
        var req = stub.Requests[0];
        Assert.Equal("https://gw.example/v1/messages", req.RequestUri!.ToString());
        Assert.Equal("k-123", req.Headers.GetValues("x-api-key").Single());
        Assert.Equal("2099-01-01", req.Headers.GetValues("anthropic-version").Single());
        Assert.Equal("m-test", (string?)JsonNode.Parse(stub.Bodies[0])!["model"]);
    }

    [Fact]
    public async Task Anthropic_WithoutKey_FailsBeforeAnyRequest_AndErrorsHideTheBody()
    {
        var stub = new Stub(_ => (HttpStatusCode.Unauthorized, "SECRET-DETAIL"));
        var noKey = new AnthropicLlmClient(new HttpClient(stub) { BaseAddress = new Uri("https://x/") }, Options.Create(new AnthropicOptions()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => noKey.CompleteAsync("s", [new Message("user", [new TextBlock("x")])], [], default));
        Assert.Empty(stub.Requests);
        var withKey = new AnthropicLlmClient(new HttpClient(stub) { BaseAddress = new Uri("https://x/") }, Options.Create(new AnthropicOptions { ApiKey = "k" }));
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => withKey.CompleteAsync("s", [new Message("user", [new TextBlock("x")])], [], default));
        Assert.Contains("401", ex.Message); Assert.DoesNotContain("SECRET-DETAIL", ex.Message);
    }

    [Fact]
    public void Host_ResolvesTheClientForTheConfiguredProvider()
    {
        var d = Path.Combine(Path.GetTempPath(), "cfg-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        foreach (var (prov, type) in new[] { ("Ollama", typeof(OllamaLlmClient)), ("Anthropic", typeof(AnthropicLlmClient)) })
        {
            using var host = AgentHost.Build(d, null, new Dictionary<string, string?> { ["Llm:Provider"] = prov }, out _);
            AgentHost.Start(host);
            Assert.IsType(type, host.Services.GetService(typeof(ILlmClient)));
        }
    }
}

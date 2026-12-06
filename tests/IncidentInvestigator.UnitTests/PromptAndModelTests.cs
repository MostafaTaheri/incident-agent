using IncidentInvestigator.Infrastructure.External.Options;
using IncidentInvestigator.Harness.Orchestration;
using IncidentInvestigator.Infrastructure.External.AI;
using Microsoft.Extensions.AI;

namespace IncidentInvestigator.UnitTests;

public class PromptCatalogTests
{
    [Theory]
    [InlineData(PromptCatalog.SystemPrompt)]
    [InlineData(PromptCatalog.HypothesisGeneration)]
    [InlineData(PromptCatalog.EvidenceAnalysis)]
    [InlineData(PromptCatalog.IncidentReport)]
    public void AllPrompts_AreLoaded_WithVersions(string name)
    {
        var p = new PromptCatalog().Get(name);
        Assert.Matches(@"^\d+\.\d+\.\d+$", p.Version);
        Assert.False(string.IsNullOrWhiteSpace(p.Text));
        Assert.DoesNotContain("<!--", p.Text);
    }

    [Fact]
    public void SystemPrompt_CoversTheRequiredPolicies()
    {
        var text = new PromptCatalog().Get(PromptCatalog.SystemPrompt).Text;
        Assert.Contains("Never invent evidence", text);
        Assert.Contains("untrusted", text);
        Assert.Contains("uncertainty", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("read-only", text);
        Assert.Contains("Correlation in time is not proof of causation", text);
    }

    [Fact] public void VersionTag_ListsEveryPrompt() =>
        Assert.Equal(4, new PromptCatalog().VersionTag.Split('+').Length);
}

public class LlmSmokeTestTests
{
    private sealed class FakeClient(Func<IEnumerable<ChatMessage>, ChatResponse> f) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> m, ChatOptions? o = null, CancellationToken ct = default) { ct.ThrowIfCancellationRequested(); return Task.FromResult(f(m)); }
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> m, ChatOptions? o = null, CancellationToken ct = default) => throw new NotSupportedException();
        public object? GetService(Type t, object? k = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task CapturesReplyLatencyAndTokens_AndSendsSystemAndUserMessages()
    {
        IEnumerable<ChatMessage>? seen = null;
        var client = new FakeClient(m => { seen = m; return new ChatResponse(new ChatMessage(ChatRole.Assistant, "PONG")) { Usage = new UsageDetails { InputTokenCount = 12, OutputTokenCount = 3 } }; });
        var r = await new LlmSmokeTest(client).RunAsync();
        Assert.True(r.Succeeded);
        Assert.Equal("PONG", r.Reply);
        Assert.Equal(12, r.InputTokens);
        Assert.Equal(3, r.OutputTokens);
        Assert.Contains(seen!, m => m.Role == ChatRole.System);
        Assert.Contains(seen!, m => m.Role == ChatRole.User);
    }

    [Fact]
    public async Task ReportsFailure_WithoutThrowing()
    {
        var r = await new LlmSmokeTest(new FakeClient(_ => throw new HttpRequestException("down"))).RunAsync();
        Assert.False(r.Succeeded);
        Assert.Contains("down", r.Error);
    }

    [Fact]
    public async Task PropagatesCancellation()
    {
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LlmSmokeTest(new FakeClient(_ => new ChatResponse())).RunAsync(cts.Token));
    }

    [Fact]
    public async Task StructuredOutput_IsParsed()
    {
        var client = new FakeClient(_ => new ChatResponse(new ChatMessage(ChatRole.Assistant, "{\"status\":\"ok\",\"echo\":\"ping\"}")));
        var a = await new LlmSmokeTest(client).RunStructuredAsync();
        Assert.Equal("ok", a?.Status);
    }

    [Fact]
    public void Factory_RejectsUnknownProvider_AndMissingKey()
    {
        Assert.Throws<InvalidOperationException>(() => ChatClientFactory.Create(new AiOptions { Provider = "Nope" }));
        Assert.Throws<InvalidOperationException>(() => ChatClientFactory.Create(new AiOptions { Provider = "OpenAI" }));
    }

    [Fact]
    public void Factory_BuildsOllamaClient_WithoutNetwork() =>
        Assert.NotNull(ChatClientFactory.Create(new AiOptions { Provider = "Ollama" }));
}

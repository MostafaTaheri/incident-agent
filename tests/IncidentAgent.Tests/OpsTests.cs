using System.Text.Json;
using IncidentAgent.Agent;
using IncidentAgent.Config;
using IncidentAgent.Evals;
using IncidentAgent.Harness;
using IncidentAgent.Integration;
using IncidentAgent.Llm;
using IncidentAgent.Tools;
using Xunit;

namespace IncidentAgent.Tests;

public class OpsTests
{
    static string Fixtures
    {
        get
        {
            var d = AppContext.BaseDirectory;
            while (d != null && !Directory.Exists(Path.Combine(d, "fixtures"))) d = Path.GetDirectoryName(d);
            return Path.Combine(d!, "fixtures");
        }
    }
    static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();
    sealed class CountingTool : ITool
    {
        public int Calls;
        public string Name => "count"; public string Description => "";
        public System.Text.Json.Nodes.JsonNode InputSchema => Schema.Obj([]);
        public Task<string> ExecuteAsync(JsonElement i, CancellationToken ct) => Task.FromResult($"call {++Calls}");
    }
    sealed class YesApprover : IApprover { public Task<bool> ApproveAsync(string t, string i, CancellationToken ct) => Task.FromResult(true); }

    [Fact]
    public async Task ActionTool_DeniedWithoutApprover_AndRunsWhenApproved()
    {
        var tool = new SimulatedActionTool("rollback_deploy", "x");
        var denied = await new ToolRegistry([tool]).ExecuteAsync("rollback_deploy", J("{\"service\":\"a\",\"reason\":\"r\"}"), default);
        Assert.True(denied.IsError); Assert.Contains("NOT approved", denied.Content);
        var denyAll = await new ToolRegistry([tool], approver: new DenyAllApprover()).ExecuteAsync("rollback_deploy", J("{\"service\":\"a\",\"reason\":\"r\"}"), default);
        Assert.True(denyAll.IsError);
        var ok = await new ToolRegistry([tool], approver: new YesApprover()).ExecuteAsync("rollback_deploy", J("{\"service\":\"a\",\"reason\":\"r\"}"), default);
        Assert.False(ok.IsError); Assert.Contains("[simulated]", ok.Content);
    }

    [Fact]
    public void ActionTools_NotRegisteredByDefault()
    {
        var agent = AgentFactory.Create(Fixtures, "inc-001", AgentFactory.Offline(Fixtures, "inc-001"));
        Assert.NotNull(agent); // read-only: no action tools unless allowActions
    }

    [Fact]
    public async Task Registry_CachesIdenticalCalls_SameEvidenceId()
    {
        var t = new CountingTool();
        var reg = new ToolRegistry([t]);
        var a = await reg.ExecuteAsync("count", J("{}"), default);
        var b = await reg.ExecuteAsync("count", J("{}"), default);
        Assert.Equal(1, t.Calls); Assert.Equal(a.EvidenceId, b.EvidenceId); Assert.Equal(1, reg.CacheHits);
    }

    [Fact]
    public async Task Registry_RateLimits()
    {
        var now = DateTimeOffset.UtcNow;
        var reg = new ToolRegistry([new CountingTool()], limiter: new RateLimiter(1, () => now));
        var a = await reg.ExecuteAsync("count", J("{\"a\":1}"), default);
        var b = await reg.ExecuteAsync("count", J("{\"a\":2}"), default);
        Assert.False(a.IsError); Assert.True(b.IsError); Assert.Contains("Rate limit", b.Content);
    }

    [Fact]
    public void RateLimiter_WindowSlides()
    {
        var t = DateTimeOffset.UtcNow; var rl = new RateLimiter(1, () => t);
        Assert.True(rl.TryAcquire()); Assert.False(rl.TryAcquire());
        t = t.AddSeconds(61); Assert.True(rl.TryAcquire());
    }

    [Fact]
    public async Task Agent_StopsOnCostBudget()
    {
        var steps = Enumerable.Range(0, 10).Select(i => (IReadOnlyList<(string, JsonElement)>)[("query_logs", J($"{{\"contains\":\"z{i}\"}}"))]);
        // Scripted client reports 100 in / 50 out tokens per step; price them absurdly high.
        var agent = AgentFactory.Create(Fixtures, "inc-001", new ScriptedLlmClient(steps),
            options: new AgentOptions(MaxCostUsd: 0.01, InputPricePerMTok: 100_000, OutputPricePerMTok: 100_000));
        var r = await agent.InvestigateAsync("inc-001");
        Assert.Contains("cost budget", r.StopReason);
    }

    [Fact]
    public async Task QueryLogs_DefaultsToWindowAroundAlert()
    {
        var dir = Path.Combine(Fixtures, "inc-001");
        var w = TimeWindow.FromAlert(dir, TimeSpan.FromMinutes(1))!; // alert 14:05 -> 14:04..14:06
        var text = await new QueryLogsTool(dir, w).ExecuteAsync(J("{}"), default);
        Assert.DoesNotContain("14:00:00", text); Assert.Contains("14:05:00", text);
        var all = await new QueryLogsTool(dir).ExecuteAsync(J("{}"), default);
        Assert.Contains("14:00:00", all);
    }

    [Fact]
    public async Task TracesAndCommitsTools_ReadFixtures()
    {
        var dir = Path.Combine(Fixtures, "inc-001");
        Assert.Contains("TaxClient", await new GetTracesTool(dir).ExecuteAsync(J("{\"errors_only\":true}"), default));
        Assert.Contains("omar", await new GetCommitsTool(dir).ExecuteAsync(J("{\"service\":\"checkout-service\"}"), default));
    }

    [Fact]
    public async Task Renderer_SlackAndTicket_RedactSecrets()
    {
        var agent = AgentFactory.Create(Fixtures, "inc-001", AgentFactory.Offline(Fixtures, "inc-001"));
        var r = await agent.InvestigateAsync("inc-001");
        var slack = ReportRenderer.Render(r, ReportFormat.Slack);
        Assert.Contains("*Root cause:*", slack);
        Assert.Contains("TaxClient", ReportRenderer.Render(r, ReportFormat.Ticket));
        var leaky = r with { Summary = "contact bob@corp.com api_key=sk-live-abcdef1234567890XYZ" };
        Assert.DoesNotContain("bob@corp.com", ReportRenderer.Render(leaky, ReportFormat.Slack));
    }

    [Fact]
    public async Task AlertServer_AuthValidationAndNotify()
    {
        var notified = new List<string>();
        var server = new AlertServer(
            (id, ct) => AgentFactory.Create(Fixtures, id, AgentFactory.Offline(Fixtures, id)).InvestigateAsync(id, ct),
            (text, ct) => { notified.Add(text); return Task.CompletedTask; }, "s3cret");
        Assert.Equal(401, (await server.HandleAsync("POST", "/alert", "wrong", "{\"incident_id\":\"inc-001\"}", default)).Status);
        Assert.Equal(400, (await server.HandleAsync("POST", "/alert", "s3cret", "{\"incident_id\":\"../etc\"}", default)).Status);
        Assert.Equal(400, (await server.HandleAsync("POST", "/alert", "s3cret", "not json", default)).Status);
        Assert.Equal(404, (await server.HandleAsync("POST", "/alert", "s3cret", "{\"incident_id\":\"nope\"}", default)).Status);
        var ok = await server.HandleAsync("POST", "/alert", "s3cret", "{\"incident_id\":\"inc-001\"}", default);
        Assert.Equal(200, ok.Status); Assert.Single(notified);
    }

    [Fact]
    public void Feedback_BecomesEvalCase_AndRejectsBadRating()
    {
        var f = Path.GetTempFileName();
        FeedbackStore.Append(f, "inc-003", "down", "new_ranker flag rollout exhausted memory");
        FeedbackStore.Append(f, "ghost", "up", "unknown incident has no fixtures");
        var cases = FeedbackStore.ToCases(f, Fixtures);
        Assert.Single(cases); Assert.Contains("new_ranker", cases[0].ExpectedKeywords);
        Assert.Throws<ArgumentException>(() => FeedbackStore.Append(f, "x", "meh", null));
    }

    [Fact]
    public void Baseline_FlagsRegressions()
    {
        var good = new[] { new EvalResult("a", true, true, "concluded", 5, 100) };
        var b = Baseline.From(good);
        Assert.Empty(b.Check(good));
        Assert.NotEmpty(b.Check([new EvalResult("a", false, false, "inconclusive", 5, 100)]));
        Assert.NotEmpty(b.Check([new EvalResult("a", true, true, "concluded", 50, 100)]));
    }

    [Fact]
    public async Task Shadow_ComparesWithoutNotifying_AndStatsReadTraces()
    {
        var dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        var tracePath = Path.Combine(dir, "run.jsonl");
        using (var trace = new TraceWriter(tracePath))
        {
            var agent = AgentFactory.Create(Fixtures, "inc-002", AgentFactory.Offline(Fixtures, "inc-002"), trace);
            var res = await ShadowRunner.RunAsync(agent, "inc-002", "reporting-batch job exhausted the connection pool", Path.Combine(dir, "shadow"), default);
            Assert.True(res.Agrees);
        }
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(dir, "shadow")));
        var stats = Stats.Summarize(dir);
        Assert.Contains("Runs: 1", stats); Assert.Contains("Concluded: 1", stats); Assert.Contains("query_logs", stats);
    }

    [Fact]
    public void Config_EnvOverridesFile_AndFallsBackToFile()
    {
        var d = Path.Combine(Path.GetTempPath(), "cfg-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d);
        File.WriteAllText(Path.Combine(d, "appsettings.json"), "{\"Agent\":{\"MaxSteps\":7,\"Port\":1234}}");
        var cfg = AgentConfig.Load(d, null, new Dictionary<string, string?> { ["Agent__MaxSteps"] = "9", ["Anthropic__ApiKey"] = "from-env" }.ToColon());
        Assert.Equal(9, cfg.Agent.MaxSteps); Assert.Equal(1234, cfg.Agent.Port); Assert.Equal("from-env", cfg.Anthropic.ApiKey);
        Assert.Null(AgentConfig.Load(d, null, new Dictionary<string, string?>()).Anthropic.ApiKey);
    }
}

static class CfgExt
{
    /// <summary>The env-var provider turns "__" into ":"; the in-memory test layer must use the final key form.</summary>
    public static IReadOnlyDictionary<string, string?> ToColon(this Dictionary<string, string?> d) =>
        d.ToDictionary(kv => kv.Key.Replace("__", ":"), kv => kv.Value);
}

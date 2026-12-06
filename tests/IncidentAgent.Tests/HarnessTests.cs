using System.Text.Json;
using IncidentAgent.Agent;
using IncidentAgent.Harness;
using IncidentAgent.Llm;
using IncidentAgent.Tools;
using Xunit;

namespace IncidentAgent.Tests;

public class HarnessTests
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

    sealed class BigTool : ITool
    {
        public string Name => "big"; public string Description => "";
        public System.Text.Json.Nodes.JsonNode InputSchema => Schema.Obj([]);
        public Task<string> ExecuteAsync(JsonElement i, CancellationToken ct) =>
            Task.FromResult(new string('x', 20_000) + " contact bob@corp.com password=hunter2");
    }

    [Fact]
    public async Task Registry_RejectsToolNotInAllowlist()
    {
        var reg = new ToolRegistry([new BigTool()]);
        var r = await reg.ExecuteAsync("restart_service", J("{}"), default);
        Assert.True(r.IsError);
        Assert.Null(r.EvidenceId);
    }

    [Fact]
    public async Task Registry_CapsOutputAndWrapsAsUntrusted()
    {
        var reg = new ToolRegistry([new BigTool()], maxOutputChars: 1000);
        var r = await reg.ExecuteAsync("big", J("{}"), default);
        Assert.Equal("E1", r.EvidenceId);
        Assert.Contains("truncated", r.Content);
        Assert.Contains("<untrusted_data", r.Content);
        Assert.True(reg.IsKnownEvidence("E1"));
        Assert.False(reg.IsKnownEvidence("E2"));
    }

    [Fact]
    public void Redactor_MasksSecretsAndPii()
    {
        var s = Redactor.Redact("user jane@x.com api_key=sk-live-abcdef1234567890XYZ Bearer abcdefgh12345 password: hunter2");
        Assert.DoesNotContain("jane@x.com", s);
        Assert.DoesNotContain("hunter2", s);
        Assert.DoesNotContain("abcdef1234567890", s);
        Assert.DoesNotContain("abcdefgh12345", s);
    }

    [Fact]
    public void Validator_CatchesFabricatedCitation()
    {
        var r = new Report("concluded", "x", "high", "s", [], [new Finding("claim", ["E99"])], [], 1, 1);
        var errs = EvidenceValidator.Validate(r, id => id == "E1");
        Assert.Contains(errs, e => e.Contains("E99"));
    }

    [Fact]
    public async Task Agent_StopsWhenStepBudgetExhausted()
    {
        var call = new[] { ("query_metrics", J("{}")) };
        // Different inputs each turn so the stuck detector does not fire first.
        var steps = Enumerable.Range(0, 10).Select(i => (IReadOnlyList<(string, JsonElement)>)[("query_logs", J($"{{\"contains\":\"a{i}\"}}"))]);
        var agent = AgentFactory.Create(Fixtures, "inc-001", new ScriptedLlmClient(steps), options: new AgentOptions(MaxSteps: 3));
        var r = await agent.InvestigateAsync("inc-001");
        Assert.Equal("inconclusive", r.Outcome);
        Assert.Contains("step budget", r.StopReason);
    }

    [Fact]
    public async Task Agent_DetectsStuckLoop()
    {
        var steps = Enumerable.Range(0, 10).Select(_ => (IReadOnlyList<(string, JsonElement)>)[("get_alert", J("{}"))]);
        var agent = AgentFactory.Create(Fixtures, "inc-001", new ScriptedLlmClient(steps));
        var r = await agent.InvestigateAsync("inc-001");
        Assert.Equal("inconclusive", r.Outcome);
        Assert.Contains("stuck", r.StopReason);
    }

    [Fact]
    public async Task Agent_RejectsFakeCitationsThenGivesUp()
    {
        var bad = J("""{"outcome":"concluded","root_cause":"x","confidence":"high","summary":"s","findings":[{"claim":"c","evidence":["E42"]}]}""");
        var steps = Enumerable.Range(0, 5).Select(i => (IReadOnlyList<(string, JsonElement)>)[("submit_report", J(bad.GetRawText().Replace("\"c\"", $"\"c{i}\"")))]);
        var agent = AgentFactory.Create(Fixtures, "inc-001", new ScriptedLlmClient(steps));
        var r = await agent.InvestigateAsync("inc-001");
        Assert.Equal("inconclusive", r.Outcome);
        Assert.Contains("evidence validation", r.StopReason);
    }

    [Theory]
    [InlineData("inc-001", "TaxClient")]
    [InlineData("inc-002", "reporting-batch")]
    [InlineData("inc-003", "new_ranker")]
    public async Task ScriptedRun_ProducesGroundedReport(string id, string keyword)
    {
        var agent = AgentFactory.Create(Fixtures, id, AgentFactory.Offline(Fixtures, id));
        var r = await agent.InvestigateAsync(id);
        Assert.Equal("concluded", r.Outcome);
        Assert.Contains(keyword, r.RootCause);
        Assert.All(r.Findings, f => Assert.NotEmpty(f.Evidence));
    }

    [Fact]
    public void Compactor_ShrinksOldToolResultsOnly()
    {
        var big = new string('y', 5000);
        var msgs = Enumerable.Range(0, 10).Select(i =>
            new Message("user", [new ToolResultBlock($"t{i}", big, false)])).ToList();
        var c = new ContextCompactor(maxChars: 10_000, keepRecent: 2).Compact(msgs);
        Assert.True(((ToolResultBlock)c[0].Content[0]).Content.Length < 1000);
        Assert.Equal(5000, ((ToolResultBlock)c[^1].Content[0]).Content.Length);
    }
}

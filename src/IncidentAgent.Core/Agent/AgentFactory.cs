using IncidentAgent.Config;
using IncidentAgent.Harness;
using IncidentAgent.Llm;
using IncidentAgent.Tools;
using IncidentAgent.Tools.Live;

namespace IncidentAgent.Agent;

public static class AgentFactory
{
    /// <summary>
    /// Builds an agent. Each data tool is fixture-backed unless <paramref name="backends"/> selects a live adapter for it.
    /// With <paramref name="alert"/> (webhook payload) no fixture folder is needed as long as every tool is live.
    /// Approval-gated action tools are added only if <paramref name="allowActions"/>.
    /// </summary>
    public static InvestigationAgent Create(string fixturesRoot, string incidentId, ILlmClient llm,
        TraceWriter? trace = null, Action<string>? progress = null, AgentOptions? options = null,
        IApprover? approver = null, bool allowActions = false, int? maxToolCallsPerMinute = null,
        BackendsConfig? backends = null, AlertInfo? alert = null, HttpMessageHandler? handler = null)
    {
        var dir = Path.Combine(fixturesRoot, incidentId);
        var hasFixtures = Directory.Exists(dir);
        if (alert is null && !hasFixtures) throw new DirectoryNotFoundException($"No fixtures for '{incidentId}' in {fixturesRoot}");
        var pad = new Scratchpad();
        var window = alert?.Window ?? (hasFixtures ? TimeWindow.FromAlert(dir) : null);
        var cfg = backends ?? new BackendsConfig();
        var tools = new List<ITool> { alert is not null ? new PayloadAlertTool(alert) : new GetAlertTool(dir) };
        tools.AddRange(ToolBackends.Build(cfg, hasFixtures ? dir : null, window, alert?.Service ?? FixtureService(dir), handler));
        tools.Add(new SearchRunbooksTool(hasFixtures ? dir : cfg.RunbooksDir));
        tools.Add(new ScratchpadTool(pad));
        if (allowActions) tools.AddRange(SimulatedActionTool.Defaults());
        var limiter = maxToolCallsPerMinute is { } n ? new RateLimiter(n) : null;
        var registry = new ToolRegistry(tools, approver: allowActions ? approver ?? new DenyAllApprover() : null, limiter: limiter);
        return new InvestigationAgent(llm, registry, pad, options, trace, progress);
    }

    private static string? FixtureService(string dir)
    {
        var path = Path.Combine(dir, "alert.json");
        if (!File.Exists(path)) return null;
        using var d = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        return d.RootElement.S("service");
    }

    public static ILlmClient Offline(string fixturesRoot, string incidentId) =>
        ScriptedLlmClient.FromFile(Path.Combine(fixturesRoot, incidentId, "script.json"));
}

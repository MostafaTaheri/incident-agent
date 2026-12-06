using System.Text.Json;
using IncidentAgent.Agent;

namespace IncidentAgent.Evals;

public sealed record ShadowResult(string Incident, string Outcome, string AgentRootCause, string HumanRootCause, bool Agrees, string[] HumanKeywords);

/// <summary>Runs the agent on an incident, compares to the human RCA and writes files. Never notifies anyone.</summary>
public static class ShadowRunner
{
    public static async Task<ShadowResult> RunAsync(InvestigationAgent agent, string incident, string humanRca, string outDir, CancellationToken ct)
    {
        var report = await agent.InvestigateAsync(incident, ct);
        var kws = Keywords.From(humanRca);
        var text = report.RootCause + " " + report.Summary;
        var hits = kws.Count(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
        var agrees = report.Outcome == "concluded" && kws.Length > 0 && hits * 2 >= kws.Length;
        var result = new ShadowResult(incident, report.Outcome, report.RootCause, humanRca.Trim(), agrees, kws);
        Directory.CreateDirectory(outDir);
        var stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        File.WriteAllText(Path.Combine(outDir, $"{incident}-{stamp}.json"), JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(outDir, $"{incident}-{stamp}.md"), ReportRenderer.Render(report, ReportFormat.Markdown));
        return result;
    }
}

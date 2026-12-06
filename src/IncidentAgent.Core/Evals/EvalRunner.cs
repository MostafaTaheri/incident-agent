using System.Text;
using System.Text.Json;
using IncidentAgent.Agent;
using IncidentAgent.Llm;

namespace IncidentAgent.Evals;

public sealed record EvalCase(string Incident, string[] ExpectedKeywords);
public sealed record EvalResult(string Incident, bool RootCauseMatch, bool Grounded, string Outcome, int Steps, int Tokens);

public static class EvalRunner
{
    public static List<EvalCase> LoadCases(string path) =>
        JsonSerializer.Deserialize<List<EvalCase>>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];

    public static async Task<List<EvalResult>> RunAsync(IEnumerable<EvalCase> cases, string fixtures,
        Func<string, ILlmClient> llmFor, CancellationToken ct = default, AgentOptions? options = null)
    {
        var results = new List<EvalResult>();
        foreach (var c in cases)
        {
            var agent = AgentFactory.Create(fixtures, c.Incident, llmFor(c.Incident), options: options);
            var r = await agent.InvestigateAsync(c.Incident, ct);
            var text = r.RootCause + " " + r.Summary;
            var match = r.Outcome == "concluded" && Keywords.Matches(text, c.ExpectedKeywords);
            // Grounded: concluded reports only come back after EvidenceValidator passes.
            results.Add(new EvalResult(c.Incident, match, r.Outcome == "concluded", r.Outcome, r.Steps, r.Tokens));
        }
        return results;
    }

    public static string Scorecard(IReadOnlyList<EvalResult> rs)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{"incident",-10} {"root cause",-11} {"grounded",-9} {"outcome",-13} {"steps",5} {"tokens",8}");
        foreach (var r in rs)
            sb.AppendLine($"{r.Incident,-10} {(r.RootCauseMatch ? "PASS" : "FAIL"),-11} {(r.Grounded ? "yes" : "no"),-9} {r.Outcome,-13} {r.Steps,5} {r.Tokens,8}");
        var pass = rs.Count(r => r.RootCauseMatch);
        sb.AppendLine($"\nRoot-cause accuracy: {pass}/{rs.Count} ({(rs.Count == 0 ? 0 : 100.0 * pass / rs.Count):0}%)");
        return sb.ToString();
    }
}

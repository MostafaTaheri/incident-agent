using System.Text;

namespace IncidentAgent.Agent;

public sealed record Finding(string Claim, IReadOnlyList<string> Evidence);

public sealed record Report(
    string Outcome,            // "concluded" | "inconclusive"
    string RootCause,
    string Confidence,         // high | medium | low
    string Summary,
    IReadOnlyList<string> Timeline,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<string> NextSteps,
    int Steps, int Tokens, string? StopReason = null, double CostUsd = 0)
{
    public string ToMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Incident report ({Outcome})");
        if (StopReason is not null) sb.AppendLine($"_Stopped: {StopReason}_");
        sb.AppendLine().AppendLine($"**Root cause:** {RootCause}").AppendLine($"**Confidence:** {Confidence}");
        sb.AppendLine().AppendLine("## Summary").AppendLine(Summary);
        if (Timeline.Count > 0) { sb.AppendLine().AppendLine("## Timeline"); foreach (var t in Timeline) sb.AppendLine($"- {t}"); }
        if (Findings.Count > 0)
        {
            sb.AppendLine().AppendLine("## Findings");
            foreach (var f in Findings) sb.AppendLine($"- {f.Claim} [{string.Join(", ", f.Evidence)}]");
        }
        if (NextSteps.Count > 0) { sb.AppendLine().AppendLine("## Suggested next steps (human-approved action only)"); foreach (var n in NextSteps) sb.AppendLine($"- {n}"); }
        sb.AppendLine().AppendLine($"_Steps: {Steps}, tokens: {Tokens}, est. cost: ${CostUsd:0.####}_");
        return sb.ToString();
    }

    public static Report Inconclusive(string reason, int steps, int tokens, string? notes = null) =>
        new("inconclusive", "Unknown", "low", notes ?? "Investigation did not reach a grounded conclusion.", [], [], [], steps, tokens, reason);
}

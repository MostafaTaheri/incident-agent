using System.Text;
using IncidentAgent.Harness;

namespace IncidentAgent.Agent;

public enum ReportFormat { Markdown, Slack, Ticket }

public static class ReportRenderer
{
    public static ReportFormat Parse(string? s) => s?.ToLowerInvariant() switch
    {
        "slack" => ReportFormat.Slack, "ticket" => ReportFormat.Ticket, _ => ReportFormat.Markdown,
    };

    public static string Render(Report r, ReportFormat f) => Redactor.Redact(f switch
    {
        ReportFormat.Slack => Slack(r),
        ReportFormat.Ticket => Ticket(r),
        _ => r.ToMarkdown(),
    });

    public static string Slack(Report r)
    {
        var sb = new StringBuilder();
        sb.AppendLine(r.Outcome == "concluded" ? ":mag: *Incident investigation: root cause found*" : ":warning: *Incident investigation: inconclusive*");
        sb.AppendLine($"*Root cause:* {r.RootCause} (confidence: {r.Confidence})");
        sb.AppendLine(r.Summary);
        foreach (var f in r.Findings) sb.AppendLine($"• {f.Claim} `{string.Join(", ", f.Evidence)}`");
        if (r.NextSteps.Count > 0) { sb.AppendLine("*Suggested next steps (need human approval):*"); foreach (var n in r.NextSteps) sb.AppendLine($"• {n}"); }
        if (r.StopReason is not null) sb.AppendLine($"_Stopped: {r.StopReason}_");
        return sb.ToString().TrimEnd();
    }

    public static string Ticket(Report r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Automated investigation ({r.Outcome}, confidence {r.Confidence}).");
        sb.AppendLine($"Root cause: {r.RootCause}");
        foreach (var f in r.Findings) sb.AppendLine($"- {f.Claim} [{string.Join(", ", f.Evidence)}]");
        if (r.NextSteps.Count > 0) sb.AppendLine("Next steps: " + string.Join("; ", r.NextSteps));
        return sb.ToString().TrimEnd();
    }
}

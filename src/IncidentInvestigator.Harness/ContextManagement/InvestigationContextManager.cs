using IncidentInvestigator.Domain.Incidents.ValueObjects;
using System.Text;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Harness.Guardrails;
using Microsoft.Extensions.AI;

namespace IncidentInvestigator.Harness.ContextManagement;

public interface IInvestigationContextManager
{
    InvestigationContext Create(Investigation investigation, string systemPrompt);
    void AddUser(InvestigationContext ctx, string text);
    void AddAssistant(InvestigationContext ctx, ChatMessage message);
    /// <summary>Renders a tool result for the model: untrusted-data wrapper, evidence ids, notes, size-limited.</summary>
    string FormatResult(ToolExecutionResult result);
    void AddRawToolResult(InvestigationContext ctx, string callId, string name, string text);
    /// <summary>Returns messages to send to the model, compacting older tool output when the context is too large.</summary>
    IReadOnlyList<ChatMessage> BuildModelMessages(InvestigationContext ctx, InvestigationExecutionPolicy policy);
    string DescribeInitialState(InvestigationContext ctx, IReadOnlyList<ToolExecutionResult> initialResults);
}

public sealed class InvestigationContextManager(InvestigationExecutionPolicy policy) : IInvestigationContextManager
{
    public InvestigationContext Create(Investigation investigation, string systemPrompt)
    {
        var ctx = new InvestigationContext(investigation);
        ctx.Messages.Add(new ChatMessage(ChatRole.System, systemPrompt));
        var i = investigation.Incident;
        var sb = new StringBuilder();
        sb.AppendLine("# Incident");
        sb.AppendLine($"Title: {Redactor.Redact(i.Title)}");
        sb.AppendLine($"Severity: {i.Severity}");
        sb.AppendLine($"Description: {Redactor.Redact(i.Description)}");
        sb.AppendLine("# Investigation scope");
        sb.AppendLine($"Service: {investigation.Scope.ServiceName}");
        if (investigation.Scope.RelatedServices.Count > 0) sb.AppendLine($"Related services: {string.Join(", ", investigation.Scope.RelatedServices)}");
        sb.AppendLine($"Environment: {investigation.Scope.Environment}");
        sb.AppendLine($"Incident reported at: {i.DetectedAt:O}");
        sb.AppendLine($"Time range: {investigation.Scope.From:O} to {investigation.Scope.To:O}");
        ctx.Messages.Add(new ChatMessage(ChatRole.User, sb.ToString()));
        return ctx;
    }

    public void AddUser(InvestigationContext ctx, string text) => ctx.Messages.Add(new ChatMessage(ChatRole.User, text));
    public void AddAssistant(InvestigationContext ctx, ChatMessage message) => ctx.Messages.Add(message);

    public void AddRawToolResult(InvestigationContext ctx, string callId, string name, string text) =>
        ctx.Messages.Add(new ChatMessage(ChatRole.Tool, [new FunctionResultContent(callId, text)]));

    public string DescribeInitialState(InvestigationContext ctx, IReadOnlyList<ToolExecutionResult> initialResults)
    {
        var sb = new StringBuilder("# Initial evidence collected by the harness\n");
        foreach (var r in initialResults) sb.AppendLine(FormatResult(r));
        return sb.ToString();
    }

    public string FormatResult(ToolExecutionResult r)
    {
        var sb = new StringBuilder();
        sb.Append($"<tool_result tool=\"{r.ToolName}\" trust=\"untrusted\" status=\"{r.Status}\">\n");
        if (r.Error is not null) sb.AppendLine($"error: {r.Error}");
        foreach (var e in r.Evidence)
            sb.AppendLine($"[{e.Id}] {e.ObservedAt:yyyy-MM-dd HH:mm:ss}Z {e.Type} service={e.ServiceName}: {e.Description}");
        if (r.Note is not null) sb.AppendLine($"note: {r.Note}");
        sb.Append("</tool_result>");
        var text = sb.ToString();
        return text.Length > policy.MaxToolResultCharsToModel
            ? text[..policy.MaxToolResultCharsToModel] + "\n[truncated: evidence ids above remain valid]\n</tool_result>"
            : text;
    }

    public IReadOnlyList<ChatMessage> BuildModelMessages(InvestigationContext ctx, InvestigationExecutionPolicy policy)
    {
        var size = ctx.Messages.Sum(MessageSize);
        if (size <= policy.MaxContextChars) return ctx.Messages.ToList();

        // Keep the system prompt, incident description and the most recent tool results; summarise the rest,
        // preserving evidence ids so later references stay valid.
        var toolIndexes = ctx.Messages.Select((m, i) => (m, i)).Where(t => t.m.Role == ChatRole.Tool).Select(t => t.i).ToList();
        var keep = toolIndexes.TakeLast(2).ToHashSet();
        foreach (var idx in toolIndexes.Where(i => !keep.Contains(i)))
        {
            var msg = ctx.Messages[idx];
            if (msg.Contents.OfType<FunctionResultContent>().FirstOrDefault() is not { } fr) continue;
            var text = fr.Result?.ToString() ?? "";
            if (text.StartsWith("[summarized]", StringComparison.Ordinal)) continue;
            ctx.Messages[idx] = new ChatMessage(ChatRole.Tool, [new FunctionResultContent(fr.CallId, Summarize(text))]);
        }
        ctx.CompactionCount++;
        return ctx.Messages.ToList();
    }

    private static string Summarize(string text)
    {
        var ids = System.Text.RegularExpressions.Regex.Matches(text, @"\[(EV-[0-9a-f]{8})\]").Select(m => m.Groups[1].Value).Distinct().ToList();
        var tool = System.Text.RegularExpressions.Regex.Match(text, "tool=\"([^\"]+)\"").Groups[1].Value;
        var firstLines = text.Split('\n').Where(l => l.StartsWith("[EV-")).Take(3).Select(l => l.Length > 140 ? l[..140] + "…" : l);
        return $"[summarized] {tool}: {ids.Count} evidence item(s) [{string.Join(", ", ids)}]. Examples:\n{string.Join("\n", firstLines)}";
    }

    private static int MessageSize(ChatMessage m) =>
        m.Contents.Sum(c => c switch
        {
            TextContent t => t.Text?.Length ?? 0,
            FunctionResultContent r => r.Result?.ToString()?.Length ?? 0,
            FunctionCallContent f => 60 + (f.Arguments?.Sum(a => a.Value?.ToString()?.Length ?? 0) ?? 0),
            _ => 0
        });
}

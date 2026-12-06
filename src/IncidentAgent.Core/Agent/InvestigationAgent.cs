using System.Text.Json;
using System.Text.Json.Nodes;
using IncidentAgent.Harness;
using IncidentAgent.Llm;
using IncidentAgent.Tools;

namespace IncidentAgent.Agent;

public sealed record AgentOptions(int MaxSteps = 20, int MaxTokens = 200_000, int MaxRepeatedCalls = 3, int MaxReportRetries = 2,
    double? MaxCostUsd = null, double InputPricePerMTok = 3, double OutputPricePerMTok = 15);

public sealed class InvestigationAgent(
    ILlmClient llm, ToolRegistry tools, Scratchpad pad, AgentOptions? options = null,
    TraceWriter? trace = null, Action<string>? progress = null)
{
    private readonly AgentOptions _o = options ?? new();
    private readonly ContextCompactor _compactor = new();
    public const string SubmitTool = "submit_report";

    private static readonly ToolDefinition SubmitDef = new(SubmitTool,
        "Submit the final report. Call exactly once when done.",
        Schema.Obj(new()
        {
            ["outcome"] = Schema.Str("concluded | inconclusive"),
            ["root_cause"] = Schema.Str("one-sentence root cause"),
            ["confidence"] = Schema.Str("high | medium | low"),
            ["summary"] = Schema.Str("short explanation"),
            ["timeline"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
            ["findings"] = new JsonObject
            {
                ["type"] = "array",
                ["items"] = Schema.Obj(new()
                {
                    ["claim"] = Schema.Str("a factual claim"),
                    ["evidence"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = "evidence IDs like E3" },
                }, "claim", "evidence"),
            },
            ["next_steps"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" } },
        }, "outcome", "root_cause", "confidence", "summary", "findings"));

    public async Task<Report> InvestigateAsync(string incidentId, CancellationToken ct = default)
    {
        trace?.Write("start", new { incident = incidentId });
        var report = await RunAsync(incidentId, ct);
        trace?.Write("end", new { outcome = report.Outcome, report.Steps, report.Tokens, report.CostUsd });
        return report;
    }

    private async Task<Report> RunAsync(string incidentId, CancellationToken ct)
    {
        var budget = new BudgetTracker(_o.MaxSteps, _o.MaxTokens, _o.MaxCostUsd, _o.InputPricePerMTok, _o.OutputPricePerMTok);
        var messages = new List<Message> { new("user", [new TextBlock($"Investigate incident {incidentId}. Start with get_alert.")]) };
        var defs = tools.Definitions.Append(SubmitDef).ToList();
        var callCounts = new Dictionary<string, int>();
        var retries = 0;

        while (true)
        {
            if (budget.Exceeded is { } why) return Stop(why);
            ct.ThrowIfCancellationRequested();

            messages = _compactor.Compact(messages);
            var resp = await llm.CompleteAsync(SystemPrompt.Build(incidentId, pad), messages, defs, ct);
            budget.RecordStep(resp.InputTokens, resp.OutputTokens);
            trace?.Write("model", new { step = budget.Steps, resp.StopReason, resp.InputTokens, resp.OutputTokens, text = resp.Content.OfType<TextBlock>().Select(t => t.Text) });
            messages.Add(new Message("assistant", resp.Content));

            var uses = resp.Content.OfType<ToolUseBlock>().ToList();
            if (uses.Count == 0)
            {
                // Model stopped without a report: nudge once, then give up.
                if (++retries > _o.MaxReportRetries) return Stop("model ended without submitting a report");
                messages.Add(new Message("user", [new TextBlock("Call submit_report to finish (use outcome=inconclusive if unsure).")]));
                continue;
            }

            var results = new List<Block>();
            foreach (var use in uses)
            {
                var key = use.Name + use.Input.GetRawText();
                callCounts[key] = callCounts.GetValueOrDefault(key) + 1;
                if (callCounts[key] >= _o.MaxRepeatedCalls) return Stop($"stuck: '{use.Name}' repeated {callCounts[key]} times with identical input");

                if (use.Name == SubmitTool)
                {
                    var report = ParseReport(use.Input, budget);
                    var errors = report is null ? ["Malformed report."] : EvidenceValidator.Validate(report, tools.IsKnownEvidence);
                    trace?.Write("submit", new { errors });
                    if (errors.Count == 0) return report! with { CostUsd = budget.Cost };
                    if (++retries > _o.MaxReportRetries)
                        return Stop("report failed evidence validation: " + string.Join("; ", errors));
                    results.Add(new ToolResultBlock(use.Id, "Report rejected:\n- " + string.Join("\n- ", errors) + "\nFix and call submit_report again.", true));
                    continue;
                }

                progress?.Invoke($"[{budget.Steps}] {use.Name} {use.Input.GetRawText()}");
                var r = await tools.ExecuteAsync(use.Name, use.Input, ct);
                trace?.Write("tool", new { use.Name, input = use.Input, r.EvidenceId, r.IsError, chars = r.Content.Length });
                var content = r.EvidenceId is null ? r.Content : $"[{r.EvidenceId}]\n{r.Content}";
                results.Add(new ToolResultBlock(use.Id, content, r.IsError));
            }
            messages.Add(new Message("user", results));
        }

        Report Stop(string reason)
        {
            trace?.Write("stop", new { reason });
            return Report.Inconclusive(reason, budget.Steps, budget.Tokens, "Scratchpad at stop:\n" + pad.Render()) with { CostUsd = budget.Cost };
        }
    }

    private static Report? ParseReport(JsonElement e, BudgetTracker b)
    {
        try
        {
            string[] Arr(string k) => e.TryGetProperty(k, out var a) && a.ValueKind == JsonValueKind.Array
                ? a.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : [];
            var findings = e.TryGetProperty("findings", out var fa) && fa.ValueKind == JsonValueKind.Array
                ? fa.EnumerateArray().Select(f => new Finding(f.S("claim") ?? "",
                    f.TryGetProperty("evidence", out var ev) && ev.ValueKind == JsonValueKind.Array
                        ? ev.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : [])).ToList()
                : [];
            return new Report(e.S("outcome") ?? "concluded", e.S("root_cause") ?? "", e.S("confidence") ?? "low",
                e.S("summary") ?? "", Arr("timeline"), findings, Arr("next_steps"), b.Steps, b.Tokens);
        }
        catch (Exception) { return null; }
    }
}

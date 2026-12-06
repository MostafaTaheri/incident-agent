using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Domain.ToolAudits.Enums;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Reports;
using System.Diagnostics;
using System.Text.Json;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Harness.ContextManagement;
using IncidentInvestigator.Harness.Guardrails;
using IncidentInvestigator.Harness.Observability;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace IncidentInvestigator.Harness.Orchestration;

/// <summary>
/// Drives one investigation: harness-collected initial evidence, then a bounded model loop in which every
/// tool call passes through <see cref="IToolExecutor"/>. The harness, not the model, decides when to stop.
/// Whatever happens, collected evidence is kept and a (possibly partial) report is persisted.
/// </summary>
public sealed class InvestigationOrchestrator(
    IChatClient chat,
    IToolRegistry registry,
    IToolExecutor executor,
    IInvestigationContextManager contextManager,
    IInvestigatorUnitOfWork unitOfWork,
    IEvidenceCorrelator correlator,
    IHypothesisConfidenceEvaluator confidenceEvaluator,
    IEvidenceValidator validator,
    IIncidentReportGenerator reportGenerator,
    PromptCatalog prompts,
    InvestigationExecutionPolicy policy,
    TimeProvider time,
    ILogger<InvestigationOrchestrator> logger) : IInvestigationOrchestrator
{
    private const int MaxCallsPerIteration = 5;

    private sealed class RunState
    {
        public required Investigation Investigation { get; init; }
        public required InvestigationContext Context { get; init; }
        public required ExecutionBudget Budget { get; init; }
        public List<string> EmptySources { get; } = [];
        public int Rejected;
        public int Nudges;
        public bool ConclusionRejectedOnce;
        public InvestigationStatus? Forced;
        public string? Reason;
    }

    public async Task RunAsync(InvestigationId id, CancellationToken cancellationToken)
    {
        var investigation = await unitOfWork.Investigations.GetAsync(id, CancellationToken.None);
        if (investigation is null || investigation.IsTerminal) return;

        using var activity = HarnessTelemetry.ActivitySource.StartActivity("investigation.run");
        activity?.SetTag("investigation.id", id.ToString());
        activity?.SetTag("prompts.version", prompts.VersionTag);

        var budget = new ExecutionBudget(policy, time);
        var ctx = contextManager.Create(investigation, prompts.Get(PromptCatalog.SystemPrompt).Text);
        var state = new RunState { Investigation = investigation, Context = ctx, Budget = budget };

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(policy.InvestigationTimeout);

        try
        {
            await RunCoreAsync(state, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            state.Forced = InvestigationStatus.Cancelled; state.Reason = "Cancelled by request.";
        }
        catch (OperationCanceledException)
        {
            state.Forced = InvestigationStatus.BudgetExceeded; state.Reason = $"Investigation timeout ({policy.InvestigationTimeout.TotalSeconds:0}s).";
            HarnessTelemetry.BudgetViolations.Add(1, new KeyValuePair<string, object?>("kind", "Timeout"));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Investigation {Id} failed", id);
            state.Forced = InvestigationStatus.Failed; state.Reason = $"Unhandled error: {ex.GetType().Name}";
        }

        await FinalizeAsync(state, activity);
    }

    // ------------------------------------------------------------------------------------------------

    private async Task RunCoreAsync(RunState s, CancellationToken ct)
    {
        var inv = s.Investigation;
        await TransitionAsync(inv, InvestigationStatus.CollectingEvidence, null);

        var execCtx = (string callId) => new ToolExecutionContext(inv.Id, inv.Scope, policy, s.Budget, callId);

        // 1. Initial evidence, collected by the harness without the model.
        var initial = new List<ToolExecutionResult>();
        var initialTasks = policy.InitialEvidenceTools
            .Where(n => registry.TryGet(n, out _))
            .Select(async name =>
            {
                registry.TryGet(name, out var tool);
                var args = FillScopeDefaults(tool.Definition, new ToolArguments(), inv.Scope);
                return await executor.ExecuteAsync(execCtx("init-" + name), name, args, ct);
            }).ToList();
        foreach (var r in await Task.WhenAll(initialTasks))
        {
            initial.Add(r);
            foreach (var e in r.Evidence) s.Context.TryAddEvidencePublic(e);
            if (r.Status == ToolExecutionStatus.Succeeded && r.Evidence.Count == 0) s.EmptySources.Add(r.ToolName);
            if (r.Status == ToolExecutionStatus.Rejected) s.Rejected++;
        }
        contextManager.AddUser(s.Context, contextManager.DescribeInitialState(s.Context, initial));
        contextManager.AddUser(s.Context, prompts.Get(PromptCatalog.HypothesisGeneration).Text);

        var options = new ChatOptions { Tools = AgentFunctions.Build(registry.All), ToolMode = ChatToolMode.Auto, Temperature = 0.2f };

        // 2. Bounded reasoning loop.
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (s.Context.Conclusion is not null) return;
            if (s.Budget.Check() != BudgetViolation.None) { MarkBudget(s); return; }
            if (!s.Budget.TryStartIteration() || !s.Budget.TryReserveModelRequest()) { MarkBudget(s); return; }

            await TransitionAsync(inv, InvestigationStatus.Analyzing, null);
            var response = await CallModelAsync(s, options, ct);
            foreach (var m in response.Messages) contextManager.AddAssistant(s.Context, m);

            var calls = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().ToList();
            if (calls.Count == 0)
            {
                if (s.Nudges++ == 0)
                {
                    contextManager.AddUser(s.Context, "You did not call a function. Call an evidence tool, record_hypothesis, or conclude_investigation.");
                    continue;
                }
                s.Reason = "The model stopped without concluding."; return;
            }

            await TransitionAsync(inv, InvestigationStatus.CollectingEvidence, null);
            var executedTool = await HandleCallsAsync(s, calls, execCtx, ct);
            if (s.Context.Conclusion is not null) return;
            if (s.Budget.Violation != BudgetViolation.None) { MarkBudget(s); return; }
            if (executedTool) contextManager.AddUser(s.Context, prompts.Get(PromptCatalog.EvidenceAnalysis).Text);
        }
    }

    private async Task<ChatResponse> CallModelAsync(RunState s, ChatOptions options, CancellationToken ct)
    {
        using var activity = HarnessTelemetry.ActivitySource.StartActivity("model.request");
        var started = time.GetTimestamp();
        var messages = contextManager.BuildModelMessages(s.Context, policy);
        var response = await chat.GetResponseAsync(messages, options, ct);
        var elapsed = time.GetElapsedTime(started);
        var input = response.Usage?.InputTokenCount ?? EstimateTokens(messages);
        var output = response.Usage?.OutputTokenCount ?? EstimateTokens(response.Messages);
        s.Budget.RecordUsage(input, output);
        HarnessTelemetry.ModelLatency.Record(elapsed.TotalMilliseconds);
        HarnessTelemetry.ModelTokens.Add(input, new KeyValuePair<string, object?>("direction", "input"));
        HarnessTelemetry.ModelTokens.Add(output, new KeyValuePair<string, object?>("direction", "output"));
        activity?.SetTag("model.input_tokens", input);
        activity?.SetTag("model.output_tokens", output);
        return response;
    }

    private static long EstimateTokens(IEnumerable<ChatMessage> messages) =>
        messages.Sum(m => (long)(m.Text?.Length ?? 0) / 4 + 4);

    /// <summary>Executes the model's calls. Every call gets a result message. Returns true if an evidence tool ran.</summary>
    private async Task<bool> HandleCallsAsync(RunState s, List<FunctionCallContent> calls,
        Func<string, ToolExecutionContext> execCtx, CancellationToken ct)
    {
        var inv = s.Investigation;
        var results = new string[calls.Count];
        var tasks = new List<Task>();
        var ranTool = false;

        // Pseudo-tools are handled synchronously in order; evidence tools run concurrently via the executor.
        for (var i = 0; i < calls.Count; i++)
        {
            var call = calls[i];
            var index = i;
            if (index >= MaxCallsPerIteration)
            {
                results[index] = $"Skipped: at most {MaxCallsPerIteration} calls per step. Re-issue this call next step if needed.";
                continue;
            }
            var args = ToolArguments.From(call.Arguments);
            if (call.Name == AgentFunctions.RecordHypothesis) results[index] = await RecordHypothesisAsync(s, args, ct);
            else if (call.Name == AgentFunctions.Conclude) results[index] = ConcludeAsync(s, call.Arguments);
            else
            {
                ranTool = true;
                tasks.Add(Task.Run(async () =>
                {
                    ToolArguments filled = args;
                    if (registry.TryGet(call.Name, out var tool)) filled = FillScopeDefaults(tool.Definition, args, inv.Scope);
                    var result = await executor.ExecuteAsync(execCtx(call.CallId), call.Name, filled, ct);
                    if (result.Status == ToolExecutionStatus.Rejected) Interlocked.Increment(ref s.Rejected);
                    lock (s.Context)
                    {
                        // The result message is added below in call order; register evidence now.
                        foreach (var e in result.Evidence) s.Context.TryAddEvidencePublic(e);
                        s.Context.AddExecutedPublic(new ExecutedToolCall(result.ToolName, filled.Canonical(), result.Status, result.Evidence.Select(e => e.Id).ToList()));
                    }
                    results[index] = contextManager.FormatResult(result);
                }, ct));
            }
        }
        await Task.WhenAll(tasks);

        for (var i = 0; i < calls.Count; i++)
            contextManager.AddRawToolResult(s.Context, calls[i].CallId, calls[i].Name, results[i] ?? "No result.");
        return ranTool;
    }

    // ---- pseudo tools --------------------------------------------------------------------------------

    private async Task<string> RecordHypothesisAsync(RunState s, ToolArguments args, CancellationToken ct)
    {
        var ctx = s.Context;
        var description = Redactor.Redact(args.GetString("description"))?.Trim();
        if (string.IsNullOrWhiteSpace(description)) return "Rejected: description is required.";

        var supporting = ParseIds(args.Raw("supporting_evidence_ids"));
        var contradicting = ParseIds(args.Raw("contradicting_evidence_ids"));
        var known = ctx.Evidence;
        var invalid = validator.ValidateReferences(ctx.InvestigationId, supporting.Concat(contradicting), known).Issues;
        var invalidIds = invalid.Select(i => i.Reference).ToHashSet(StringComparer.OrdinalIgnoreCase);
        supporting = supporting.Where(i => !invalidIds.Contains(i)).ToList();
        contradicting = contradicting.Where(i => !invalidIds.Contains(i)).ToList();

        var notes = new List<string>();
        if (invalidIds.Count > 0) notes.Add($"Dropped unknown evidence ids: {string.Join(", ", invalidIds)}. Cite only ids shown in tool results.");

        var hypothesis = (args.GetString("hypothesis_id") is { } hid ? ctx.FindHypothesis(hid) : null) ?? ctx.FindHypothesis(description);
        if (hypothesis is null)
        {
            hypothesis = new Hypothesis(new HypothesisId(ctx.NextHypothesisId()), ctx.InvestigationId, description);
            ctx.AddHypothesisPublic(hypothesis);
        }
        else hypothesis.Revise(description);

        foreach (var e in supporting) hypothesis.AddSupporting(new EvidenceId(CanonicalId(known, e)));
        foreach (var e in contradicting) hypothesis.AddContradicting(new EvidenceId(CanonicalId(known, e)));
        foreach (var m in ParseIds(args.Raw("missing_evidence"))) hypothesis.AddMissingEvidence(Redactor.Redact(m));

        var requested = (args.GetString("status") ?? "proposed").Trim().ToLowerInvariant() switch
        {
            "investigating" => HypothesisStatus.Investigating,
            "supported" => HypothesisStatus.Supported,
            "refuted" => HypothesisStatus.Refuted,
            "inconclusive" => HypothesisStatus.Inconclusive,
            _ => HypothesisStatus.Proposed
        };
        if (requested == HypothesisStatus.Supported && hypothesis.SupportingEvidenceIds.Count == 0)
        {
            requested = HypothesisStatus.Investigating;
            notes.Add("Status downgraded to investigating: a hypothesis cannot be supported without cited evidence.");
        }
        hypothesis.SetStatus(requested);

        var assessment = AssessAll(s).GetValueOrDefault(hypothesis.Id);
        if (assessment is not null) hypothesis.SetConfidence(assessment.Level);
        await Task.CompletedTask;
        return $"Recorded {hypothesis.Id} ({hypothesis.Status}, confidence {hypothesis.ConfidenceLevel}). {string.Join(" ", notes)}".Trim();
    }

    private string ConcludeAsync(RunState s, IDictionary<string, object?>? raw)
    {
        var args = ToolArguments.From(raw);
        var ctx = s.Context;
        if (ctx.Hypotheses.Count < 2 && !s.ConclusionRejectedOnce)
        {
            s.ConclusionRejectedOnce = true;
            return "Not accepted yet: record at least two competing hypotheses (record_hypothesis) before concluding. If only one explanation is plausible, record the strongest alternative and why it is unlikely.";
        }
        var summary = Redactor.Redact(args.GetString("summary")) ?? "";
        var cited = ParseIds(args.Raw("summary_evidence_ids"));
        var claimIssues = validator.ValidateClaim(ctx.InvestigationId, summary, cited, ctx.Evidence).Issues;

        var recs = new List<ReportRecommendationInput>();
        if (args.Raw("recommendations") is { ValueKind: JsonValueKind.Array } arr)
            foreach (var item in arr.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object))
            {
                var action = item.TryGetProperty("action", out var a) ? a.GetString() : null;
                if (string.IsNullOrWhiteSpace(action)) continue;
                var kind = item.TryGetProperty("kind", out var k) ? k.GetString() ?? "verification" : "verification";
                var ids = item.TryGetProperty("evidence_ids", out var e) ? ParseIds(e) : [];
                recs.Add(new ReportRecommendationInput(action!, kind, ids));
            }
        ctx.Conclusion = new ConclusionRecord(args.GetString("outcome") ?? "inconclusive", summary, cited, recs);
        ctx.ClaimIssues.AddRange(claimIssues);
        return "Investigation concluded.";
    }

    private IReadOnlyDictionary<HypothesisId, ConfidenceAssessment> AssessAll(RunState s)
    {
        var ctx = s.Context;
        var evidence = ctx.Evidence;
        var correlation = correlator.Correlate(ctx.Scope, s.Investigation.Incident.DetectedAt, evidence, s.EmptySources);
        var now = time.GetUtcNow();
        return ctx.Hypotheses.ToDictionary(h => h.Id, h => confidenceEvaluator.Evaluate(h, ctx.Hypotheses, evidence, correlation, now));
    }

    private static string CanonicalId(IReadOnlyList<Domain.Evidence.Evidence> known, string id) =>
        known.FirstOrDefault(k => string.Equals(k.Id.Value, id, StringComparison.OrdinalIgnoreCase))?.Id.Value ?? id;

    private static List<string> ParseIds(JsonElement? el)
    {
        if (el is null) return [];
        var v = el.Value;
        if (v.ValueKind == JsonValueKind.Array)
            return v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : x.ToString()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();
        if (v.ValueKind == JsonValueKind.String)
            return v.GetString()!.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        return [];
    }

    private static ToolArguments FillScopeDefaults(ToolDefinition def, ToolArguments args, InvestigationScope scope)
    {
        var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in args.Names) d[n] = args.Raw(n);
        bool Has(string n) => def.Parameters.Any(p => p.Name == n);
        if (Has("service") && !args.Has("service")) d["service"] = scope.ServiceName;
        if (Has("from") && !args.Has("from") && Has("to") && !args.Has("to"))
        { d["from"] = scope.From.ToString("O"); d["to"] = scope.To.ToString("O"); }
        return ToolArguments.From(d);
    }

    // ---- completion ----------------------------------------------------------------------------------

    private void MarkBudget(RunState s)
    {
        s.Forced = InvestigationStatus.BudgetExceeded;
        s.Reason = $"Budget exceeded: {s.Budget.Violation}.";
    }

    private async Task TransitionAsync(Investigation inv, InvestigationStatus next, string? reason)
    {
        if (inv.Status == next || inv.IsTerminal) return;
        if (!inv.CanTransitionTo(next)) return;
        inv.TransitionTo(next, time.GetUtcNow(), reason);
        await unitOfWork.Investigations.UpdateAsync(inv, CancellationToken.None);
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
    }

    private async Task FinalizeAsync(RunState s, Activity? activity)
    {
        var inv = s.Investigation;
        var ctx = s.Context;
        var ct = CancellationToken.None;
        try
        {
            if (inv.Status is InvestigationStatus.Pending) inv.TransitionTo(InvestigationStatus.CollectingEvidence, time.GetUtcNow());
            await TransitionAsync(inv, InvestigationStatus.GeneratingReport, null);

            // Final analysis: validate hypotheses, assess confidence.
            var evidence = (await unitOfWork.Evidence.ListAsync(inv.Id, ct)).ToList();
            var correlation = correlator.Correlate(ctx.Scope, inv.Incident.DetectedAt, evidence, s.EmptySources);
            var issues = new List<ValidationIssue>(ctx.ClaimIssues);
            var now = time.GetUtcNow();
            foreach (var h in ctx.Hypotheses)
            {
                var v = validator.ValidateHypothesis(h, evidence);
                issues.AddRange(v.Issues);
                if (h.Status == HypothesisStatus.Supported && v.Issues.Any(i => i.Kind == ValidationIssueKind.UnsupportedConclusion))
                    h.SetStatus(HypothesisStatus.Inconclusive);
            }
            var confidence = new Dictionary<HypothesisId, ConfidenceAssessment>();
            foreach (var h in ctx.Hypotheses)
            {
                var a = confidenceEvaluator.Evaluate(h, ctx.Hypotheses, evidence, correlation, now);
                h.SetConfidence(a.Level);
                confidence[h.Id] = a;
            }
            await unitOfWork.Hypotheses.SaveAllAsync(inv.Id, ctx.Hypotheses.ToList(), ct);

            var hasSupported = ctx.Hypotheses.Any(h => h.Status == HypothesisStatus.Supported);
            var final = s.Forced ?? (hasSupported && ctx.Conclusion is not null && ctx.Conclusion.Outcome != "inconclusive"
                ? InvestigationStatus.Completed : InvestigationStatus.Inconclusive);
            var reason = s.Reason ?? (final == InvestigationStatus.Inconclusive ? "No hypothesis was supported by sufficient evidence." : null);

            inv.UpdateStatistics(new InvestigationStatistics
            {
                Iterations = s.Budget.Iterations, ModelRequests = s.Budget.ModelRequests, ToolCalls = s.Budget.ToolCalls,
                RejectedToolCalls = s.Rejected, InputTokens = s.Budget.InputTokens, OutputTokens = s.Budget.OutputTokens,
                EstimatedCostUsd = s.Budget.EstimatedCostUsd, Duration = s.Budget.Elapsed
            });
            if (inv.CanTransitionTo(final)) inv.TransitionTo(final, now, reason); else inv.TransitionTo(InvestigationStatus.Failed, now, reason);

            var report = reportGenerator.Generate(new ReportInput(inv, evidence, ctx.Hypotheses.ToList(), correlation, confidence,
                ctx.Conclusion?.Summary, ctx.Conclusion?.Recommendations ?? [], issues, IsPartial: final != InvestigationStatus.Completed), now);
            await unitOfWork.Reports.SaveAsync(report.Report, report.Markdown, ct);
            await unitOfWork.Investigations.UpdateAsync(inv, ct);
            // Hypotheses, report and final state are persisted together.
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to finalize investigation {Id}", inv.Id);
            try
            {
                if (!inv.IsTerminal && inv.CanTransitionTo(InvestigationStatus.Failed)) inv.TransitionTo(InvestigationStatus.Failed, time.GetUtcNow(), "Finalization failed.");
                await unitOfWork.Investigations.UpdateAsync(inv, ct);
                await unitOfWork.SaveChangesAsync(ct);
            }
            catch (Exception inner) { logger.LogError(inner, "Could not persist failed state for {Id}", inv.Id); }
        }

        HarnessTelemetry.InvestigationDuration.Record(s.Budget.Elapsed.TotalSeconds);
        HarnessTelemetry.InvestigationsCompleted.Add(1, new KeyValuePair<string, object?>("status", inv.Status.ToString()));
        activity?.SetTag("investigation.status", inv.Status.ToString());
    }
}

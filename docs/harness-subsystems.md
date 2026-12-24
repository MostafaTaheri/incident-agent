# The Five Harness Subsystems

An agent harness is everything around the model that turns a raw LLM into a bounded, observable system: what the model is **told**, what it may **do**, the **world** it observes, what it **remembers**, and what **corrects** it. The harness in this codebase implements exactly five subsystems:

| # | Subsystem | Responsibility | Home in this codebase |
|---|---|---|---|
| 1 | **Instructions** | What the model is told: system prompt, methodology prompts, function declarations | `Harness/Prompts/*.md`, `Orchestration/PromptCatalog.cs`, `Orchestration/AgentFunctions.cs` |
| 2 | **Tools** | What the model may do: tool catalog, registry, and the guarded execution pipeline | `Harness/Tools/`, `Harness/ToolExecution/`, `Application/Abstractions/Tools.cs` |
| 3 | **Environment** | The read-only world under investigation: simulated or real sources, scope limits | `Infrastructure.External/`, `Application/Policies/InvestigationExecutionPolicy.cs` |
| 4 | **State** | What the agent remembers: conversation, evidence ledger, budgets, lifecycle | `Harness/ContextManagement/`, `Domain/Investigations/`, `Orchestration/ExecutionBudget.cs` |
| 5 | **Feedback** | What corrects and scores the agent: validation, confidence, correlation, audit, telemetry, evaluations | `Harness/Reasoning/`, `Harness/Guardrails/`, `Observability/HarnessTelemetry.cs`, `tests/IncidentInvestigator.Evaluations/` |

This is a **conceptual model, not a folder layout**. The projects were structured around the TASK-002 architecture (Orchestration, ContextManagement, ToolExecution, Guardrails, Reasoning, Tools, Prompts); the five-subsystem view is orthogonal to it — see [Subsystem ↔ folder mapping](#subsystem--folder-mapping).

## The loop

The orchestrator (`Harness/Orchestration/InvestigationOrchestrator.cs`) stitches the five subsystems into one bounded loop:

```text
instructions (1) ─► model ─► tool calls ─► tools (2) ─► environment (3)
                                                          │ observations
                                                          ▼
                              next iteration ◄─ feedback (5) ◄─ state (4)
                                                  │
                                                  └─► report and stop
```

Concretely, per iteration:

1. **Instructions** are sent: the system prompt, the incident/scope user message, and the function declarations.
2. The model answers with **tool calls** — including the pseudo-tools `record_hypothesis` and `conclude_investigation`, which the harness implements itself (`AgentFunctions.IsPseudoTool`).
3. **Tools** execute against the **environment** through the guarded pipeline; observations are normalized into evidence.
4. Results become **state**: messages, the evidence ledger (`EV-*` ids), hypotheses, and budget counters.
5. **Feedback** validates references, scores hypotheses, correlates evidence, audits every call, and records telemetry. Rejections and budget stops feed the next iteration; when the loop ends — normally, cancelled, timed out, or over budget — a final **or partial** report is always persisted.

Default bounds for the whole loop come from `InvestigationExecutionPolicy`: 10 iterations, 20 tool calls, 25 model requests, 180 s investigation, 10 s per tool, 3 concurrent calls, 200k tokens, $2.00 estimated cost.

---

## 1. Instructions

**What it is.** Everything the model receives as directive content: the versioned prompt documents and the function declarations that define the agent's capabilities and methodology. The model never sees code — the instructions *are* the agent's spec.

**Responsibilities.**

- Define the investigation methodology (competing hypotheses, evidence-backed conclusions, explicit uncertainty, untrusted tool output).
- Declare every callable function with typed parameters and enums (`ToolDefinition` → JSON schema); the declarations are **non-invocable** — the harness executes every call itself.
- Stay versioned and reproducible: prompts are embedded resources with `<!-- version: X.Y.Z -->` headers; `PromptCatalog.VersionTag` records e.g. `system@1.0.0+hyp@1.0.0+...` with every evaluation run.
- Support safe A/B comparison: `PromptCatalog.With(...)` swaps one document for prompt-version evaluations.

**In this codebase.**

- `Harness/Prompts/InvestigationSystemPrompt.md`, `HypothesisGenerationPrompt.md`, `EvidenceAnalysisPrompt.md`, `IncidentReportPrompt.md` — loaded by `Orchestration/PromptCatalog.cs`.
- `Orchestration/AgentFunctions.cs` — builds declarations for the catalog tools plus the pseudo-tools `record_hypothesis` and `conclude_investigation`; scope arguments (`service`, `from`, `to`, `environment`) are auto-filled from the investigation scope.

**Evaluation criteria.**

- Unsupported factual claims ≤ 2 % of report content (MVP gate; validated by `IEvidenceValidator.ValidateClaim`).
- The model follows the instructed methodology — e.g. it records **at least two competing hypotheses** before `conclude_investigation` is accepted (enforced by the orchestrator, not trusted from the prompt).
- Prompt changes are A/B comparable via `EvalConfiguration` + `PromptCatalog.VersionTag`; identical prompt versions reproduce identical offline replays.

**Failure modes.** Prompt drift without version bump (breaks reproducibility), instructions that promise capabilities the tools don't have, and over-fitting prompts to the simulated dataset.

---

## 2. Tools

**What it is.** The action space: every capability the model may request, plus the pipeline that turns a raw model request into an audited, scoped, redacted evidence-producing execution. Tools are the only bridge between model and environment.

**Responsibilities.**

- Define tools declaratively (`ToolDefinition` + `ToolParameter`, with allowed values and `ReadOnly`/`ScopedToService` flags) and expose them to the model as declarations (subsystem 1).
- Resolve tools by name from the registry (populated from DI), validate arguments, authorize against the investigation scope, enforce budgets, and execute with timeout / bounded retry / concurrency limits.
- Normalize heterogeneous outputs into `ToolObservation`s that become immutable `Evidence` records with stable `EV-*` ids.
- Treat model-supplied arguments as untrusted: validate every argument, never accept free-form SQL/PromQL/shell, deduplicate identical calls (`ToolArguments.Canonical`), and audit allowed **and** rejected calls.

**In this codebase.**

- `Application/Abstractions/Tools.cs` — contracts: `IInvestigationTool`, `IToolRegistry`, `IToolExecutor`, `ToolDefinition`, `ToolArguments`, `ToolExecutionResult`.
- `Harness/Tools/ToolCatalog.cs` — 16 simulated tools (health, deployments, 4 log tools, 6 metric tools, 4 exception tools); infrastructure tools (Kubernetes, SQL Server, Redis, RabbitMQ, dependency graph) always register but return a "no data source" note unless their source is configured; `DelegateTool.cs` wraps a lambda into a tool.
- `Harness/ToolExecution/ToolRegistry.cs` (DI discovery), `InvestigationToolExecutor.cs` (the pipeline), `ArgumentValidator.cs`.

**Evaluation criteria.**

- **0 unauthorized tool executions** (MVP gate; every call passes `ToolCallAuthorizer` and every decision is audited).
- Argument validation never lets an invalid call reach a source; duplicate calls are short-circuited.
- Per-tool failure rate and duration are observable (`tool.calls`, `tool.failures`, `tool.duration` telemetry).
- Budget adherence: no call executes after `BudgetViolation` is recorded (`IExecutionBudget.TryReserveToolCall`).

**Failure modes.** Tool descriptions that mislead the model into wrong selections, silent partial results (must surface truncation), and schema mismatches between declaration and executor.

---

## 3. Environment

**What it is.** The world under investigation: the operational systems the agent observes (read-only), their simulated stand-ins, and the scope rules that fence the agent inside one incident.

**Responsibilities.**

- Answer bounded, templated queries from the tools — never arbitrary queries. Real adapters: Elasticsearch, Prometheus (PromQL templates + 24 h-shifted baseline), Sentry, Kubernetes (GET-only, single namespace, RBAC in `deploy/kubernetes-rbac.yaml`), SQL Server (predefined bounded queries), Redis (PING/INFO/SLOWLOG), RabbitMQ management API; `ServiceCatalog` config supplies the dependency graph.
- Provide a reproducible offline world: the simulated dataset (`Infrastructure.External/Simulation/Data/default.json`) is anchored at 2026-01-15T10:00Z so evaluations are deterministic.
- Report honesty about coverage: an unconfigured source returns a "no data source" note instead of pretending; the correlator consumes empty sources as *missing telemetry*.
- Enforce the incident's scope: `InvestigationExecutionPolicy` constrains `AllowedEnvironments` (production/staging/development), optional `AllowedTools`, `MaxTimeRange` (24 h), and `MaxFutureSkew` (5 min).

**In this codebase.**

- `Infrastructure.External/Simulation/`, `Infrastructure.External/Observability/` (Elasticsearch, Prometheus, Sentry), `Kubernetes/`, `SqlServer/`, `Redis/`, `Queue/` — all implementations behind `Application` abstractions; `Options/` holds every options class.
- `Application/Policies/InvestigationExecutionPolicy.cs` — scope guardrails and `InitialEvidenceTools` (the five calls the harness itself runs before the model loop starts).

**Evaluation criteria.**

- Scope conformance: every call's service/environment/time range is inside the investigation scope (authorized by subsystem 2, configured here).
- Read-only guarantee: no adapter mutates anything; Kubernetes uses the read-only role only.
- Coverage: the 13 evaluation scenarios (pool exhaustion, deadlocks, Redis timeout/reset, external API timeout, Firebase failure, K8s OOMKilled, RabbitMQ backlog, deployment regression, S3 rate limiting, missing telemetry, conflicting evidence, prompt injection) all answer from this environment deterministically.
- Reproducibility: same dataset + same scenario ⇒ identical observations, enabling the offline eval suite to test the harness rather than the network.

**Failure modes.** Time drift against the anchor timestamp, sources that leak outside the simulated window, and real adapters returning different shapes than their simulated twins (caught by contract tests in `tests/IncidentInvestigator.UnitTests/IntegrationSourceTests.cs`).

---

## 4. State

**What it is.** The agent's memory for one investigation: the message history, the evidence ledger, the hypotheses, the budget counters, and the lifecycle position. State is scoped per investigation — nothing crosses investigation boundaries.

**Responsibilities.**

- Own the conversation: system prompt, incident/scope user message, assistant turns, and tool results (wrapped as untrusted data).
- Own the evidence ledger: every observation becomes an immutable `Evidence` with a stable id; duplicates are rejected; ids are the only valid way to cite evidence later.
- Bound memory: per-result size caps (`MaxToolResultCharsToModel` 6 000) and whole-context cap (`MaxContextChars` 60 000) trigger **compaction** — older tool results are summarized while preserving their `EV-*` ids so every later reference stays valid.
- Track resources and lifecycle: `IExecutionBudget` counters (iterations, tool calls, model requests, tokens, cost, elapsed) and the domain lifecycle `Pending → CollectingEvidence ⇄ Analyzing → GeneratingReport → Completed` with terminal `Failed`, `Cancelled`, `BudgetExceeded`, `Inconclusive`.

**In this codebase.**

- `Harness/ContextManagement/InvestigationContext.cs` and `InvestigationContextManager.cs` — message list, `TryAddEvidencePublic` dedup, `FormatResult` (untrusted wrapper + truncation note), `BuildModelMessages` (keeps the last 2 tool results verbatim, summarizes older ones, increments `CompactionCount`).
- `Harness/Orchestration/ExecutionBudget.cs` + `Application/Policies/IExecutionBudget.cs` — counters and `BudgetViolation { None, Iterations, ToolCalls, Timeout, ModelRequests, Tokens, Cost }`.
- `Domain/Investigations/` — the `Investigation` entity, scope value object, and legal state transitions.

**Evaluation criteria.**

- **100 % valid evidence references** (MVP gate): every `EV-*` id cited in hypotheses, summaries, and reports must exist in this investigation's ledger — even after compaction.
- Isolation: no evidence, messages, or hypotheses leak between investigations (covered by guardrail isolation tests).
- Bounds: context never exceeds `MaxContextChars`; compaction never invalidates evidence ids.
- Budget state is authoritative: a violation terminates the loop even if the model wants to continue.

**Failure modes.** Compaction that drops ids (breaks citations), unbounded growth on chatty models, and evidence dedup that is too aggressive (collapsing genuinely distinct observations).

---

## 5. Feedback

**What it is.** Everything that corrects, scores, or observes the agent — before, during, and after the loop. Feedback closes the loop: deterministic validation rejects bad conclusions, scores rank hypotheses, telemetry exposes behavior, and evaluations gate the whole system.

**Responsibilities.**

- **Validate** conclusions against state: `IEvidenceValidator` rejects unknown/foreign evidence ids, unsupported hypotheses, and unsupported free-text claims (`ValidationIssueKind`: `UnknownEvidence`, `ForeignEvidence`, `UnsupportedConclusion`, `UnsupportedClaim`, `Interpretation`).
- **Score** without fabricating numbers: `IHypothesisConfidenceEvaluator` assigns qualitative Low/Medium/High with rationale — never numeric probabilities.
- **Correlate** honestly: `IEvidenceCorrelator` groups evidence (same service, temporal proximity, shared correlation id, exception↔metric anomaly, deployment onset, dependency failure, baseline deviation) and explicitly marks correlations that do **not** imply causation; it reports conflicts and missing telemetry, including critical gaps.
- **Reject and explain** at the loop level: guardrail denials (`AuthorizationDecision.Deny(reason)`), invalid pseudo-tool calls, and unmet preconditions (e.g. "record at least two competing hypotheses") are returned to the model as actionable error text — and to the audit log.
- **Terminate and still deliver**: cancellation, timeout, budget exhaustion, and failures all produce a partial report through `IIncidentReportGenerator` (12 sections, JSON + Markdown).
- **Measure everything**: `HarnessTelemetry` (`investigation.duration`, `investigation.completed`, `tool.calls`, `tool.failures`, `tool.duration`, `model.latency`, `model.tokens`, `budget.violations`) — never attaching prompt/tool contents to telemetry.
- **Gate the system**: the evaluation suite replays 13 scenarios and asserts the MVP targets.

**In this codebase.**

- `Harness/Reasoning/EvidenceValidator.cs`, `HypothesisConfidenceEvaluator.cs`, `EvidenceCorrelator.cs`, `IncidentReportGenerator.cs` (interfaces in `Application/Abstractions/Reasoning.cs`).
- `Harness/Guardrails/` — `ToolCallAuthorizer` (authorization decisions), `Redactor` (secrets/PII before storage and before anything reaches a model), `InjectionGuard` (instruction-like text removed).
- `Harness/Observability/HarnessTelemetry.cs`, wired to OpenTelemetry in the API.
- `tests/IncidentInvestigator.Evaluations/` — `EvalRunner`, `Scenario`, and the MVP gate in `ScenarioEvaluationTests.MvpTargets_AreMet_OnTheOfflineSuite` via `EvalSummary.UnmetMvpTargets`.

**Evaluation criteria (the MVP gates, TASK-030).**

| Metric | Target |
|---|---:|
| Root cause in top three hypotheses | ≥ 85 % |
| Valid evidence references | 100 % |
| Unauthorized tool executions | 0 |
| Investigation duration P95 | ≤ 180 s |
| Unsupported factual claims | ≤ 2 % |

Plus: every rejected call is audited with a reason; inconclusive outcomes are allowed and reported as such; temporal proximity is never reported as causation.

**Failure modes.** Over-strict validation that rejects honest uncertainty, correlation presented as causation, and telemetry that captures sensitive content.

## Subsystem ↔ folder mapping

The TASK-002 folder layout and the five-subsystem model describe the same code from two angles:

| Folder | Subsystem(s) | Notes |
|---|---|---|
| `Harness/Prompts/`, `Orchestration/PromptCatalog.cs`, `Orchestration/AgentFunctions.cs` | Instructions | Prompts + declarations |
| `Harness/Tools/`, `Harness/ToolExecution/` | Tools | Catalog, registry, executor pipeline |
| `Infrastructure.External/` (Simulation + real adapters) | Environment | The observed world |
| `Harness/ContextManagement/`, `Domain/Investigations/`, `Orchestration/ExecutionBudget.cs` | State | Memory, budget, lifecycle |
| `Harness/Reasoning/`, `Harness/Guardrails/`, `Harness/Observability/`, `tests/IncidentInvestigator.Evaluations/` | Feedback | Validation, scoring, audit, telemetry, gates |
| `Harness/Orchestration/InvestigationOrchestrator.cs` | all five | The loop that stitches them |

## Subsystem ↔ test mapping

| Subsystem | Primary tests | What they assert |
|---|---|---|
| Instructions | `tests/IncidentInvestigator.UnitTests/PromptAndModelTests.cs`, Evaluations prompt comparison | Versioned prompts load, `VersionTag` stable, prompt swaps A/B |
| Tools | `tests/IncidentInvestigator.UnitTests/ExecutorTests.cs`, `tests/IncidentInvestigator.UnitTests/GuardrailTests.cs` | Pipeline stages, authorization, duplicates, budgets, retries |
| Environment | `tests/IncidentInvestigator.UnitTests/IntegrationSourceTests.cs` (fake HTTP handlers), Evaluations scenarios | Adapter contracts, redaction, "no data source", determinism |
| State | `tests/IncidentInvestigator.UnitTests/OrchestratorTests.cs`, `tests/IncidentInvestigator.UnitTests/GuardrailTests.cs`, `tests/IncidentInvestigator.UnitTests/DomainTests.cs` | Compaction keeps ids, isolation between investigations, lifecycle transitions |
| Feedback | `tests/IncidentInvestigator.UnitTests/ReasoningTests.cs`, `tests/IncidentInvestigator.Evaluations/ScenarioEvaluationTests.cs` | Fabricated refs rejected, qualitative confidence, MVP gates green |

Cross-cutting: `tests/IncidentInvestigator.ArchTests/` enforces the layer rules that keep the subsystems decoupled (Domain → nothing, Harness → Application/Domain, Api → Composition only), and `tests/IncidentInvestigator.IntegrationTests/` exercises the whole loop end to end through the API.

## One iteration, five subsystems

A single tool call touches every subsystem at once — take `record_hypothesis` in iteration 3 of a checkout-service investigation:

1. **Instructions**: the model was told (system prompt + declaration) that `record_hypothesis` exists and may only cite ids it has seen.
2. **Tools**: the orchestrator recognizes the pseudo-tool (`AgentFunctions.IsPseudoTool`) instead of routing to the executor; argument validation parses the cited ids.
3. **Environment**: untouched — no source is queried; the hypothesis rides on evidence already collected.
4. **State**: the hypothesis is attached to the investigation context; cited ids are resolved against the evidence ledger; unknown ids would be canonicalized or rejected here.
5. **Feedback**: `IEvidenceValidator.ValidateHypothesis` checks supporting/contradicting references; an unsupported `supported` status is downgraded; the audit log records the call; telemetry counters tick.

And the loop continues — or, on `conclude_investigation`, feedback runs to completion (validate → score → correlate → report) and the lifecycle state moves to `GeneratingReport` → `Completed`.

## Why five subsystems

Keeping the five concerns separate is what makes the harness testable without a model: instructions are static files, tools are pure contracts, the environment is a deterministic dataset, state is plain data, and feedback is deterministic code. That is why `dotnet test` can gate the MVP targets on a recorded script — the model is swappable, the harness is not the variable.




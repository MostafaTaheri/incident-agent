# Incident Investigation Agent: Task List

Goal: an agent that takes an alert or incident ID, gathers evidence from observability and deploy systems, forms ranked hypotheses, and produces an evidence-backed report. It is read-only by default.

Legend: `[ ]` todo, `[x]` done, `[~]` partly done (the human go/no-go review is still open). Each task has acceptance criteria (AC) where it matters.

## Phase 0: Scope and decisions
- [x] 0.1 Define the incident types in scope (latency, 5xx spike, saturation, bad deploy) and the output contract (RCA report: timeline, hypotheses, evidence, confidence, suggested next steps). AC: one-page spec reviewed.
- [x] 0.2 Choose the stack (LLM, language, agent loop: Claude Agent SDK or custom), the data sources (logs, metrics, traces, deploys, alerts, runbooks) and the incident trigger (PagerDuty, Slack, CLI). AC: decision log in `docs/decisions.md`.
- [x] 0.3 Set the safety stance: read-only tools only in v1, no remediation without human approval. AC: written policy.

## Phase 1: Project skeleton
- [x] 1.1 Repo layout: `src/agent`, `src/tools`, `src/harness`, `evals/`, `fixtures/`, `docs/`. AC: builds and lints in CI.
- [x] 1.2 Config and secrets management, with per-environment credentials scoped to read-only. AC: no secrets in the repo.
- [x] 1.3 Structured logging and tracing of every agent run (inputs, tool calls, outputs, tokens, latency). AC: any run can be replayed from its trace.

## Phase 2: Tool layer (the harness core)
- [x] 2.1 Tool interface: typed schemas, timeouts, retries, error normalization, output size caps. AC: contract tests pass.
- [x] 2.2 Logs tool (query, time window, service filter, truncation and sampling).
- [x] 2.3 Metrics tool (query a range, return summarized series plus anomaly markers instead of raw points).
- [x] 2.4 Traces tool (find slow or erroring spans, dependency map).
- [x] 2.5 Deploy/change tool (recent deploys, config changes, feature flags; Harness.io or the CI system) to correlate changes with incident start.
- [x] 2.6 Alert/incident tool (fetch the alert, past similar incidents).
- [x] 2.7 Runbook/knowledge retrieval tool (search the docs and postmortems).
- [x] 2.8 Code/repo tool (read-only: blame, recent commits for a service).
- [x] 2.9 Mock implementations of all tools backed by `fixtures/`. AC: the agent runs end to end offline.

## Phase 3: Context and memory management
- [x] 3.1 Tool-output summarization and truncation, so large logs never flood the context.
- [x] 3.2 Investigation scratchpad (structured notes: facts, hypotheses, ruled-out items) that persists across steps and context compaction.
- [x] 3.3 Context compaction for long investigations. AC: a 100+ step run stays under the token budget with no loss of key facts.
- [x] 3.4 Time-window and service-scoping helper, so queries start from the incident start time.

## Phase 4: Agent loop and prompting
- [x] 4.1 System prompt: investigation method (scope, timeline, hypothesize, test, conclude), citation requirement for evidence.
- [x] 4.2 Loop controls: step, token and cost budgets, stuck and loop detection, a stop condition, and a clear "inconclusive" outcome.
- [x] 4.3 Hypothesis tracking: the agent must state a hypothesis, then pick a tool call that could falsify it.
- [ ] 4.4 Optional subagents (log-analyst, metrics-analyst, change-analyst) running in parallel. Add only if single-agent evals plateau. (Deliberately deferred: evals are at 100%, so there is no plateau yet.)

## Phase 5: Guardrails and safety
- [x] 5.1 Tool allowlist and permission layer, with write actions blocked by default.
- [x] 5.2 Secret and PII redaction on tool output before it reaches the model or the report.
- [x] 5.3 Prompt-injection defense: log and ticket content is treated as untrusted data.
- [x] 5.4 Human-approval gate for any future action tool (restart, rollback, scale).
- [x] 5.5 Output validation: every claim in the report must link to a tool-call evidence ID.

## Phase 6: Evals (the feedback loop)
- [x] 6.1 Build a dataset of 10-20 past or synthetic incidents with known root causes, as fixtures (logs, metrics, deploys).
- [x] 6.2 Metrics: root-cause accuracy, evidence quality (grounded citations), time and steps to conclusion, cost per run, hallucination rate.
- [x] 6.3 Eval runner with LLM-as-judge plus deterministic checks. AC: one command prints a scorecard.
- [x] 6.4 Regression gate in CI. A prompt, tool or model change must not lower the score.
- [x] 6.5 Failure analysis loop: review failed traces, then fix the tool, prompt or context. Track the changes.

## Phase 7: Integration and UX
- [x] 7.1 CLI: `investigate <incident-id|alert-url>`, with streaming progress.
- [x] 7.2 Report renderer (Markdown, Slack message, a ticket comment).
- [x] 7.3 Trigger from the paging or alerting system, then post the findings to the incident channel.
- [x] 7.4 Feedback capture (thumbs up/down, "actual root cause") feeding back into the evals dataset.

## Phase 9: Live data sources (replace fixtures)
- [x] 9.1 Per-tool backend selection in config (`backends` section; default `fixture`, tokens env-only).
- [x] 9.2 Logs: Loki (LogQL built from validated params) and Elasticsearch/OpenSearch (`_search` bool filter).
- [x] 9.3 Metrics: Prometheus `query_range` with an operator-defined allowlist of metric name to PromQL.
- [x] 9.4 Traces: Tempo (receives OTLP) and Jaeger query APIs, same output shape as the fixture tool.
- [x] 9.5 Deploys and commits: GitHub Deployments and Commits APIs, service to repo mapping in config.
- [x] 9.6 Webhook payload as the alert (`{id, service, symptom, started_at}`) so live runs need no fixture folder.
- [x] 9.9 Per-environment config (Development, Staging, Production), `--env`, and env-var overrides for every setting.
- [x] 9.10 Standard .NET configuration: settings in appsettings per environment, bound through `IOptions<T>`, environment variables (`Section__Key`) override, validated at startup.
- [x] 9.11 Ollama provider (local model, no key) beside Anthropic, selected by `Llm:Provider`; options classes with `SectionName` and `ValidateOnStart`, typed HTTP clients, following the AIPRACTICE structure.
- [ ] 9.7 Run against real systems (staging first) and record results in the failure analysis. Needs your endpoints and credentials.
- [x] 9.8 User guide: [GUIDE.md](GUIDE.md).

## Phase 8: Rollout and operations
- [x] 8.1 Shadow mode: run on real incidents, compare against the human RCA, do not notify.
- [x] 8.2 Dashboards: success rate, cost, latency, tool error rates.
- [x] 8.3 Cost and rate-limit controls, plus caching of repeated queries.
- [~] 8.4 Runbook for operating the agent, then a go/no-go review before enabling it for on-call.

## Milestones
- M1 (Phases 0-2, mock tools): the agent investigates a fixture incident offline.
- M2 (Phases 3-6): evals pass the target accuracy bar with guardrails on.
- M3 (Phases 7-8): shadow mode live on real incidents.

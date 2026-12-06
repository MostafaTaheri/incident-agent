# Tasks

Status of TASK-001…030 from [docs/ai-incident-investigation-agent.md](docs/ai-incident-investigation-agent.md). ✅ implemented and covered by tests · ⚠️ implemented, with the caveat noted.

| Task | Area | Status | Where / notes |
|---|---|---|---|
| 001 | Solution setup | ✅ | `Directory.Build.props`, `Directory.Packages.props` (central package management), nullable, DI, per-environment `appsettings.*.json`, structured JSON logging outside Development, README, test projects |
| 002 | Layout | ✅ | `src/*`, `tests/*` as in the design |
| 003 | Dependency rules | ✅ | `ArchitectureTests` |
| 004 | LLM integration | ⚠️ | `Infrastructure.External/AI`: `IChatClient` via OllamaSharp (default) and OpenAI, cancellation, latency/token capture, structured output, `LlmSmokeTest`. Verified against fake clients only; no real model was reached |
| 005 | Tool contracts | ✅ | `Application/Abstractions/Tools.cs`, `Harness/ToolExecution` (registry discovers tools from DI) |
| 006 | Simulated tools | ✅ | `Harness/Tools/ToolCatalog.cs` over `Infrastructure.External/Simulation/` datasets; exposed to the model as function declarations |
| 007 | Elasticsearch | ⚠️ | `SearchLogs`, `GetExceptionLogs`, `GetLogsByCorrelationId`, `GetTopErrorMessages`; tested against a fake HTTP handler |
| 008 | Prometheus | ⚠️ | Request/error rate, latency, CPU, memory, availability with PromQL templates and a 24 h-shifted baseline; fake-HTTP tests |
| 009 | Sentry | ⚠️ | `GetRecentExceptions`, `GetTopIssues`, `GetIssueDetails`, `GetAffectedTransactions`; fake-HTTP tests |
| 010 | Kubernetes | ⚠️ | Pod status/restarts, deployment status, events, resource usage; GET-only, one namespace, RBAC in `deploy/`; fake-HTTP tests |
| 011 | DB / Redis / queue / deployments / dependencies | ⚠️ | SQL Server predefined bounded queries (verified by a static test, never run against a server), Redis (PING/INFO/SLOWLOG), RabbitMQ management API, ReplicaSet-based deployments, config-based dependency graph |
| 012 | Lifecycle | ✅ | `Domain/Investigations` |
| 013 | Orchestrator | ✅ | `Harness/Orchestration/InvestigationOrchestrator.cs` |
| 014 | Context management | ✅ | `Harness/ContextManagement`: dedup, size limits, compaction that keeps evidence ids, per-investigation isolation |
| 015 | Tool executor | ✅ | `Harness/ToolExecution/InvestigationToolExecutor.cs` |
| 016 | Budgets | ✅ | `InvestigationExecutionPolicy`, `ExecutionBudget` (iterations, tool calls, time, model requests, tokens, cost) |
| 017 | Prompts | ✅ | `Harness/Prompts/*.md` (versioned), `PromptCatalog` |
| 018 | Guardrails | ✅ | `Harness/Guardrails` (authorizer, redactor, injection guard), audit log, isolation tests |
| 019 | Observability | ✅ | `HarnessTelemetry` (spans, metrics), OpenTelemetry wiring in the API; prompts are not recorded |
| 020 | Evidence | ✅ | `Domain/Evidence`, dedup, persistence |
| 021 | Hypotheses | ✅ | `Domain/Hypotheses`; a hypothesis cannot be Supported without evidence |
| 022 | Correlation | ✅ | `EvidenceCorrelator` |
| 023 | Confidence | ✅ | `HypothesisConfidenceEvaluator` (qualitative only) |
| 024 | Validation | ✅ | `EvidenceValidator` |
| 025 | Report | ✅ | `IncidentReportGenerator` (12 sections, JSON + Markdown, partial reports) |
| 026 | API | ✅ | `Api/Endpoints`; API-key auth with roles, idempotency, background execution, cancellation |
| 027 | PostgreSQL / EF Core | ⚠️ | `Persistence/`, migration `InitialCreate`, retention purge. Exercised on SQLite; the PostgreSQL tests need Docker and were skipped where Docker was unavailable |
| 028 | Scenarios | ✅ | 13 scenarios in `tests/…Evaluations/Scenarios` |
| 029 | Eval runner | ✅ | `EvalRunner`, `EvalSummary`; live-model mode is opt-in (`EVAL_LIVE=1`) |
| 030 | MVP targets | ⚠️ | Gated in `MvpTargets_AreMet_OnTheOfflineSuite`. Offline replay only: this validates the harness, **not** model accuracy |

## Verification status

- `dotnet test`: unit, architecture, API, SQLite persistence and 13-scenario offline evaluation pass.
- Not verified: PostgreSQL migration (needs Docker), real Elasticsearch/Prometheus/Sentry/Kubernetes/SQL Server/Redis/RabbitMQ, and any real LLM. Run the PostgreSQL tests and `EVAL_LIVE=1` before relying on them.

## Out of scope (by design)

Multi-agent orchestration, vector databases/RAG, autonomous remediation, auto-deploys, fine-tuning, arbitrary shell, complex frontends.

# Incident Investigator

A .NET 10 agent that investigates production incidents: it collects operational evidence (logs, metrics, exceptions, deployments, Kubernetes, database, Redis, queues), correlates it, tests competing hypotheses and writes an evidence-based incident report. It is **read-only** and never remediates anything. The design is in [docs/ai-incident-investigation-agent.md](docs/ai-incident-investigation-agent.md); task status is in [TASKS.md](TASKS.md).

## Architecture

```
src/
  IncidentInvestigator.Domain                       Investigation lifecycle, Evidence, Hypothesis, Report, repository interfaces. No dependencies.
  IncidentInvestigator.Domain.Messages              Data-source contracts (logs, metrics, deployments, health, exceptions, infrastructure).
  IncidentInvestigator.Application                  Features/Investigations use cases (Command/Query, Result, Service, Validator), tool/orchestrator interfaces, execution policy.
  IncidentInvestigator.Harness                      The custom harness: orchestrator, context manager, tool executor pipeline, guardrails, tool catalog,
                                                    versioned prompts (Prompts/*.md), correlator, confidence evaluator, evidence validator, report generator.
  IncidentInvestigator.Infrastructure.DataAccess    EF Core (PostgreSQL/SQLite) + in-memory repositories, migrations, retention.
  IncidentInvestigator.Infrastructure.External      IChatClient (Ollama/OpenAI), simulated + real read-only sources (Elasticsearch, Prometheus,
                                                    Sentry, Kubernetes, SQL Server, Redis, RabbitMQ); Options/ holds every options class.
  IncidentInvestigator.Composition                  AddCompositionServices: wires every layer.
  IncidentInvestigator.Api                          Minimal API, middlewares (correlation id, exceptions), API-key auth, scheduler, OpenTelemetry, health checks.
tests/
  UnitTests          Domain, guardrails, executor, orchestrator, reasoning, source adapters
  ArchTests          Layer dependency and project-reference rules (NetArchTest)
  IntegrationTests   HTTP API (WebApplicationFactory), EF persistence on SQLite and PostgreSQL (Testcontainers)
  Evaluations        13 incident scenarios, evaluation runner, MVP target gates, prompt/model comparison
```

Dependency rules (enforced by ArchTests, same shape as EmployerManagement): Domain and Domain.Messages → nothing; Application → Domain; Harness → Application, Domain, Domain.Messages (it owns the tool catalog); Infrastructure.* → the Domain layer only; Composition → everything below; Api → Composition only.

### The five harness subsystems

The harness implements the five subsystems of an agent harness — **instructions, tools, environment, state, feedback** — each with clear responsibilities and evaluation criteria. The full description lives in [docs/harness-subsystems.md](docs/harness-subsystems.md).

| Subsystem | Responsibility | Where |
|---|---|---|
| Instructions | What the model is told: versioned prompts + function declarations | `Harness/Prompts/*.md`, `PromptCatalog`, `AgentFunctions` |
| Tools | What the model may do: catalog, registry, 10-stage execution pipeline | `Harness/Tools`, `Harness/ToolExecution`, `Application/Abstractions/Tools.cs` |
| Environment | The read-only world observed: simulated + real sources, scope limits | `Infrastructure.External`, `InvestigationExecutionPolicy` scope guardrails |
| State | What the agent remembers: messages, evidence ledger, budget, lifecycle | `Harness/ContextManagement`, Domain lifecycle, `ExecutionBudget` |
| Feedback | What corrects and scores the agent: validation, confidence, correlation, audit, telemetry, evaluations | `Harness/Reasoning`, `Harness/Guardrails`, `HarnessTelemetry`, `tests/…Evaluations` |

### How an investigation runs

1. `POST /api/v1/investigations` validates and stores the request and queues it (idempotent with `Idempotency-Key`).
2. The harness (not the model) collects **initial evidence** with `GetServiceHealth`, `GetErrorRate`, `GetLatencyMetrics`, `GetRecentDeployments`, `SearchLogs`.
3. The model loops (≤ 10 iterations): it records competing hypotheses (`record_hypothesis`), calls evidence tools, and finally calls `conclude_investigation`. It sees tools only as function declarations; **every call is executed by the harness**.
4. Each tool call passes the pipeline *resolve → validate → authorize → duplicate check → budget → execute (timeout, bounded retry, concurrency limit) → normalize → redact + injection-sanitize → persist → audit*.
5. The harness always finishes with analysis: evidence references are validated, hypotheses are scored (Low/Medium/High, never numeric), evidence is correlated (temporal proximity is never treated as causation), and a final **or partial** report (JSON + Markdown) is stored, also after cancellation, timeout, budget exhaustion or failure.

Lifecycle: `Pending → CollectingEvidence ⇄ Analyzing → GeneratingReport → Completed`, with terminal `Failed`, `Cancelled`, `BudgetExceeded`, `Inconclusive`.

### Safety model

Read-only tools only; allow-listed tools; service/environment/time-range checked against the investigation scope; no free-form SQL, PromQL or shell (queries are fixed templates, identifiers are validated); secrets and PII are redacted before storage and before anything reaches a model; instruction-like text in logs is removed and tool output is wrapped as untrusted data; every allowed and rejected call is audited. Default limits: 10 iterations, 20 tool calls, 180 s investigation, 10 s per tool, 3 concurrent tool calls, 100 log records (`Policy` section).

## Run it

For a walkthrough with a real example, see the [usage guide](docs/usage-guide.md). Every endpoint is ready to send from [api.http](api.http).

```bash
dotnet build && dotnet test            # no network, Docker optional (PostgreSQL tests skip without it)

# API with simulated data and a local model
ollama serve & ollama pull qwen2.5:7b
dotnet run --project src/IncidentInvestigator.Api      # Development: anonymous access, in-memory store, simulated tools
curl -X POST localhost:5179/api/v1/investigations -H 'content-type: application/json' -d '{
  "title":"Checkout failures","description":"HTTP 500 on checkout","severity":"High",
  "serviceName":"checkout-service","environment":"production",
  "incidentStart":"2026-01-15T11:00:00Z","from":"2026-01-15T10:00:00Z","to":"2026-01-15T11:30:00Z"}'
curl localhost:5179/api/v1/investigations/<id>/report?format=markdown
```

The simulated dataset (`Infrastructure.External/Simulation/Data/default.json`) is anchored at 2026-01-15T10:00Z, so use a window around it.

API: `POST /api/v1/investigations`, `GET /api/v1/investigations/{id}`, `/evidence`, `/hypotheses`, `/report` (JSON, or `?format=markdown`), `POST /api/v1/investigations/{id}/cancel`. Authentication is an `X-Api-Key` header with roles `Investigator` (write) and `Reader` (read).

Every response is wrapped in an envelope: `{ "success": true, "errors": [], "data": { ... } }`. Errors use the same shape with `success: false` and `errors: [{ "code", "message", "details" }]` (codes such as `Business-InvestigationTitleRequired`, `NotFound-InvestigationNotFound`, `Conflict-InvestigationNotFinished`; `details` ends with the correlation id). The markdown report is the one raw `text/markdown` response. In Development, the OpenAPI document is at `/openapi/v1.json` and the Scalar UI at `/scalar`.

### Configuration (`appsettings*.json` / environment variables with `__`)

| Section | Purpose |
|---|---|
| `Ai` | `Provider` (`Ollama`/`OpenAI`), model, endpoint, cost per 1K tokens. `Ai__OpenAI__ApiKey` from the environment. |
| `Persistence` | `Provider`: `InMemory` (default), `Postgres`, `Sqlite`; `ConnectionStrings:Investigations`. Migrations run at startup. |
| `Tools:Mode` | `Simulated` or `Real`. Real wires `Elasticsearch`, `Prometheus`, `Sentry`, `Kubernetes`, `SqlServer`, `Redis`, `RabbitMq`, `ServiceCatalog` sections; unconfigured sources report "no data source". |
| `Policy` | Investigation limits and guardrails (see above, plus `AllowedEnvironments`, `AllowedTools`, `MaxTimeRange`). |
| `Auth` | `Keys` (name, key, roles). Never commit real keys. |
| `Retention` | Days to keep finished investigations (0 disables the purge). |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Enables OTLP export of traces and metrics. Prompt/tool contents are never attached to telemetry. |

**Secrets are intentionally absent from `appsettings.json`.** Supply them as environment variables or from a secret store: `Ai__OpenAI__ApiKey`, `Elasticsearch__ApiKey`, `Prometheus__BearerToken`, `Sentry__Token`, `Kubernetes__Token` (otherwise the in-cluster token at `TokenPath` is used), `SqlServer__ConnectionString`, `Redis__ConnectionString`, `RabbitMq__BaseUrl`, `RabbitMq__Username`, `RabbitMq__Password`. `ServiceCatalog:Dependencies` maps a service to its dependencies, e.g. `"ServiceCatalog__Dependencies__checkout-service__0": "payments-api (http)"`.

Kubernetes access needs only the read-only role in [deploy/kubernetes-rbac.yaml](deploy/kubernetes-rbac.yaml). Use a read-only SQL login (`VIEW SERVER STATE`) and read-only credentials for every other system.

## Evaluation

`dotnet test tests/IncidentInvestigator.Evaluations` runs 13 scenarios (SQL Server pool exhaustion, blocking/deadlocks, Redis timeout, Redis reset, external API timeout, Firebase failure, K8s OOMKilled, RabbitMQ backlog, deployment regression, S3 rate limiting, missing telemetry, conflicting evidence, prompt injection in logs) and gates the MVP targets (root cause in top three ≥ 85 %, 100 % valid evidence references, 0 unauthorized tool executions, P95 ≤ 180 s, unsupported claims ≤ 2 %).

By default a recorded script stands in for the model, so this **tests the harness (guardrails, evidence handling, validation, reporting), not model quality**. To evaluate a real model set `EVAL_LIVE=1` plus the `Ai__*` settings; the run writes `live-eval-report.md`. `EvalConfiguration` and `EvalSummary.Markdown` compare prompt versions and model providers side by side.

## Known limitations

See [TASKS.md](TASKS.md#verification-status): the real integrations are verified against fakes and contract tests only, the PostgreSQL migration needs a Docker-enabled test run, and no real model has been evaluated yet.

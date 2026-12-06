# AI Production Incident Investigation Agent

## 1. Project Overview

Build an AI-powered production incident investigation agent using .NET that collects operational evidence, correlates information, generates hypotheses, and provides evidence-based incident reports.

### Objectives

- Reduce Mean Time to Diagnose (MTTD).
- Automate operational evidence collection.
- Identify probable root causes.
- Provide actionable recommendations.
- Learn Agent Engineering and Harness Engineering through implementation.

### Technology Stack

- .NET 10
- ASP.NET Core
- Microsoft.Extensions.AI
- Ollama / OpenAI
- PostgreSQL
- Entity Framework Core
- OpenTelemetry
- Elasticsearch
- Prometheus
- Sentry
- Kubernetes
- xUnit

### Architectural Constraints

- Use a single-agent architecture.
- Follow Clean Architecture principles.
- Keep the Domain independent of AI providers and infrastructure.
- Implement a custom lightweight investigation harness.
- Production integrations must be read-only.
- All conclusions must reference collected evidence.
- Do not implement autonomous remediation in the MVP.

---

## 2. Epic 01 — Solution Structure

### TASK-001 — Initialize Solution

**Priority:** P0

- [ ] Create a .NET 10 solution.
- [ ] Configure Central Package Management.
- [ ] Enable nullable reference types.
- [ ] Configure dependency injection.
- [ ] Configure environment-specific settings.
- [ ] Configure structured logging.
- [ ] Create README.md and TASKS.md.
- [ ] Configure unit and integration test projects.

### TASK-002 — Establish Architecture

**Priority:** P0

```text
IncidentInvestigator/
├── src/
│   ├── IncidentInvestigator.Api/
│   │   ├── Endpoints/
│   │   └── Configuration/
│   ├── IncidentInvestigator.Domain/
│   │   ├── Investigations/
│   │   ├── Incidents/
│   │   ├── Evidence/
│   │   ├── Hypotheses/
│   │   └── Reports/
│   ├── IncidentInvestigator.Application/
│   │   ├── Abstractions/
│   │   ├── Investigations/
│   │   ├── Policies/
│   │   └── Contracts/
│   ├── IncidentInvestigator.Harness/
│   │   ├── Orchestration/
│   │   ├── ContextManagement/
│   │   ├── ToolExecution/
│   │   ├── Guardrails/
│   │   └── Prompts/
│   └── IncidentInvestigator.Infrastructure/
│       ├── AI/
│       ├── Observability/
│       │   ├── Elasticsearch/
│       │   ├── Prometheus/
│       │   └── Sentry/
│       ├── Kubernetes/
│       ├── SqlServer/
│       ├── Redis/
│       └── Persistence/
├── tests/
│   ├── IncidentInvestigator.UnitTests/
│   ├── IncidentInvestigator.IntegrationTests/
│   └── IncidentInvestigator.Evaluations/
├── Directory.Build.props
├── Directory.Packages.props
├── README.md
└── TASKS.md
```

### TASK-003 — Define Project Dependencies

**Priority:** P0

- [ ] Domain must not reference other projects.
- [ ] Application references Domain.
- [ ] Harness references Application and Domain.
- [ ] Infrastructure references Application and Domain.
- [ ] API acts as the composition root.
- [ ] Add architecture tests to enforce dependency rules.

**Acceptance Criteria**

- Domain has no dependency on LLM SDKs.
- Domain has no dependency on infrastructure.
- Infrastructure implementations are replaceable through abstractions.

### TASK-004 — Implement LLM Integration

**Priority:** P0

- [ ] Install Microsoft.Extensions.AI.
- [ ] Configure `IChatClient`.
- [ ] Integrate Ollama as the initial model provider.
- [ ] Externalize model configuration.
- [ ] Implement system and user message handling.
- [ ] Support cancellation tokens.
- [ ] Capture model latency and token usage when available.
- [ ] Implement structured response generation.
- [ ] Add a smoke test for LLM connectivity.

**Learning Objectives**

- Chat completion
- System prompts
- Context windows
- Token consumption
- Structured outputs
- Model abstractions

---

## 3. Epic 02 — Investigation Tools

### TASK-005 — Define Tool Execution Contracts

**Priority:** P0

Create the following abstractions:

- `IInvestigationTool`
- `IToolRegistry`
- `IToolExecutor`
- `ToolDefinition`
- `ToolExecutionContext`
- `ToolExecutionResult`
- `ToolExecutionStatus`

Implementation tasks:

- [ ] Define tool name and description.
- [ ] Define input parameter schemas.
- [ ] Implement argument validation.
- [ ] Define structured tool results.
- [ ] Capture tool execution duration.
- [ ] Support cancellation.
- [ ] Register tools through dependency injection.

**Acceptance Criteria**

- Tools are independently testable.
- Tools can be discovered dynamically.
- Tool execution does not depend on a specific LLM provider.

### TASK-006 — Implement Simulated Investigation Tools

**Priority:** P0

- [ ] Implement `GetServiceHealth`.
- [ ] Implement `SearchLogs`.
- [ ] Implement `GetErrorRate`.
- [ ] Implement `GetLatencyMetrics`.
- [ ] Implement `GetRecentDeployments`.
- [ ] Create simulated production incident datasets.
- [ ] Expose tools through AI function calling.

**Acceptance Criteria**

- The LLM can discover and request registered tools.
- Tool arguments are validated before execution.
- Tool results are returned to the model.
- The model can request multiple tools during an investigation.

### TASK-007 — Implement Elasticsearch Integration

**Priority:** P1

Tools:

- `SearchLogs`
- `GetExceptionLogs`
- `GetLogsByCorrelationId`
- `GetTopErrorMessages`

Implementation tasks:

- [ ] Configure Elasticsearch client.
- [ ] Implement service and environment filtering.
- [ ] Implement time-range filtering.
- [ ] Limit result size.
- [ ] Normalize log records.
- [ ] Redact sensitive information.
- [ ] Convert log records into evidence.
- [ ] Add integration tests.

### TASK-008 — Implement Prometheus Integration

**Priority:** P1

Tools:

- `GetRequestRate`
- `GetErrorRate`
- `GetLatencyMetrics`
- `GetCpuUsage`
- `GetMemoryUsage`
- `GetServiceAvailability`

Implementation tasks:

- [ ] Implement Prometheus HTTP API client.
- [ ] Create predefined PromQL query templates.
- [ ] Validate service identifiers and time ranges.
- [ ] Support historical metric queries.
- [ ] Calculate baseline comparisons.
- [ ] Normalize metric responses.
- [ ] Convert metric results into evidence.
- [ ] Handle missing or unavailable metrics.

### TASK-009 — Implement Sentry Integration

**Priority:** P1

Tools:

- `GetRecentExceptions`
- `GetTopIssues`
- `GetIssueDetails`
- `GetAffectedTransactions`

Implementation tasks:

- [ ] Configure Sentry API authentication.
- [ ] Retrieve issues by project and environment.
- [ ] Extract relevant exception information.
- [ ] Extract stack traces.
- [ ] Retrieve occurrence counts.
- [ ] Redact sensitive information.
- [ ] Convert exceptions into evidence.

### TASK-010 — Implement Kubernetes Integration

**Priority:** P2

Tools:

- `GetPodStatus`
- `GetPodRestartCount`
- `GetDeploymentStatus`
- `GetKubernetesEvents`
- `GetContainerResourceUsage`

Implementation tasks:

- [ ] Configure Kubernetes client.
- [ ] Configure read-only RBAC.
- [ ] Restrict accessible namespaces.
- [ ] Retrieve workload health.
- [ ] Identify crash loops and failed scheduling.
- [ ] Identify resource exhaustion.
- [ ] Convert Kubernetes events into evidence.

### TASK-011 — Implement Additional Investigation Tools

**Priority:** P2

- [ ] `GetDatabaseWaitStats`
- [ ] `GetDatabaseBlockingSessions`
- [ ] `GetDatabaseConnectionMetrics`
- [ ] `GetRedisHealth`
- [ ] `GetRedisLatency`
- [ ] `GetQueueBacklog`
- [ ] `GetQueueConsumerStatus`
- [ ] `GetRecentDeployments`
- [ ] `GetServiceDependencies`

All database tools must use predefined, bounded, read-only queries.

---

## 4. Epic 03 — Investigation Harness

### TASK-012 — Define Investigation Lifecycle

**Priority:** P0

Define investigation states:

```text
Pending
    ↓
CollectingEvidence
    ↓
Analyzing
    ↓
GeneratingReport
    ↓
Completed
```

Alternative terminal states:

```text
Failed
Cancelled
BudgetExceeded
Inconclusive
```

- [ ] Define Investigation entity.
- [ ] Define investigation identity.
- [ ] Define investigation scope.
- [ ] Define valid state transitions.
- [ ] Track start and completion timestamps.
- [ ] Track execution statistics.
- [ ] Persist investigation outcomes.

### TASK-013 — Implement Investigation Orchestrator

**Priority:** P0

Implement `IInvestigationOrchestrator`.

Responsibilities:

- [ ] Initialize investigation context.
- [ ] Collect initial operational evidence.
- [ ] Send relevant context to the LLM.
- [ ] Receive model-requested tool calls.
- [ ] Validate tool calls.
- [ ] Execute authorized tools.
- [ ] Add tool results to the investigation context.
- [ ] Continue the investigation loop.
- [ ] Evaluate termination conditions.
- [ ] Generate the final investigation report.

Execution flow:

```mermaid
flowchart TD
    A[Receive Incident] --> B[Initialize Context]
    B --> C[Collect Initial Evidence]
    C --> D[Request Model Analysis]
    D --> E{Tool Calls Requested?}
    E -->|Yes| F[Validate Tool Calls]
    F --> G[Execute Authorized Tools]
    G --> H[Collect Evidence]
    H --> I{Budget Available?}
    I -->|Yes| D
    I -->|No| J[Generate Partial Report]
    E -->|No| K[Validate Conclusions]
    K --> L[Generate Report]
    J --> M[Persist Result]
    L --> M
```

**Acceptance Criteria**

- The agent supports multi-step investigations.
- Every tool invocation passes through the executor.
- The harness can terminate independently of the LLM.
- Partial results are preserved when execution fails.

### TASK-014 — Implement Context Manager

**Priority:** P0

Implement `IInvestigationContextManager`.

- [ ] Maintain conversation messages.
- [ ] Maintain investigation scope.
- [ ] Maintain collected evidence.
- [ ] Maintain existing hypotheses.
- [ ] Track previously executed tools.
- [ ] Remove duplicate evidence.
- [ ] Limit tool response size.
- [ ] Implement context truncation.
- [ ] Preserve evidence references during summarization.
- [ ] Prevent context from crossing investigation boundaries.

### TASK-015 — Implement Tool Execution Pipeline

**Priority:** P0

Pipeline:

```text
Tool Request
    → Resolve Tool
    → Validate Arguments
    → Authorize
    → Check Budget
    → Execute
    → Normalize Result
    → Redact Sensitive Data
    → Audit
    → Return Evidence
```

- [ ] Implement tool registry.
- [ ] Implement tool executor.
- [ ] Implement argument validation.
- [ ] Implement authorization policies.
- [ ] Implement tool execution timeouts.
- [ ] Implement bounded retries for transient failures.
- [ ] Implement concurrency limits.
- [ ] Implement duplicate-call detection.
- [ ] Implement structured error responses.
- [ ] Implement audit logging.

### TASK-016 — Implement Execution Budget

**Priority:** P0

Create `InvestigationExecutionPolicy`.

Initial configurable limits:

| Policy | Default |
|---|---:|
| Maximum iterations | 10 |
| Maximum tool calls | 20 |
| Investigation timeout | 180 seconds |
| Tool timeout | 10 seconds |
| Concurrent tool calls | 3 |
| Maximum log records | 100 |

- [ ] Track model requests.
- [ ] Track tool calls.
- [ ] Track execution duration.
- [ ] Track token consumption where available.
- [ ] Track estimated model cost.
- [ ] Prevent budget violations.
- [ ] Implement graceful termination.
- [ ] Preserve collected evidence after termination.

### TASK-017 — Implement Prompt Management

**Priority:** P0

Create version-controlled prompts:

```text
Prompts/
├── InvestigationSystemPrompt.md
├── HypothesisGenerationPrompt.md
├── EvidenceAnalysisPrompt.md
└── IncidentReportPrompt.md
```

- [ ] Define agent responsibilities.
- [ ] Define investigation methodology.
- [ ] Require evidence-backed conclusions.
- [ ] Prohibit fabricated evidence.
- [ ] Require explicit uncertainty.
- [ ] Define structured output formats.
- [ ] Instruct the model to treat tool results as untrusted data.
- [ ] Version prompts for reproducible evaluations.

### TASK-018 — Implement Security Guardrails

**Priority:** P0

- [ ] Enforce read-only production permissions.
- [ ] Restrict available tools.
- [ ] Validate service and environment access.
- [ ] Validate requested time ranges.
- [ ] Prevent arbitrary command execution.
- [ ] Prevent arbitrary SQL execution.
- [ ] Implement secret and PII redaction.
- [ ] Mitigate indirect prompt injection.
- [ ] Restrict external model data exposure.
- [ ] Audit allowed and rejected tool calls.
- [ ] Test cross-investigation data isolation.

### TASK-019 — Implement Harness Observability

**Priority:** P1

- [ ] Integrate OpenTelemetry.
- [ ] Trace investigation executions.
- [ ] Trace model requests.
- [ ] Trace tool executions.
- [ ] Record investigation duration.
- [ ] Record tool failure rates.
- [ ] Record model latency.
- [ ] Record token consumption when available.
- [ ] Record budget violations.
- [ ] Record investigation completion status.
- [ ] Ensure sensitive prompt contents are not logged.

---

## 5. Epic 04 — Evidence-Based Reasoning

### TASK-020 — Implement Evidence Model

**Priority:** P0

Define an immutable Evidence model containing:

- `EvidenceId`
- `InvestigationId`
- `Source`
- `EvidenceType`
- `ServiceName`
- `ObservedAt`
- `CollectedAt`
- `Description`
- `SourceReference`
- `CorrelationId`

Evidence types:

- Log
- Metric
- Exception
- Deployment
- InfrastructureEvent
- DatabaseObservation
- DependencyObservation

- [ ] Generate unique evidence identifiers.
- [ ] Preserve evidence provenance.
- [ ] Distinguish observation time from collection time.
- [ ] Normalize evidence from different tools.
- [ ] Persist collected evidence.
- [ ] Deduplicate equivalent observations.

### TASK-021 — Implement Hypothesis Model

**Priority:** P0

Define a Hypothesis model containing:

- `HypothesisId`
- `Description`
- `ConfidenceLevel`
- `SupportingEvidenceIds`
- `ContradictingEvidenceIds`
- `MissingEvidence`
- `Status`

Hypothesis states:

- Proposed
- Investigating
- Supported
- Refuted
- Inconclusive

Confidence levels:

- Low
- Medium
- High

- [ ] Generate multiple competing hypotheses.
- [ ] Associate supporting evidence.
- [ ] Associate contradicting evidence.
- [ ] Track missing evidence.
- [ ] Allow hypotheses to be revised or refuted.
- [ ] Prevent unsupported root cause conclusions.

### TASK-022 — Implement Evidence Correlation

**Priority:** P1

Implement `IEvidenceCorrelator`.

- [ ] Correlate evidence by service.
- [ ] Correlate evidence by timestamp.
- [ ] Correlate evidence by trace and correlation identifiers.
- [ ] Correlate exceptions with metric anomalies.
- [ ] Correlate deployments with incident onset.
- [ ] Correlate downstream dependency failures.
- [ ] Compare incident metrics against historical baselines.
- [ ] Identify conflicting evidence.
- [ ] Identify missing telemetry.

**Important:** Temporal correlation must not automatically be interpreted as causation.

### TASK-023 — Implement Confidence Assessment

**Priority:** P1

Implement `IHypothesisConfidenceEvaluator`.

- [ ] Assess supporting evidence quality.
- [ ] Assess evidence relevance.
- [ ] Assess evidence freshness.
- [ ] Assess independent source corroboration.
- [ ] Consider contradicting evidence.
- [ ] Consider alternative explanations.
- [ ] Reduce confidence when telemetry is incomplete.
- [ ] Avoid fabricated numerical probabilities.

Confidence criteria:

| Level | Criteria |
|---|---|
| Low | Limited or indirect evidence |
| Medium | Relevant evidence with incomplete verification |
| High | Strong corroborating evidence with no unresolved material contradictions |

### TASK-024 — Implement Evidence Validation

**Priority:** P0

Implement `IEvidenceValidator`.

- [ ] Validate referenced evidence identifiers.
- [ ] Verify evidence belongs to the investigation.
- [ ] Reject nonexistent evidence references.
- [ ] Detect conclusions without supporting evidence.
- [ ] Distinguish observations from interpretations.
- [ ] Flag unsupported factual claims for review.
- [ ] Allow inconclusive investigation outcomes.

**Acceptance Criteria**

- Fabricated evidence references are rejected.
- Unsupported hypotheses cannot be presented as confirmed root causes.
- Missing evidence is explicitly reported.

### TASK-025 — Implement Incident Report Generator

**Priority:** P0

Implement `IIncidentReportGenerator`.

Report structure:

```text
Incident Report
├── Executive Summary
├── Affected Services
├── Business Impact
├── Investigation Scope
├── Incident Timeline
├── Observed Symptoms
├── Supporting Evidence
├── Root Cause Hypotheses
├── Confidence Assessment
├── Recommended Actions
├── Missing Evidence
└── Investigation Statistics
```

- [ ] Generate structured JSON reports.
- [ ] Generate human-readable Markdown reports.
- [ ] Include evidence references.
- [ ] Include competing hypotheses.
- [ ] Include confidence levels.
- [ ] Include recommended verification steps.
- [ ] Include remediation recommendations.
- [ ] Explicitly distinguish unknown business impact.
- [ ] Persist final and partial reports.

---

## 6. Epic 05 — API and Persistence

### TASK-026 — Implement Investigation API

**Priority:** P1

Endpoints:

```http
POST /api/v1/investigations
GET  /api/v1/investigations/{id}
GET  /api/v1/investigations/{id}/evidence
GET  /api/v1/investigations/{id}/hypotheses
GET  /api/v1/investigations/{id}/report
POST /api/v1/investigations/{id}/cancel
```

- [ ] Implement request validation.
- [ ] Implement background execution.
- [ ] Implement investigation status retrieval.
- [ ] Implement cancellation.
- [ ] Implement idempotency.
- [ ] Implement authentication and authorization.
- [ ] Return appropriate HTTP status codes.

### TASK-027 — Implement Persistence

**Priority:** P1

- [ ] Configure PostgreSQL.
- [ ] Configure Entity Framework Core.
- [ ] Persist investigations.
- [ ] Persist evidence.
- [ ] Persist hypotheses.
- [ ] Persist tool execution history.
- [ ] Persist incident reports.
- [ ] Configure retention policies.
- [ ] Implement database migrations.

---

## 7. Epic 06 — Agent Evaluation

### TASK-028 — Build Evaluation Dataset

**Priority:** P0

Create reproducible simulated or sanitized historical incidents:

- [ ] SQL Server connection pool exhaustion.
- [ ] SQL Server blocking and deadlocks.
- [ ] Redis connection timeout.
- [ ] Redis connection reset.
- [ ] External API timeout.
- [ ] Firebase connectivity failure.
- [ ] Kubernetes OOMKilled.
- [ ] RabbitMQ queue backlog.
- [ ] Deployment regression.
- [ ] S3 rate limiting.
- [ ] Missing telemetry.
- [ ] Conflicting operational evidence.
- [ ] Prompt injection embedded in logs.

Each scenario must contain:

- Incident description
- Available evidence
- Expected investigation tools
- Expected root cause or inconclusive outcome
- Expected confidence
- Prohibited conclusions

### TASK-029 — Implement Evaluation Runner

**Priority:** P1

- [ ] Execute investigations against evaluation scenarios.
- [ ] Measure root cause accuracy.
- [ ] Measure evidence reference validity.
- [ ] Measure evidence groundedness.
- [ ] Measure investigation duration.
- [ ] Measure tool selection effectiveness.
- [ ] Measure unnecessary tool calls.
- [ ] Measure token consumption.
- [ ] Measure security policy violations.
- [ ] Compare results across prompt versions.
- [ ] Compare results across model providers.

### TASK-030 — Define MVP Acceptance Criteria

**Priority:** P0

Proposed targets:

| Metric | Target |
|---|---:|
| Root cause in top three hypotheses | ≥ 85% |
| Valid evidence references | 100% |
| Unauthorized tool executions | 0 |
| Investigation duration P95 | ≤ 180 seconds |
| Unsupported factual claims | ≤ 2% |

Validate these targets against a representative evaluation dataset before production adoption.

---

## 8. Implementation Roadmap

### Milestone 1 — Minimal AI Agent

- [ ] TASK-001
- [ ] TASK-002
- [ ] TASK-003
- [ ] TASK-004
- [ ] TASK-005
- [ ] TASK-006

**Deliverable:** An AI agent that investigates simulated incidents using C# function calling.

### Milestone 2 — Custom Harness

- [ ] TASK-012
- [ ] TASK-013
- [ ] TASK-014
- [ ] TASK-015
- [ ] TASK-016
- [ ] TASK-017
- [ ] TASK-018

**Deliverable:** A bounded, secure, multi-step investigation agent.

### Milestone 3 — Evidence-Based Investigation

- [ ] TASK-020
- [ ] TASK-021
- [ ] TASK-022
- [ ] TASK-023
- [ ] TASK-024
- [ ] TASK-025

**Deliverable:** An agent that generates traceable, evidence-based incident reports.

### Milestone 4 — Production Integrations

- [ ] TASK-007
- [ ] TASK-008
- [ ] TASK-009
- [ ] TASK-019
- [ ] TASK-026
- [ ] TASK-027

**Deliverable:** A read-only agent connected to real operational telemetry.

### Milestone 5 — Evaluation and Hardening

- [ ] TASK-028
- [ ] TASK-029
- [ ] TASK-030

**Deliverable:** A measurable and reproducible investigation system.

### Milestone 6 — Extended Capabilities

- [ ] TASK-010
- [ ] TASK-011

**Deliverable:** Broader infrastructure and dependency investigation coverage.

---

## 9. Definition of Done

A task is complete when:

- Implementation is completed.
- Acceptance criteria are satisfied.
- Relevant unit and integration tests pass.
- Error handling and cancellation are supported.
- Security constraints are enforced.
- Observability is implemented where applicable.
- Documentation is updated.
- No sensitive information is exposed.
- Existing evaluation scenarios do not regress.

## 10. Out of Scope for MVP

- Multi-agent orchestration
- Vector databases
- RAG over historical incidents
- Autonomous remediation
- Automatic production deployments
- Fine-tuning
- Model training
- Arbitrary shell execution
- Complex frontend applications

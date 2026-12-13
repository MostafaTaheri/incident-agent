# Using the Incident Investigator API

You describe an incident (service, environment, time window). The API collects evidence, asks a model to propose and test root causes, and writes a report. It only reads; it never changes your systems.

This guide follows one incident from start to finish with the built-in simulated data. Every request in it is also in [api.http](../api.http), ready to send with the VS Code **REST Client** extension.

## 1. Start the API

You need the .NET 10 SDK and [Ollama](https://ollama.com).

```bash
ollama serve                 # in its own terminal
ollama pull qwen2.5:7b       # the default model, once

dotnet run --project src/IncidentInvestigator.Api
```

To use a model you already have, override the name, for example `Ai__Ollama__Model=qwen2.5:3b dotnet run --project src/IncidentInvestigator.Api`.

Check it is up:

```bash
curl http://localhost:5179/health        # {"status":"ok"}
```

In Development (the default for `dotnet run`) you need no API key, data is kept in memory and is lost on restart, and the evidence sources are simulated. The interactive API reference is at <http://localhost:5179/scalar>.

## 2. The example incident

> Customers get HTTP 500 when submitting orders on `checkout-service` in production, from about 11:00 UTC on 15 January 2026.

The simulated dataset describes this incident, so use this time window. With a different one you get little or no evidence.

```bash
BASE=http://localhost:5179/api/v1/investigations

curl -X POST $BASE \
  -H 'Content-Type: application/json' \
  -H 'Idempotency-Key: checkout-2026-01-15' \
  -d '{
    "title": "Checkout failures after release",
    "description": "Customers get HTTP 500 when submitting orders",
    "severity": "High",
    "serviceName": "checkout-service",
    "environment": "production",
    "incidentStart": "2026-01-15T11:00:00Z",
    "from": "2026-01-15T10:00:00Z",
    "to": "2026-01-15T11:30:00Z"
  }'
```

The answer is `202 Accepted`: the investigation is queued and runs in the background. Keep the `id`.

```json
{
  "success": true,
  "errors": [],
  "data": {
    "id": "01a26f54-d9a3-7dc3-8be9-3923be665d0f",
    "status": "Pending",
    "isTerminal": false,
    "links": {
      "self": "/api/v1/investigations/01a26f54-d9a3-7dc3-8be9-3923be665d0f",
      "evidence": "…/evidence", "hypotheses": "…/hypotheses", "report": "…/report", "cancel": "…/cancel"
    }
  }
}
```

(Responses in this guide are shortened.)

If you send the same `Idempotency-Key` again, you get `200 OK` with the same investigation and nothing new starts. Use it when a script or alert hook might retry.

## 3. Wait for it to finish

```bash
ID=01a26f54-d9a3-7dc3-8be9-3923be665d0f    # your id
curl $BASE/$ID
```

Repeat until `isTerminal` is `true`. The example run took 46 seconds with `qwen2.5:3b` on a laptop; the default limit is 180 seconds.

```json
{
  "status": "BudgetExceeded",
  "isTerminal": true,
  "terminationReason": "Budget exceeded: Iterations.",
  "statistics": { "iterations": 10, "modelRequests": 10, "toolCalls": 5, "rejectedToolCalls": 0,
                  "inputTokens": 20500, "outputTokens": 916, "durationSeconds": 45.96 }
}
```

| Status | Meaning |
|---|---|
| `Pending`, `CollectingEvidence`, `Analyzing`, `GeneratingReport` | Still working |
| `Completed` | Finished with a supported conclusion |
| `Inconclusive` | Finished, but no hypothesis had enough evidence |
| `BudgetExceeded` | Hit an iteration, tool-call or similar limit; the report is partial |
| `Cancelled` | Cancelled by a caller; the report, if there is one, is partial |
| `Failed` | An error stopped it; read `terminationReason` |

## 4. Read the evidence

```bash
curl $BASE/$ID/evidence
```

The example collected 9 items. Three of them:

```json
{ "id": "EV-8049c34e", "type": "Deployment", "observedAt": "2026-01-15T10:55:00+00:00",
  "description": "Deployment of checkout-service: 2.30.4 → 2.31.0; change: Tax calculation refactor (TaxClient); by ci-pipeline" }

{ "id": "EV-85e3acd6", "type": "Metric", "observedAt": "2026-01-15T10:56:00+00:00",
  "description": "Elevated/abnormal error rate began around 10:56Z for checkout-service: 9.8% versus baseline 0.4%." }

{ "id": "EV-e8655be4", "type": "Exception", "observedAt": "2026-01-15T10:57:00+00:00",
  "description": "[ERROR] NullReferenceException in TaxClient.Calculate for order 18301 | …" }
```

## 5. Read the hypotheses

```bash
curl $BASE/$ID/hypotheses
```

```json
{ "id": "H1", "confidenceLevel": "Low", "status": "Proposed",
  "description": "The incident was caused by a misconfiguration in the service's deployment pipeline, …",
  "supportingEvidenceIds": [],
  "missingEvidence": ["Deployment logs to confirm the exact configuration changes", "…"] }

{ "id": "H2", "confidenceLevel": "Low", "status": "Proposed",
  "description": "The service is likely to be overloaded.",
  "supportingEvidenceIds": [] }
```

**This is a poor result, and the API says so.** The evidence points to the 2.31.0 tax refactor (deployment at 10:55, errors from 10:56, `NullReferenceException` in `TaxClient`). The small 3b model did not make that link: it cited no evidence and used all 10 iterations. Both hypotheses are therefore `Low`, and no root cause is claimed. Results differ between runs and models. The default `qwen2.5:7b` was not tried for this guide.

How confidence is decided (by rules, not by the model):

- `Low`: no valid supporting evidence, or too weak (for example only a deployment that happened at about the same time).
- `Medium`: at least two supporting items from two independent sources.
- `High`: at least three from two or more sources, with nothing contradicting, missing or equally well explained by another hypothesis.

Treat any hypothesis as a lead to check, and follow the evidence ids before you act.

## 6. Get the report

```bash
curl "$BASE/$ID/report"                     # JSON
curl "$BASE/$ID/report?format=markdown"     # Markdown, to paste into a ticket
```

The Markdown version of the example run starts like this:

```markdown
_Outcome: **BudgetExceeded** (partial)_

## Executive Summary
PARTIAL REPORT — investigation ended as BudgetExceeded (Budget exceeded: Iterations.).
No root cause could be confirmed from the collected evidence.

## Incident Timeline
- `10:55:00Z` Deployment (checkout-service): Deployment of checkout-service: 2.30.4 → 2.31.0; … [EV-8049c34e]
- `10:56:00Z` Metric (checkout-service): Elevated/abnormal error rate began around 10:56Z … [EV-85e3acd6]
- `10:57:00Z` Exception (checkout-service): [ERROR] NullReferenceException in TaxClient.Calculate … [EV-e8655be4]
```

The full report also has affected services, business impact, scope, symptoms, evidence, hypotheses, confidence assessment, recommended actions, missing evidence and statistics. Even a partial report gives you the timeline.

Asking before the investigation ends returns `409 Conflict-InvestigationNotFinished`.

## 7. Cancel

```bash
curl -X POST $BASE/$ID/cancel
```

`202` while it is queued or running, `409 Conflict-InvestigationAlreadyFinished` afterwards.

## Reference

### Endpoints

| Method and path | Role | Success |
|---|---|---|
| `POST /api/v1/investigations` | Investigator | 202 (200 on idempotent replay) |
| `GET /api/v1/investigations/{id}` | Reader | 200 |
| `GET /api/v1/investigations/{id}/evidence` | Reader | 200 |
| `GET /api/v1/investigations/{id}/hypotheses` | Reader | 200 |
| `GET /api/v1/investigations/{id}/report` | Reader | 200, JSON or `text/markdown` |
| `POST /api/v1/investigations/{id}/cancel` | Investigator | 202 |
| `GET /health`, `/health/live`, `/health/ready` | none | 200 |
| `GET /openapi/v1.json`, `/scalar` | none (Development only) | 200 |

An Investigator can also do everything a Reader can.

### Request fields

| Field | Required | Default or rule |
|---|---|---|
| `title` | yes | |
| `serviceName` | yes | |
| `environment` | yes | Must be an allowed environment (`Policy:AllowedEnvironments`) |
| `description` | no | Empty |
| `severity` | no | `Medium`; one of `Low`, `Medium`, `High`, `Critical` |
| `incidentStart` | no | 30 minutes ago |
| `from` | no | 60 minutes before `incidentStart` |
| `to` | no | 30 minutes after `incidentStart`, but not later than now |
| `relatedServices` | no | Other services the investigation may look at |

The window must end after it starts, be 24 hours or less, and not be in the future. The `Idempotency-Key` header is optional, at most 200 characters.

For a live incident you can send only `title`, `serviceName` and `environment`.

### Errors

```json
{ "success": false, "errors": [ {
    "code": "Business-InvestigationTitleRequired",
    "message": "title is required",
    "details": ["title is required", "serviceName is required", "environment is required", "CorrelationId: 7ffc…"] } ] }
```

When several rules fail, `code` and `message` describe the first and `details` lists all of them.

| Status | When |
|---|---|
| 400 | Invalid field or time window, or malformed JSON |
| 401 / 403 | Missing or wrong key / the key's role is not allowed |
| 404 | Unknown investigation, or a finished one with no report |
| 409 | Report not ready, or cancelling a finished investigation |

Every response has an `X-Correlation-Id` header. Send your own to find the request in the logs.

### API keys

With no keys configured, only Development accepts requests. To require keys, set them as environment variables (never commit real ones). These are the placeholder values `api.http` uses:

```bash
export Auth__Keys__0__Name=oncall
export Auth__Keys__0__Key=local-investigator-key
export Auth__Keys__0__Roles__0=Investigator
export Auth__Keys__1__Name=viewer
export Auth__Keys__1__Key=local-reader-key
export Auth__Keys__1__Roles__0=Reader
dotnet run --project src/IncidentInvestigator.Api
```

Then send the key in a header: `-H 'X-Api-Key: local-investigator-key'`.

## Using real systems

Set `Tools:Mode` to `Real` and configure the sources you have (Elasticsearch, Prometheus, Sentry, Kubernetes, SQL Server, Redis, RabbitMQ). See [Configuration in the README](../README.md#configuration-appsettingsjson--environment-variables-with-__) and use read-only credentials. The real integrations have so far been verified against fakes and contract tests only.

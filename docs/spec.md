# Incident Investigation Agent: Spec

## Incident types in scope (v1)
| Type | Typical signal | Example fixture |
|---|---|---|
| Bad deploy / 5xx spike | error rate jumps minutes after a deploy | inc-001 |
| Saturation / latency | pool or CPU exhaustion, latency up, traffic flat | inc-002 |
| Config or feature-flag change | errors start right after a flag or config flip | inc-003 |

Out of scope for v1: network partitions, third-party outages, security incidents, data corruption.

## Input
An incident ID (CLI argument or `POST /alert {"incident_id": "..."}`).

## Output contract (RCA report)
- `outcome`: `concluded` or `inconclusive`
- `root_cause` (one sentence), `confidence` (high, medium or low), `summary`
- `timeline[]`, `findings[]` (each claim with at least one evidence ID such as `E3`), `next_steps[]`
- A report is accepted only if every cited evidence ID was issued by a real tool call in the same run.

## Safety
Read-only by default. Action tools (restart, rollback, scale) exist only behind `--allow-actions` and a human approval prompt. Tool output is redacted and treated as untrusted data.

## Success bar
- Offline eval: 100% root-cause accuracy on the fixture set, enforced by `evals/baseline.json` in CI.
- Live (shadow mode): agrees with the human RCA on at least 70% of real incidents, with zero ungrounded citations, before on-call use.

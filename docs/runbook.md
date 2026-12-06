# Operating the Incident Investigation Agent

New here? Start with [GUIDE.md](GUIDE.md) (how to run, configure and roll out). This page is the operations reference and go/no-go checklist.

## Commands
| Command | Purpose |
|---|---|
| `investigate <id> [--format md\|slack\|ticket]` | Investigate one incident. Exit code 0 concluded, 3 inconclusive |
| `eval [--check-baseline] [--update-baseline] [--save] [--include-feedback]` | Score the agent on the eval set |
| `serve` | Webhook listener on localhost for alert triggers |
| `shadow <id> --human-rca <file>` | Run without notifying and compare with the human RCA |
| `feedback <id> --rating up\|down [--root-cause ...]` | Record feedback, which feeds future eval cases |
| `stats` | Dashboard from `runs/*.jsonl` |

Add `--offline` to replay `fixtures/<id>/script.json` (no API key, no cost). Live mode uses `Llm:Provider`: `Ollama` (local, default, no key) or `Anthropic` (needs `Anthropic__ApiKey`).

## Configuration
Standard .NET configuration bound through `IOptions<T>`: `appsettings.json`, then `appsettings.<Env>.json`, then `appsettings.local.json`, then environment variables (`Section__Key`, which win over the files).
Set secrets by environment variable and keep them out of checked-in files: `Anthropic__ApiKey`, `Slack__WebhookUrl`, `Agent__SharedSecret`, `Backends__<Tool>__Token`.
Model: `Llm:Provider`, `Ollama:*`, `Anthropic:*`.
Budgets: `Agent:MaxSteps`, `Agent:MaxTokens`, `Agent:MaxCostUsd`, `Agent:MaxToolCallsPerMinute`.
Use a read-only credential for every data source.

## Running `serve`
It binds to localhost only. Put an authenticating reverse proxy in front of it if alerts come from outside the host, and set `Agent__SharedSecret` so the proxy must send `X-Agent-Secret`. Without `Slack__WebhookUrl`, reports are printed to the console.

## Failure modes
| Symptom | Likely cause | Action |
|---|---|---|
| `inconclusive: step/token/cost budget` | Investigation too broad, or budget too low | Read the trace, then raise the budget or fix the prompt or tools |
| `inconclusive: stuck` | Model repeating the same call | Check the tool output is informative |
| `report failed evidence validation` | Model cited IDs it was never given | Treat as a model-quality signal; see docs/failure-analysis.md |
| Tool `timed out` or `Rate limit` | Slow data source, or limit too low | Adjust limits or fix the source |
| API error | Key, quota or model wrong, or Ollama not running | Check `Anthropic__ApiKey` and `Anthropic:Model`, or `ollama serve` and `Ollama:Model` |

## Go / no-go checklist (human decision before enabling for on-call)
- [ ] Offline eval at the baseline, and CI green
- [ ] Live adapters configured and verified against your real stack (adapters exist, see "Live data sources"; not yet run against real systems)
- [ ] At least 20 real incidents run in shadow mode, with agreement at or above the spec bar
- [ ] Zero ungrounded citations and zero leaked secrets in shadow reports (spot-checked)
- [ ] Cost per run within budget (see `stats`)
- [ ] On-call engineers briefed: the report is advice, and actions need human approval
- [ ] Owner named, rollback plan is "turn off the webhook"

## Live data sources

Every data tool is fixture-backed by default. Set `Backends:<Tool>:Type` in the environment's appsettings file (or `appsettings.local.json`, gitignored) to switch one tool to a live adapter. Unset tools stay on fixtures, so `eval --offline` and CI never touch the network.

| Tool | Type | Needs | Token env var |
|---|---|---|---|
| query_logs | `loki` | `Url`; optional `Fields:service` (label name, default `service`) | `Backends__Logs__Token` |
| query_logs | `elastic` | `Url`, `Index`; optional `Fields` (timestamp, message, service, level) | `Backends__Logs__Token` |
| query_metrics | `prometheus` | `Url`, `Queries` (metric name to PromQL, `$service` substituted) | `Backends__Metrics__Token` |
| get_traces | `tempo` or `jaeger` | `Url` (Tempo is where OTLP traces land) | `Backends__Traces__Token` |
| list_changes, get_commits | `github` | `Repos` (service to `owner/repo`); `Url` only for GitHub Enterprise | `Backends__Changes__Token`, `Backends__Commits__Token` |

Example:
```json
{ "Backends": {
  "Logs":    { "Type": "loki", "Url": "http://loki:3100" },
  "Metrics": { "Type": "prometheus", "Url": "http://prometheus:9090",
               "Queries": { "error_rate": "sum(rate(http_requests_total{service=\"$service\",code=~\"5..\"}[1m]))" } },
  "Traces":  { "Type": "tempo", "Url": "http://tempo:3200" },
  "Changes": { "Type": "github", "Repos": { "checkout-service": "acme/checkout" } },
  "Commits": { "Type": "github" } } }
```

With any live backend, `serve` also accepts `{"id","service","symptom","started_at"}` (the fixture form `{"incident_id"}` still works). The alert time sets the default query window (+/- 30 min, max 6 h).

Safety properties of the adapters:
- Read-only HTTP. The model supplies parameters only, never URLs, hosts, PromQL or raw LogQL; service, level and index values outside a safe charset are rejected.
- Backend error bodies are never returned (status code only), responses are capped at 1 MB, and all output goes through redaction, truncation and the untrusted-data wrapper.
- Use read-only credentials scoped to the minimum (a Loki/Prometheus reader, a GitHub token with read access to deployments and contents).

Trying it locally: run Loki and Prometheus in Docker, push a few lines or samples, point `appsettings.local.json` at them and POST an alert to `serve`.

## Environments

Same layers as above. Select with `--env` or `DOTNET_ENVIRONMENT`. Shipped files: Development (fixtures, offline), Staging (live, for shadow mode) and Production (live, tighter caps). Replace the placeholder hosts and repository names before use. Override a single value with an environment variable, for example `Agent__MaxSteps=10`. See [GUIDE.md](GUIDE.md#10-configuration-reference) for the full key table. Invalid settings fail at startup (exit 2) naming the key.

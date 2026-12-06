# User guide

How to run the incident investigation agent, point it at your own systems, and roll it out. For the on-call checklist and failure handling see [runbook.md](runbook.md). For scope and the success bar see [spec.md](spec.md).

## 1. What it does

When an alert fires, the agent investigates like an on-call engineer. It reads the alert, queries logs, metrics, traces, recent deploys and commits, keeps notes, and writes a report. Every claim in the report must cite evidence IDs (`E1`, `E2`, ...) that its tool calls really produced. A report with an uncited claim is rejected and the agent has to fix it.

```
alert -> agent loop (model + read-only tools, budgets, redaction) -> report with cited evidence -> terminal / Slack
```

It is **read-only by default**. It never restarts or rolls back anything on its own. Actions exist only behind `--allow-actions` and a human approval prompt (section 7).

## 2. Prerequisites and build

- .NET 10 SDK
- (Optional) an Anthropic API key, for runs with the real model

```bash
dotnet build
dotnet test          # 38 tests, no network needed
```

All commands below run from the repo root as `dotnet run --project src/IncidentAgent.Cli -- <command>`. The examples shorten that to `agent <command>`; set an alias if you like:

```bash
alias agent='dotnet run --project src/IncidentAgent.Cli --'
```

## 3. Quick start (no API key)

`--offline` replays the recorded script in `fixtures/<id>/script.json` instead of calling a model. It costs nothing and is deterministic.

```bash
agent investigate inc-001 --offline
```

Progress (each tool call) goes to stderr. The report goes to stdout:

```
# Incident report (concluded)
**Root cause:** checkout-service v2.31.0 introduced a NullReferenceException in TaxClient.Calculate ...
**Confidence:** high
## Summary / Timeline / Findings (each with [E#]) / Suggested next steps
```

Options:

| Flag | Effect |
|---|---|
| `--format md\|slack\|ticket` | Output style. `slack` is Slack mrkdwn, `ticket` is a short ticket comment. |
| `--trace <file>` | Where to write the JSONL trace. Default: `runs/<id>-<timestamp>.jsonl`. |
| `--fixtures <dir>` | Fixture folder. Default: `fixtures`. |

Bundled incidents: `inc-001` (bad deploy), `inc-002` (DB connection pool exhausted by a batch job), `inc-003` (feature flag causes out-of-memory).

## 4. Running with a real model

The model provider is the `Llm:Provider` setting: `Ollama` (a local model, no API key; the default) or `Anthropic`.

**Ollama (local)**

```bash
ollama serve                    # in another terminal
ollama pull qwen2.5:7b          # the default model (Ollama:Model)
agent investigate inc-001
agent investigate inc-001 --model llama3.1     # override the model of the active provider
```

If Ollama is not running, the command prints `Model call failed: Cannot reach Ollama at ...` and exits 3. The agent depends on reliable tool calling and on citing evidence, so small models (for example 3B) may call tools badly or fail the citation check and report `inconclusive`. Treat a local run as a manual check; the offline eval stays the regression gate.

**Anthropic**

```bash
export Llm__Provider=Anthropic        # or use --env Staging / Production, which select it
export Anthropic__ApiKey=sk-...
agent investigate inc-001
```

Set the key by environment variable. It may also be a key in `appsettings.local.json`, but never in a checked-in file. Without a key (and without `--offline`) the command exits with code 2. Base URL, API version and model are the `Anthropic:BaseUrl`, `Anthropic:Version` and `Anthropic:Model` settings. Cost estimates use `Agent:InputPricePerMTok` / `OutputPricePerMTok`, which are 0 by default (local model) and 3 / 15 in the Staging and Production files.

Every run is capped by `Agent:MaxSteps` (20), `Agent:MaxTokens` (200000) and `Agent:MaxCostUsd` (1.0). When a cap is hit the agent stops and reports `inconclusive` with the reason. A model that repeats the same call 3 times is stopped as stuck.

Exit codes:

| Code | Meaning |
|---|---|
| 0 | `investigate`: concluded. `eval`: all cases matched |
| 1 | `eval`: a case failed or regressed against the baseline. Unknown command |
| 2 | Anthropic selected with no `Anthropic:ApiKey` and no `--offline`, an invalid environment name, or invalid configuration |
| 3 | `investigate`: inconclusive (budget hit, uncited claims after retries, no answer) or the model call failed (for example Ollama is not running) |

## 5. Pointing it at your real systems

By default every data tool reads `fixtures/`. To use real data, set `Backends:<Tool>:Type` in the appsettings file for your environment (or in `appsettings.local.json`, gitignored). Each tool can be switched on its own. Anything you leave out stays on fixtures.

| Tool the model sees | `Type` | Needed in config | Token (env var) |
|---|---|---|---|
| `query_logs` | `loki` | `Url`; optional `Fields:service` (label name, default `service`) | `Backends__Logs__Token` |
| `query_logs` | `elastic` | `Url`, `Index`; optional `Fields` (timestamp, message, service, level) | `Backends__Logs__Token` |
| `query_metrics` | `prometheus` | `Url`, `Queries` (metric name to PromQL; `$service` is filled in) | `Backends__Metrics__Token` |
| `get_traces` | `tempo` or `jaeger` | `Url` (Tempo is where OTLP traces land) | `Backends__Traces__Token` |
| `list_changes`, `get_commits` | `github` | `Repos` (service to `owner/repo`) | `Backends__Changes__Token` / `Backends__Commits__Token` |

Worked example (Loki, Prometheus, Tempo and GitHub):

```json
{
  "Backends": {
    "Logs":    { "Type": "loki", "Url": "http://loki:3100" },
    "Metrics": {
      "Type": "prometheus", "Url": "http://prometheus:9090",
      "Queries": {
        "error_rate": "sum(rate(http_requests_total{service=\"$service\",code=~\"5..\"}[1m]))",
        "p99_latency": "histogram_quantile(0.99, sum by (le) (rate(http_request_duration_seconds_bucket{service=\"$service\"}[1m])))"
      }
    },
    "Traces":  { "Type": "tempo", "Url": "http://tempo:3200" },
    "Changes": { "Type": "github", "Repos": { "checkout-service": "acme/checkout" } },
    "Commits": { "Type": "github" }
  }
}
```

```bash
export Backends__Logs__Token=... Backends__Metrics__Token=... Backends__Traces__Token=... Backends__Changes__Token=... Backends__Commits__Token=...   # only those your backends need
```

Things to know:

- **Metrics are an allowlist.** The model can only pick a name you define under `queries`. It never writes PromQL. Define the handful of metrics an on-call would look at first: error rate, latency, saturation, queue depth.
- **Time window.** The alert's start time sets the default window: 30 minutes either side. The model can ask for another window, up to 6 hours.
- **Credentials.** Give the agent read-only credentials with the least access that works. Keep tokens out of checked-in JSON files; set them by environment variable.
- **Mixing is fine.** For example, live logs and metrics with fixture traces. Running `investigate <id>` still needs the fixture folder for the alert; use `serve` to take the alert from the webhook instead (section 6).
- A live type with no `url` fails at startup with a message such as `Backends:Logs:Url is required for type 'loki'.`.

## 6. Receiving alerts (`serve`)

```bash
export Agent__SharedSecret=choose-a-long-random-string       # optional but recommended
export Slack__WebhookUrl=https://hooks.slack.com/services/... # optional; unset = print to the terminal
agent serve                                                   # listens on http://localhost:8088
```

Send an alert:

```bash
# Live backends configured: the payload is the alert
curl -X POST localhost:8088/alert -H "X-Agent-Secret: $Agent__SharedSecret" \
  -d '{"id":"inc-2041","service":"checkout-service","symptom":"5xx above 5% for 5 minutes","started_at":"2026-11-20T14:05:00Z"}'

# Fixture incident (works with --offline too)
curl -X POST localhost:8088/alert -H "X-Agent-Secret: $Agent__SharedSecret" -d '{"incident_id":"inc-001"}'
```

| Response | Meaning |
|---|---|
| 200 `{outcome, root_cause}` | Investigated. The full report was posted to Slack or printed |
| 400 | Bad JSON, or an `id` / `service` / `started_at` that fails validation |
| 401 | Missing or wrong `X-Agent-Secret` |
| 404 | Wrong path or method, or an unknown fixture incident |
| 500 | The run failed (details in the JSON `error`) |

The listener binds to localhost only. To receive webhooks from Alertmanager or PagerDuty, run a small relay on the same host or put an authenticated reverse proxy in front. Do not expose the port directly. Set `Agent:Port` (env var `Agent__Port`) to change it.

## 7. Actions and approvals

```bash
agent investigate inc-001 --allow-actions
```

This adds three tools: `restart_service`, `rollback_deploy` and `scale_service`. They are **simulated** in this repo (they print what they would do). Even so, every call stops at a console prompt and runs only if you approve. Without `--allow-actions` they do not exist for the model. If a call is denied, the model is told not to retry and to list it as a suggested next step instead. A real action adapter would implement `IActionTool` and gets the same gate for free.

## 8. Measuring quality

```bash
agent eval --offline --check-baseline
```

Runs every case in `evals/cases.json`, scores root-cause accuracy by keyword match, and compares with `evals/baseline.json`. It exits 1 on a regression. CI runs exactly this.

Other flags: `--update-baseline` (accept the new numbers), `--save` (write `runs/eval-<time>.json`), `--cases <file>`, `--include-feedback`.

**Add an incident.** Create `fixtures/inc-004/` with:

| File | Content |
|---|---|
| `alert.json` | `id`, `service`, `symptom`, `started_at`, `severity` |
| `logs.jsonl` | one JSON object per line: `ts`, `level`, `service`, `message` |
| `metrics.json` | `{ "<metric>": [ { "ts": "...", "value": 1.2 } ] }` |
| `deploys.json`, `commits.json`, `traces.json` | changes, commits, spans plus a dependency map (copy an existing one) |
| `runbooks/*.md` | optional runbooks and postmortems |
| `script.json` | the recorded model turns for `--offline`: a list of steps, each a list of `{tool, input}` calls, ending in a `submit_report` call that cites evidence IDs |

Then add `{ "incident": "inc-004", "expectedKeywords": ["..."] }` to `evals/cases.json` and run `eval --offline --update-baseline`. Fixtures should include a mix: bad deploy, resource exhaustion, config or flag change, dependency outage, and a "no clear cause" case.

**Learn from real outcomes.** After a human finds the true root cause:

```bash
agent feedback inc-001 --rating down --root-cause "actual cause in plain words"
agent eval --include-feedback        # feedback with a root cause becomes extra eval cases
```

## 9. Rolling out safely

1. **Offline eval is green** in CI.
2. **Shadow mode.** For real incidents, run the agent beside the humans. It never notifies:
   ```bash
   agent shadow inc-2041 --human-rca notes/inc-2041-rca.md
   ```
   It prints whether the agent agrees with the human root cause (keyword overlap) and writes the report and comparison to `runs/shadow/`.
3. **Watch the dashboard:**
   ```bash
   agent stats
   ```
   Shows runs, concluded percentage, average steps, estimated cost per run, wall time and tool error rate by tool.
4. **Go/no-go.** Success bar: at least 70% agreement with the human RCA and zero ungrounded citations (see [spec.md](spec.md)). Then use the checklist in [runbook.md](runbook.md). That review is a human decision.

## 10. Configuration reference

### Layers and environments

This is standard .NET configuration, bound to typed options (`IOptions<T>`) and validated at startup. Layers, lowest to highest (a later layer overrides an earlier one key by key):

1. `appsettings.json`: safe base, everything on fixtures.
2. `appsettings.<Env>.json`: the selected environment (checked in, no secrets).
3. `appsettings.local.json`: your machine only (gitignored).
4. **Environment variables.** They win over every file. If a variable is absent, the value comes from the files.

Pick the environment with `--env Staging` (or `--environment Staging`) or `DOTNET_ENVIRONMENT=Staging`. With none selected, only the base file is used. Names may contain letters and digits only. The active environment is printed at startup (`env: Staging`).

| File | Purpose |
|---|---|
| `appsettings.Development.json` | Fixtures only, cost cap 0.25 USD. Safe on a laptop and in CI. |
| `appsettings.Staging.json` | Live Loki, Prometheus, Tempo and GitHub on `*.staging.internal` placeholder hosts. Use for shadow mode. |
| `appsettings.Production.json` | Same shape on `*.prod.internal`, tighter caps: 15 steps, 0.5 USD, 30 tool calls per minute. |

Before first use, replace the placeholder hostnames, the `your-org/...` repository names and the metric queries in the Staging and Production files with yours. Files merge key by key, so an environment file only needs the keys that differ. Note that dictionary keys (`Queries`, `Repos`) merge too.

```bash
agent serve --env Staging
DOTNET_ENVIRONMENT=Production agent serve        # same, for containers
Agent__MaxSteps=10 agent investigate inc-001 --env Staging   # one-off override
```

### Settings

Environment variable names use `__` (double underscore) where the key has a `:`. For example `Agent:MaxSteps` is `Agent__MaxSteps`. Every key below can be set in any appsettings file or by environment variable.

| Key | Default |
|---|---|
| `Agent:MaxSteps` | 20 |
| `Agent:MaxTokens` | 200000 |
| `Agent:MaxCostUsd` | 1.0 |
| `Agent:InputPricePerMTok` | 0 (used for cost estimates; 3 in Staging and Production for the default Anthropic model) |
| `Agent:OutputPricePerMTok` | 0 (15 in Staging and Production) |
| `Agent:MaxToolCallsPerMinute` | 60 |
| `Agent:Port` | 8088 |
| `Agent:SharedSecret` | none (secret) |
| `Llm:Provider` | `Ollama` (or `Anthropic`) |
| `Ollama:BaseUrl` | `http://localhost:11434/` |
| `Ollama:Model` | `qwen2.5:7b` |
| `Ollama:Temperature` | 0 |
| `Ollama:TimeoutSeconds` | 120 |
| `Anthropic:ApiKey` | none (secret, empty in checked-in files) |
| `Anthropic:BaseUrl` | `https://api.anthropic.com/` |
| `Anthropic:Version` | `2023-06-01` |
| `Anthropic:Model` | `claude-sonnet-5-5` |
| `Slack:WebhookUrl` | none (secret); unset prints reports to the terminal |
| `Backends:<Tool>:Type` | `fixture`. `<Tool>` is `Logs`, `Metrics`, `Traces`, `Changes` or `Commits` |
| `Backends:<Tool>:Url`, `Index`, `Token`, `Queries:<name>`, `Repos:<service>`, `Fields:<name>` | none (`Token` is a secret) |
| `Backends:RunbooksDir` | `.` (folder containing a `runbooks/` subfolder, for live runs) |

Invalid settings fail at startup with exit code 2 and a message naming the key (for example `Backends:Logs:Url is required for type 'loki'.`).

**Secrets** (`Anthropic:ApiKey`, `Slack:WebhookUrl`, `Agent:SharedSecret`, every `Backends:*:Token`) are ordinary keys, so they could be put in a file, but do not commit them. Set them by environment variable, or put them in `appsettings.local.json`.

**Migrating from the earlier layout.** Keys moved under sections and the old variable names no longer work. `Agent:Model` is gone: the model is `Ollama:Model` or `Anthropic:Model`. Old names: `ANTHROPIC_API_KEY` is now `Anthropic__ApiKey`, `SLACK_WEBHOOK_URL` is `Slack__WebhookUrl`, `INCIDENT_AGENT_SECRET` is `Agent__SharedSecret`, `INCIDENT_AGENT_PORT` is `Agent__Port`, `INCIDENT_AGENT_ENV` is `DOTNET_ENVIRONMENT`, and `LOKI_TOKEN`, `ELASTIC_API_KEY`, `PROMETHEUS_TOKEN`, `TEMPO_TOKEN`, `JAEGER_TOKEN`, `GITHUB_TOKEN` are `Backends__<Tool>__Token`.

## 11. Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `Anthropic:ApiKey is not set`, exit 2 | `Llm:Provider` is Anthropic: export `Anthropic__ApiKey`, add `--offline`, or switch to `Ollama`. |
| `Cannot reach Ollama at ...`, exit 3 | Start `ollama serve` and `ollama pull <Ollama:Model>`, or fix `Ollama:BaseUrl`. |
| `Invalid configuration: Backends:X:Url is required` | A live `Type` was set without a `Url` (or `Index` / `Queries` for elastic / prometheus). |
| `Tool 'query_logs' failed: backend returned HTTP 401/403` | Wrong or missing `Backends__<Tool>__Token`, or the token lacks read access. The agent only shows the status code, never the response body. |
| `Invalid service: ...` | The service name has characters outside letters, digits, `-`, `_`, `.`. This is deliberate protection against query injection. |
| `Unknown metric` | The name is not in `Backends:Metrics:Queries`. The error lists the valid names. |
| `No repository mapped for service ...` | Add it to `Backends:Changes:Repos`. |
| `timed out` | A tool call exceeded 15 s. Narrow the window or the filter. |
| `Rate limit exceeded` | More than `Agent:MaxToolCallsPerMinute` calls in a minute. |
| Report is `inconclusive` | Read `Stopped:` in the report: step, token or cost budget, stuck loop, or uncited claims. Open the trace (below). |
| `A data source is set to 'fixture' but there is no fixture folder` | With `serve` and a webhook payload there is no fixture folder, so set a live backend for every data tool. |
| Output cut with `[truncated N chars]` | Tool output is capped at 8000 characters. Ask for fewer lines or a narrower window. |

**Traces.** Every run writes `runs/<id>-<time>.jsonl`: one JSON object per line with `ts`, `type` and `data` (start, each model step, each tool call and result, end). To debug a bad report, read it from the top and find the first step where the agent went wrong. Fix the prompt, tool description or fixture and add an eval case so it stays fixed. Traces are redacted but may still hold sensitive context, so do not commit them (`runs/` is gitignored).

## 12. Safety model

| Guard | What it does |
|---|---|
| Tool allowlist | Only registered tools run. Unknown tool names are rejected. |
| Read-only adapters | Live adapters only query. The model never supplies URLs, hosts, PromQL or raw LogQL, and identifiers are validated. |
| Approval gate | Actions need `--allow-actions` and a human yes for each call. |
| Redaction | Secrets, emails, bearer tokens and card-like numbers are masked in tool output, traces and reports. |
| Untrusted-data wrapping | Tool output is wrapped so instructions inside logs are treated as data, not commands. |
| Evidence validation | Findings must cite evidence IDs that were actually issued. |
| Budgets | Steps, tokens, cost, repeated-call detection, per-call timeout, tool-call rate limit, output cap, per-run cache. |

## 13. Limitations

- Live-model quality has not been measured yet. The 3/3 offline score replays fixed scripts, so it proves the harness works and says nothing about how the model investigates. Run `eval` once with an API key, then use shadow mode on real incidents.
- The live adapters are tested against stubs and a fake local server, not your real systems. Try them on staging first and expect small fixes to response handling.
- Loki substring matching is case-sensitive, and the Loki level filter matches the log line text rather than a label. GitHub commits come without file lists.
- Action tools are simulated. Subagents are not implemented (task 4.4 in [TASKS.md](TASKS.md)): the agent is a single loop.
- OTLP is covered through Tempo or Jaeger queries. The agent does not itself export OTLP traces.

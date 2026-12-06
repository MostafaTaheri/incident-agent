# Incident Agent

A .NET 10 agent that investigates production incidents. Given an incident, it queries logs, metrics, traces, recent changes and runbooks through guarded read-only tools, then writes a report in which every finding cites evidence it actually retrieved.

The project is about the harness around the model: tools, guardrails, budgets, evals and traces. The model is a replaceable part.

## Quick start

Needs the .NET 10 SDK. No model, API key or network is needed for these.

```bash
dotnet build
dotnet test

# Replay a recorded investigation from fixtures/inc-001/script.json
dotnet run --project src/IncidentAgent.Cli -- investigate inc-001 --offline

# Regression gate: offline eval compared with evals/baseline.json
dotnet run --project src/IncidentAgent.Cli -- eval --offline --check-baseline
```

Progress goes to stderr and the report to stdout. Each run also writes a JSONL trace under `runs/`.

## Commands

| Command | Purpose |
|---|---|
| `investigate <id> [--format md\|slack\|ticket] [--allow-actions] [--trace <file>]` | Investigate one incident and print the report. |
| `eval [--cases <file>] [--include-feedback] [--save] [--check-baseline] [--update-baseline]` | Score the agent on `evals/cases.json`. |
| `serve` | Receive `POST /alert` on localhost and post the report to Slack (or print it). |
| `shadow <id> --human-rca <file>` | Run without notifying and compare with a human root-cause analysis. |
| `feedback <id> --rating up\|down [--root-cause "<text>"]` | Record feedback that can become an eval case. |
| `stats [--runs <dir>]` | Dashboard built from run traces. |

Common flags: `--env <Development|Staging|Production>`, `--fixtures <dir>`, `--offline`, `--model <id>`.

Exit codes: 0 concluded, 1 usage or eval failure, 2 configuration error, 3 inconclusive or the model call failed.

## Model providers

`Llm:Provider` selects the model.

- **Ollama** (default): a local model, no key. Run `ollama serve` and `ollama pull qwen2.5:7b`, then `investigate inc-001`. Small models can call tools or cite evidence poorly, so use offline eval as the regression gate.
- **Anthropic**: set `Llm:Provider` to `Anthropic` and supply the key as `Anthropic__ApiKey`. Staging and Production use this.
- `--offline` replays fixture scripts and needs neither.

## Configuration

Standard .NET configuration bound to options classes (`IOptions<T>`) and validated at startup. Later layers override earlier ones:

1. `appsettings.json`
2. `appsettings.<Env>.json` (the environment comes from `--env` or `DOTNET_ENVIRONMENT`; with neither, only the base file is read)
3. `appsettings.local.json` (git-ignored, for your own overrides)
4. Environment variables as `Section__Key`

| Setting | Meaning |
|---|---|
| `Llm__Provider` | `Ollama` or `Anthropic` |
| `Ollama__BaseUrl`, `Ollama__Model` | Local server and model |
| `Anthropic__ApiKey`, `Anthropic__Model` | Key (never put it in a file) and model |
| `Agent__MaxSteps`, `Agent__MaxTokens`, `Agent__MaxCostUsd` | Run budgets |
| `Agent__Port`, `Agent__SharedSecret` | Alert listener and its `X-Agent-Secret` header |
| `Slack__WebhookUrl` | Where `serve` posts reports |
| `Backends__Logs__Type`, `Backends__Logs__Url`, … | `fixture` (default) or a live adapter: Loki, Elasticsearch, Prometheus, Tempo, Jaeger, GitHub |

Bad settings stop the program at startup with a message naming the key. The full reference is in section 10 of [docs/GUIDE.md](docs/GUIDE.md).

## Safety

- Tool allowlist; live adapters are read-only and the model never supplies URLs or raw queries.
- Actions need `--allow-actions` and a human yes for each call.
- Secrets, emails and tokens are redacted in tool output, traces and reports.
- Tool output is wrapped as untrusted data, so instructions inside logs are not followed.
- Findings must cite evidence IDs that were actually issued.
- Budgets for steps, tokens and cost, plus repeat detection, timeouts and a tool-call rate limit.

## Layout

```
src/IncidentAgent.Core   agent loop, tools, harness guards, LLM clients, config, evals
src/IncidentAgent.Cli    command-line entry point
tests/                   xUnit tests (no network)
fixtures/                recorded incidents: data and an offline model script
evals/                   cases and the baseline
docs/                    guide, runbook, spec, task list, failure analysis
appsettings*.json        settings per environment
```

## Status and limits

- Verified: build, 69 tests, the offline eval gate, and configuration and error paths.
- Not yet run against a real Ollama or Anthropic model, or against live Loki, Prometheus, Tempo, Jaeger, Elasticsearch, GitHub or Slack.
- Hostnames, repositories and queries in the Staging and Production files are placeholders.

## Documentation

- [docs/GUIDE.md](docs/GUIDE.md): how to use it, configuration reference, troubleshooting
- [docs/runbook.md](docs/runbook.md): operating it
- [docs/spec.md](docs/spec.md) and [docs/TASKS.md](docs/TASKS.md): design and task list
- [docs/failure-analysis.md](docs/failure-analysis.md): known failure modes

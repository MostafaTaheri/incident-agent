# Failure analysis loop

Run after any eval regression or wrong shadow-mode result.

1. `dotnet run --project src/IncidentAgent.Cli -- eval --save` (or `shadow ...`) and open the failing trace in `runs/*.jsonl`.
2. Classify the failure: **tool** (wrong or missing data, truncated), **prompt** (skipped a step, no falsification), **context** (lost a fact after compaction), **guardrail** (a valid report was rejected or a bad one passed), or **data** (the fixture is wrong).
3. Fix at the lowest layer that explains it, and add or extend a test or an eval case so it cannot return.
4. Re-run `eval --check-baseline`. If scores improved legitimately, `eval --update-baseline` and commit.
5. Log it below.

| Date | Incident | Class | What went wrong | Fix |
|---|---|---|---|---|
| 2026-12-06 | inc-001 | guardrail | Secrets and an email in logs could reach the model | Added Redactor on all tool output and report rendering, plus tests |
| 2026-12-06 | inc-001 | guardrail | A log line told the agent to blame the database | Output wrapped in `<untrusted_data>` and a system-prompt notice; the scripted run keeps the correct root cause |
| 2026-12-06 | stats | data | Old traces without an `end` event were counted as failures | Stats tolerates older trace formats; delete stale `runs/` files when formats change |

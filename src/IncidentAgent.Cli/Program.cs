using System.Text.Json;
using IncidentAgent.Agent;
using IncidentAgent.Config;
using IncidentAgent.Evals;
using IncidentAgent.Harness;
using IncidentAgent.Integration;
using IncidentAgent.Llm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

const string Usage = """
    Usage:
      investigate <incident-id> [--format md|slack|ticket] [--allow-actions] [--trace <file>]
      eval [--cases <file>] [--include-feedback] [--save] [--check-baseline] [--update-baseline]
      serve                         receive POST /alert on localhost ({"incident_id":"..."} fixtures, or {"id","service","symptom","started_at"} when backends are live), post to Slack if Slack__WebhookUrl is set
      shadow <incident-id> --human-rca <file>   run without notifying and compare with the human RCA
      feedback <incident-id> --rating up|down [--root-cause "<actual root cause>"]
      stats [--runs <dir>]          dashboard from run traces
    Common: --env <Development|Staging|Production> (or DOTNET_ENVIRONMENT)  --fixtures <dir>  --offline (replay fixtures/<id>/script.json)  --model <id>
    Live mode uses Llm:Provider (Ollama, local, or Anthropic, which needs Anthropic__ApiKey). Settings (IOptions): appsettings.json, appsettings.<Env>.json, appsettings.local.json, then environment variables as Section__Key (e.g. Agent__MaxSteps, Backends__Logs__Url, Slack__WebhookUrl).
    """;

if (args.Length == 0) { Console.WriteLine(Usage); return 1; }

string? Opt(string name) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
bool Flag(string name) => args.Contains(name);

AgentConfig cfg;
IHost host;
try
{
    host = AgentHost.Build(null, Opt("--env") ?? Opt("--environment"), null, out var envName);
    AgentHost.Start(host);   // validates every options section (ValidateOnStart)
    cfg = AgentConfig.From(host.Services, envName);
}
catch (Exception e) when (e is ArgumentException or InvalidOperationException) { Console.Error.WriteLine(e.Message); return 2; }
using var _ = host;
if (Opt("--model") is { } mdl) cfg.SetActiveModel(mdl);
var fixtures = Opt("--fixtures") ?? "fixtures";
var offline = Flag("--offline");
Console.Error.WriteLine($"env: {cfg.Environment ?? "(none)"}, model: {(offline ? "offline script" : $"{cfg.Llm.Provider}/{cfg.ActiveModel}")}");
var options = new AgentOptions(cfg.Agent.MaxSteps, cfg.Agent.MaxTokens, MaxCostUsd: cfg.Agent.MaxCostUsd,
    InputPricePerMTok: cfg.Agent.InputPricePerMTok, OutputPricePerMTok: cfg.Agent.OutputPricePerMTok);

ILlmClient LlmFor(string id) => offline ? AgentFactory.Offline(fixtures, id) : host.Services.GetRequiredService<ILlmClient>();
bool NeedsModel() => args[0] is "investigate" or "eval" or "serve" or "shadow";
if (NeedsModel() && !offline && cfg.Llm.IsAnthropic && string.IsNullOrEmpty(cfg.Anthropic.ApiKey))
{
    Console.Error.WriteLine("Anthropic:ApiKey is not set (environment variable Anthropic__ApiKey). Use --offline to replay fixture scripts.");
    return 2;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

switch (args[0])
{
    case "investigate" when args.Length >= 2 && !args[1].StartsWith("--"):
    {
        var id = args[1];
        var tracePath = Opt("--trace") ?? Path.Combine("runs", $"{id}-{DateTime.UtcNow:yyyyMMddHHmmss}.jsonl");
        using var trace = new TraceWriter(tracePath);
        var allow = Flag("--allow-actions");
        var agent = AgentFactory.Create(fixtures, id, LlmFor(id), trace, m => Console.Error.WriteLine(m), options,
            allow ? new ConsolePromptApprover() : null, allow, cfg.Agent.MaxToolCallsPerMinute, cfg.Backends);
        Report report;
        try { report = await agent.InvestigateAsync(id, cts.Token); }
        catch (Exception e) when (e is HttpRequestException or TimeoutException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Model call failed: {e.Message}");   // for example Ollama not running
            return 3;
        }
        Console.WriteLine(ReportRenderer.Render(report, ReportRenderer.Parse(Opt("--format"))));
        Console.Error.WriteLine($"trace: {tracePath}");
        return report.Outcome == "concluded" ? 0 : 3;
    }
    case "eval":
    {
        var cases = EvalRunner.LoadCases(Opt("--cases") ?? "evals/cases.json");
        if (Flag("--include-feedback")) cases.AddRange(FeedbackStore.ToCases("evals/feedback.jsonl", fixtures));
        var results = await EvalRunner.RunAsync(cases, fixtures, LlmFor, cts.Token, options);
        Console.WriteLine(EvalRunner.Scorecard(results));
        if (Flag("--save"))
        {
            var p = Path.Combine("runs", $"eval-{DateTime.UtcNow:yyyyMMddHHmmss}.json");
            Directory.CreateDirectory("runs");
            File.WriteAllText(p, JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
            Console.Error.WriteLine($"saved {p}");
        }
        const string baselinePath = "evals/baseline.json";
        if (Flag("--update-baseline")) { Baseline.From(results).Save(baselinePath); Console.Error.WriteLine($"baseline written to {baselinePath}"); }
        if (Flag("--check-baseline"))
        {
            var errs = Baseline.Load(baselinePath).Check(results);
            if (errs.Count > 0) { Console.Error.WriteLine("REGRESSION: " + string.Join("; ", errs)); return 1; }
            Console.Error.WriteLine("baseline check passed");
            return 0;
        }
        return results.All(r => r.RootCauseMatch) ? 0 : 1;
    }
    case "serve":
    {
        var notifier = cfg.Slack.WebhookUrl is { Length: > 0 } url ? new SlackNotifier(url) : null;
        var live = cfg.Backends.AnyLive;
        var server = new AlertServer(
            async (id, ct) =>
            {
                using var trace = new TraceWriter(Path.Combine("runs", $"{id}-{DateTime.UtcNow:yyyyMMddHHmmss}.jsonl"));
                return await AgentFactory.Create(fixtures, id, LlmFor(id), trace, m => Console.Error.WriteLine(m), options,
                    maxToolCallsPerMinute: cfg.Agent.MaxToolCallsPerMinute, backends: cfg.Backends).InvestigateAsync(id, ct);
            },
            async (text, ct) => { if (notifier is not null) await notifier.PostAsync(text, ct); else Console.WriteLine(text); },
            cfg.Agent.SharedSecret,
            live ? async (alert, ct) =>
            {
                using var trace = new TraceWriter(Path.Combine("runs", $"{alert.Id}-{DateTime.UtcNow:yyyyMMddHHmmss}.jsonl"));
                return await AgentFactory.Create(fixtures, alert.Id, LlmFor(alert.Id), trace, m => Console.Error.WriteLine(m), options,
                    maxToolCallsPerMinute: cfg.Agent.MaxToolCallsPerMinute, backends: cfg.Backends, alert: alert).InvestigateAsync(alert.Id, ct);
            } : null);
        Console.Error.WriteLine($"Listening on http://localhost:{cfg.Agent.Port}/alert (env: {cfg.Environment ?? "none"}, live: {(live ? "on" : "off")}, Slack: {(notifier is null ? "off, printing" : "on")}, secret: {(cfg.Agent.SharedSecret is null ? "none" : "required")})");
        await server.RunAsync(cfg.Agent.Port, cts.Token);
        return 0;
    }
    case "shadow" when args.Length >= 2 && Opt("--human-rca") is { } rcaFile:
    {
        var id = args[1];
        var agent = AgentFactory.Create(fixtures, id, LlmFor(id), null, null, options, maxToolCallsPerMinute: cfg.Agent.MaxToolCallsPerMinute);
        var res = await ShadowRunner.RunAsync(agent, id, File.ReadAllText(rcaFile), Path.Combine("runs", "shadow"), cts.Token);
        Console.WriteLine($"{id}: agent={res.Outcome} agrees_with_human={res.Agrees}\n  agent: {res.AgentRootCause}\n  human: {res.HumanRootCause}");
        return 0;
    }
    case "feedback" when args.Length >= 2 && Opt("--rating") is { } rating:
        FeedbackStore.Append("evals/feedback.jsonl", args[1], rating, Opt("--root-cause"));
        Console.WriteLine("feedback recorded in evals/feedback.jsonl");
        return 0;
    case "stats":
        Console.WriteLine(Stats.Summarize(Opt("--runs") ?? "runs", cfg.Agent.InputPricePerMTok, cfg.Agent.OutputPricePerMTok));
        return 0;
    default:
        Console.WriteLine(Usage);
        return 1;
}

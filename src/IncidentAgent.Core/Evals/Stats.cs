using System.Text;
using System.Text.Json;

namespace IncidentAgent.Evals;

/// <summary>Text dashboard built from run traces (runs/*.jsonl): success rate, cost, latency, tool error rates.</summary>
public static class Stats
{
    // Case-insensitive property lookup so traces from older versions still load.
    private static JsonElement P(JsonElement e, string name) =>
        e.EnumerateObject().First(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Value;

    public static string Summarize(string runsDir, double inPrice = 3, double outPrice = 15)
    {
        if (!Directory.Exists(runsDir)) return "No runs directory.";
        var files = Directory.GetFiles(runsDir, "*.jsonl");
        if (files.Length == 0) return "No runs yet.";
        int runs = 0, concluded = 0, steps = 0; double cost = 0, latency = 0;
        var tools = new Dictionary<string, (int Calls, int Errors)>();
        foreach (var f in files)
        {
            DateTimeOffset? first = null, last = null; var outcome = ""; int runSteps = 0; long inTok = 0, outTok = 0;
            foreach (var line in File.ReadLines(f).Where(l => l.Trim().Length > 0))
            {
                using var d = JsonDocument.Parse(line);
                var r = d.RootElement;
                var ts = r.GetProperty("ts").GetDateTimeOffset(); first ??= ts; last = ts;
                var data = r.GetProperty("data");
                switch (r.GetProperty("type").GetString())
                {
                    case "model": runSteps++; inTok += P(data, "inputTokens").GetInt64(); outTok += P(data, "outputTokens").GetInt64(); break;
                    case "tool":
                        var n = P(data, "name").GetString()!;
                        var c = tools.GetValueOrDefault(n);
                        tools[n] = (c.Calls + 1, c.Errors + (P(data, "isError").GetBoolean() ? 1 : 0));
                        break;
                    case "end": outcome = P(data, "outcome").GetString() ?? ""; break;
                }
            }
            runs++; steps += runSteps; if (outcome == "concluded") concluded++;
            cost += inTok / 1e6 * inPrice + outTok / 1e6 * outPrice;
            if (first is not null && last is not null) latency += (last.Value - first.Value).TotalSeconds;
        }
        var sb = new StringBuilder();
        sb.AppendLine($"Runs: {runs}   Concluded: {concluded} ({100.0 * concluded / runs:0}%)   Avg steps: {(double)steps / runs:0.0}");
        sb.AppendLine($"Est. cost: ${cost:0.####} total, ${cost / runs:0.####} per run   Avg wall time: {latency / runs:0.0}s");
        sb.AppendLine("Tool calls / error rate:");
        foreach (var (n, c) in tools.OrderByDescending(t => t.Value.Calls))
            sb.AppendLine($"  {n,-16} {c.Calls,4} calls  {(c.Calls == 0 ? 0 : 100.0 * c.Errors / c.Calls):0}% errors");
        return sb.ToString().TrimEnd();
    }
}

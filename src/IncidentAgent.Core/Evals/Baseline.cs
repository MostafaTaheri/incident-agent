using System.Text.Json;

namespace IncidentAgent.Evals;

/// <summary>Regression gate: accuracy must not drop and average steps must not blow up.</summary>
public sealed record Baseline(double MinAccuracy, double MaxAvgSteps)
{
    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static Baseline From(IReadOnlyList<EvalResult> rs) => new(
        rs.Count == 0 ? 0 : (double)rs.Count(r => r.RootCauseMatch) / rs.Count,
        rs.Count == 0 ? 0 : Math.Ceiling(rs.Average(r => r.Steps) * 1.25 * 10) / 10);

    public static Baseline Load(string path) => JsonSerializer.Deserialize<Baseline>(File.ReadAllText(path), Opts)!;
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Opts));

    public IReadOnlyList<string> Check(IReadOnlyList<EvalResult> rs)
    {
        var cur = From(rs);
        var errs = new List<string>();
        if (cur.MinAccuracy + 1e-9 < MinAccuracy) errs.Add($"accuracy {cur.MinAccuracy:P0} < baseline {MinAccuracy:P0}");
        var avg = rs.Count == 0 ? 0 : rs.Average(r => r.Steps);
        if (avg > MaxAvgSteps + 1e-9) errs.Add($"avg steps {avg:0.0} > baseline max {MaxAvgSteps:0.0}");
        return errs;
    }
}

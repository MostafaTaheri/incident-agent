using System.Text.Json;

namespace IncidentAgent.Evals;

public sealed record FeedbackEntry(DateTimeOffset At, string Incident, string Rating, string? RootCause);

public static class FeedbackStore
{
    public static void Append(string path, string incident, string rating, string? rootCause)
    {
        if (rating is not ("up" or "down")) throw new ArgumentException("rating must be 'up' or 'down'");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.AppendAllText(path, JsonSerializer.Serialize(new FeedbackEntry(DateTimeOffset.UtcNow, incident, rating, rootCause)) + "\n");
    }

    /// <summary>Feedback with an "actual root cause" becomes an eval case (if fixtures exist for that incident).</summary>
    public static List<EvalCase> ToCases(string path, string fixtures)
    {
        if (!File.Exists(path)) return [];
        return File.ReadAllLines(path).Where(l => l.Trim().Length > 0)
            .Select(l => JsonSerializer.Deserialize<FeedbackEntry>(l)!)
            .Where(e => !string.IsNullOrWhiteSpace(e.RootCause) && Directory.Exists(Path.Combine(fixtures, e.Incident)))
            .Select(e => new EvalCase(e.Incident, Keywords.From(e.RootCause!)))
            .Where(c => c.ExpectedKeywords.Length > 0).ToList();
    }
}

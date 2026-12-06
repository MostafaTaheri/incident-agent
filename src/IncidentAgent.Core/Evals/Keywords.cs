using System.Text.RegularExpressions;

namespace IncidentAgent.Evals;

public static partial class Keywords
{
    [GeneratedRegex(@"[A-Za-z0-9_.\-]+")] private static partial Regex Word();

    /// <summary>Up to 3 distinctive tokens (length >= 6) from a human-written root cause.</summary>
    public static string[] From(string rootCause) =>
        Word().Matches(rootCause).Select(m => m.Value.Trim('.', '-').ToLowerInvariant())
            .Where(w => w.Length >= 6).Distinct().OrderByDescending(w => w.Length).Take(3).ToArray();

    public static bool Matches(string text, IEnumerable<string> keywords) =>
        keywords.All(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));
}

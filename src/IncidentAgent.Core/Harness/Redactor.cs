using System.Text.RegularExpressions;

namespace IncidentAgent.Harness;

/// <summary>Masks secrets and PII before tool output reaches the model or a report.</summary>
public static partial class Redactor
{
    [GeneratedRegex(@"\b[\w.+-]+@[\w-]+\.[\w.-]+\b")] private static partial Regex Email();
    [GeneratedRegex(@"\b(sk|pk|ghp|xox[bap]|AKIA)[-_A-Za-z0-9]{12,}\b")] private static partial Regex Token();
    [GeneratedRegex(@"(?i)\b(password|passwd|secret|api[_-]?key|token|authorization)\b(\s*[:=]\s*)(""?)[^\s"",;]+", RegexOptions.None)] private static partial Regex KeyValue();
    [GeneratedRegex(@"(?i)bearer\s+[A-Za-z0-9._~+/=-]{8,}")] private static partial Regex Bearer();
    [GeneratedRegex(@"\b(?:\d[ -]?){13,16}\b")] private static partial Regex Card();

    public static string Redact(string s)
    {
        s = Email().Replace(s, "[REDACTED_EMAIL]");
        s = Bearer().Replace(s, "Bearer [REDACTED]");
        s = Token().Replace(s, "[REDACTED_TOKEN]");
        s = KeyValue().Replace(s, m => $"{m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value}[REDACTED]");
        s = Card().Replace(s, "[REDACTED_NUMBER]");
        return s;
    }
}

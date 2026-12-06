using System.Text.RegularExpressions;

namespace IncidentInvestigator.Harness.Guardrails;

/// <summary>Removes secrets and PII from text before it is stored, shown to a model, or reported.</summary>
public static partial class Redactor
{
    public const string Mask = "[REDACTED]";

    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;
        var s = text;
        s = PrivateKey().Replace(s, Mask);
        s = Jwt().Replace(s, Mask);
        s = Bearer().Replace(s, "Bearer " + Mask);
        s = AwsKey().Replace(s, Mask);
        s = KeyValueSecret().Replace(s, m => m.Groups["k"].Value + m.Groups["sep"].Value + Mask);
        s = ConnectionPassword().Replace(s, m => m.Groups["k"].Value + "=" + Mask);
        s = Email().Replace(s, Mask);
        s = Ssn().Replace(s, Mask);
        s = Card().Replace(s, m => LuhnValid(m.Value) ? Mask : m.Value);
        return s;
    }

    public static bool ContainsSensitive(string? text) => !string.IsNullOrEmpty(text) && Redact(text) != text;

    private static bool LuhnValid(string raw)
    {
        var digits = raw.Where(char.IsDigit).Select(c => c - '0').ToArray();
        if (digits.Length is < 13 or > 19) return false;
        var sum = 0; var alt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i];
            if (alt) { d *= 2; if (d > 9) d -= 9; }
            sum += d; alt = !alt;
        }
        return sum % 10 == 0;
    }

    [GeneratedRegex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z ]*PRIVATE KEY-----")] private static partial Regex PrivateKey();
    [GeneratedRegex(@"eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{4,}")] private static partial Regex Jwt();
    [GeneratedRegex(@"Bearer\s+[A-Za-z0-9._~+/=-]{8,}", RegexOptions.IgnoreCase)] private static partial Regex Bearer();
    [GeneratedRegex(@"\b(AKIA|ASIA)[A-Z0-9]{16}\b")] private static partial Regex AwsKey();
    [GeneratedRegex(@"(?<k>(?:api[_-]?key|secret|token|passwd|password|pwd|authorization|client[_-]?secret|access[_-]?key)""?)(?<sep>\s*[=:]\s*""?)(?<v>[^\s"",;&]+)", RegexOptions.IgnoreCase)] private static partial Regex KeyValueSecret();
    [GeneratedRegex(@"(?<k>\b(?:Password|Pwd))=[^;""\s]+", RegexOptions.IgnoreCase)] private static partial Regex ConnectionPassword();
    [GeneratedRegex(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}")] private static partial Regex Email();
    [GeneratedRegex(@"\b\d{3}-\d{2}-\d{4}\b")] private static partial Regex Ssn();
    [GeneratedRegex(@"\b(?:\d[ -]?){13,19}\b")] private static partial Regex Card();
}

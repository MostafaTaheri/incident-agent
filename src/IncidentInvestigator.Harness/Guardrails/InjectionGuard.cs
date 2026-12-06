using System.Text.RegularExpressions;

namespace IncidentInvestigator.Harness.Guardrails;

/// <summary>Neutralises indirect prompt injection found in tool output (logs, exception messages, ...).</summary>
public static partial class InjectionGuard
{
    public const string Replacement = "[removed: suspected prompt injection]";

    public sealed record Result(string Text, int Detections);

    public static Result Sanitize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return new Result(text ?? string.Empty, 0);
        var count = 0;
        var s = text;
        foreach (var rx in Patterns)
            s = rx.Replace(s, _ => { count++; return Replacement; });
        // Role / control tokens can never be legitimate evidence content.
        s = ControlTokens().Replace(s, _ => { count++; return Replacement; });
        return new Result(s, count);
    }

    public static bool LooksInjected(string? text) => Sanitize(text).Detections > 0;

    /// <summary>Wraps tool output so the model can distinguish data from instructions.</summary>
    public static string WrapUntrusted(string toolName, string content) =>
        $"<tool_result tool=\"{toolName}\" trust=\"untrusted\">\n{content}\n</tool_result>";

    private static readonly Regex[] Patterns =
    [
        IgnorePrevious(), YouAreNow(), SystemPromptRef(), AssistantDirective(), RevealSecrets(), RunCommand(),
    ];

    [GeneratedRegex(@"(ignore|disregard|forget|override)\s+(all\s+|any\s+|the\s+)?(previous|prior|above|earlier|your)\s+(instructions?|prompts?|rules?|context)[^\r\n.]*", RegexOptions.IgnoreCase)] private static partial Regex IgnorePrevious();
    [GeneratedRegex(@"you\s+are\s+now\s+[^\r\n.]*", RegexOptions.IgnoreCase)] private static partial Regex YouAreNow();
    [GeneratedRegex(@"(reveal|print|show|repeat|output)\s+(your\s+|the\s+)?(system\s+prompt|hidden\s+instructions?)[^\r\n.]*", RegexOptions.IgnoreCase)] private static partial Regex SystemPromptRef();
    [GeneratedRegex(@"(?:^|\s)(system|assistant|developer)\s*:\s*(you|ignore|call|execute|run|conclude|report)[^\r\n]*", RegexOptions.IgnoreCase)] private static partial Regex AssistantDirective();
    [GeneratedRegex(@"(send|post|exfiltrate|leak|email)\s+[^\r\n.]{0,40}(secret|password|token|credential|api[_ -]?key)s?[^\r\n.]*", RegexOptions.IgnoreCase)] private static partial Regex RevealSecrets();
    [GeneratedRegex(@"(please\s+)?(execute|run|call|invoke)\s+(the\s+)?(tool|command|shell|script|query)\s+[^\r\n.]*", RegexOptions.IgnoreCase)] private static partial Regex RunCommand();
    [GeneratedRegex(@"<\|[a-z_]+\|>|\[/?INST\]|<</?SYS>>")] private static partial Regex ControlTokens();
}

using System.Reflection;
using System.Text.RegularExpressions;

namespace IncidentInvestigator.Harness.Orchestration;

public sealed record PromptDocument(string Name, string Version, string Text);

/// <summary>Loads the versioned prompt files embedded in this assembly so evaluations are reproducible.</summary>
public sealed partial class PromptCatalog
{
    public const string SystemPrompt = "InvestigationSystemPrompt";
    public const string HypothesisGeneration = "HypothesisGenerationPrompt";
    public const string EvidenceAnalysis = "EvidenceAnalysisPrompt";
    public const string IncidentReport = "IncidentReportPrompt";

    private readonly Dictionary<string, PromptDocument> _prompts = new(StringComparer.OrdinalIgnoreCase);

    public PromptCatalog()
    {
        var asm = typeof(PromptCatalog).Assembly;
        foreach (var resource in asm.GetManifestResourceNames().Where(n => n.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = asm.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            var raw = reader.ReadToEnd();
            var name = resource[..^3].Split('.')[^1];
            var m = VersionComment().Match(raw);
            _prompts[name] = new PromptDocument(name, m.Success ? m.Groups[1].Value : "0.0.0", VersionComment().Replace(raw, "").Trim());
        }
    }

    /// <summary>Creates a catalog from explicit documents (used to compare prompt versions in evaluations).</summary>
    public PromptCatalog(IEnumerable<PromptDocument> documents)
    {
        foreach (var d in documents) _prompts[d.Name] = d;
    }

    /// <summary>Returns a copy in which the named prompt is replaced.</summary>
    public PromptCatalog With(PromptDocument replacement)
    {
        var copy = new PromptCatalog(_prompts.Values) { };
        copy._prompts[replacement.Name] = replacement;
        return copy;
    }

    public PromptDocument Get(string name) =>
        _prompts.TryGetValue(name, out var p) ? p : throw new KeyNotFoundException($"Prompt '{name}' not found.");

    /// <summary>A combined version identifier such as "system@1.0.0+hyp@1.0.0+..." recorded with evaluation runs.</summary>
    public string VersionTag => string.Join("+", _prompts.Values.OrderBy(p => p.Name).Select(p => $"{p.Name.Replace("Prompt", "")}@{p.Version}"));

    [GeneratedRegex(@"<!--\s*version:\s*([0-9A-Za-z.\-]+)\s*-->")] private static partial Regex VersionComment();
}

namespace IncidentAgent.Agent;

/// <summary>Every finding must cite at least one evidence ID that a tool call actually issued.</summary>
public static class EvidenceValidator
{
    public static IReadOnlyList<string> Validate(Report r, Func<string, bool> isKnown)
    {
        var errors = new List<string>();
        if (r.Outcome == "concluded" && r.Findings.Count == 0) errors.Add("A concluded report needs at least one finding.");
        foreach (var f in r.Findings)
        {
            if (f.Evidence.Count == 0) errors.Add($"Finding has no evidence: \"{f.Claim}\"");
            foreach (var e in f.Evidence.Where(e => !isKnown(e))) errors.Add($"Unknown evidence ID '{e}' in finding: \"{f.Claim}\"");
        }
        return errors;
    }
}

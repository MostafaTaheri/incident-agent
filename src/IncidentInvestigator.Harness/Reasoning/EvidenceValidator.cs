using IncidentInvestigator.Domain.Hypotheses.Enums;
using System.Text.RegularExpressions;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;

namespace IncidentInvestigator.Harness.Reasoning;

public sealed partial class EvidenceValidator : IEvidenceValidator
{
    public ValidationResult ValidateReferences(InvestigationId id, IEnumerable<string> references, IReadOnlyList<Evidence> knownEvidence)
    {
        var issues = new List<ValidationIssue>();
        var byId = knownEvidence.ToLookup(e => e.Id.Value, StringComparer.OrdinalIgnoreCase);
        foreach (var r in references.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var matches = byId[r.Trim()].ToList();
            if (matches.Count == 0)
                issues.Add(new ValidationIssue(ValidationIssueKind.UnknownEvidence, $"Evidence '{r}' does not exist.", r));
            else if (matches.All(m => m.InvestigationId != id))
                issues.Add(new ValidationIssue(ValidationIssueKind.ForeignEvidence, $"Evidence '{r}' belongs to a different investigation.", r));
        }
        return new ValidationResult(issues);
    }

    public ValidationResult ValidateHypothesis(Hypothesis hypothesis, IReadOnlyList<Evidence> knownEvidence)
    {
        var refs = hypothesis.SupportingEvidenceIds.Concat(hypothesis.ContradictingEvidenceIds).Select(e => e.Value).ToList();
        var issues = ValidateReferences(hypothesis.InvestigationId, refs, knownEvidence).Issues.ToList();
        var validSupporting = hypothesis.SupportingEvidenceIds.Count(s => knownEvidence.Any(k => k.Id == s && k.InvestigationId == hypothesis.InvestigationId));
        if (hypothesis.Status == HypothesisStatus.Supported && validSupporting == 0)
            issues.Add(new ValidationIssue(ValidationIssueKind.UnsupportedConclusion,
                $"Hypothesis {hypothesis.Id} is marked Supported but has no valid supporting evidence.", hypothesis.Id.Value));
        if (hypothesis.ConfidenceLevel == ConfidenceLevel.High && validSupporting < 2)
            issues.Add(new ValidationIssue(ValidationIssueKind.UnsupportedConclusion,
                $"Hypothesis {hypothesis.Id} claims high confidence with fewer than two supporting evidence items.", hypothesis.Id.Value));
        return new ValidationResult(issues);
    }

    public ValidationResult ValidateClaim(InvestigationId id, string claim, IReadOnlyList<string> citedEvidence, IReadOnlyList<Evidence> knownEvidence)
    {
        var issues = new List<ValidationIssue>();
        var cited = citedEvidence.Concat(IdPattern().Matches(claim).Select(m => m.Value)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        issues.AddRange(ValidateReferences(id, cited, knownEvidence).Issues);
        var snippet = claim.Length > 80 ? claim[..80] : claim;
        if (!string.IsNullOrWhiteSpace(claim) && cited.Count == 0)
            issues.Add(new ValidationIssue(ValidationIssueKind.UnsupportedClaim,
                AssertsCausation().IsMatch(claim) ? "Causal claim is not backed by any cited evidence." : "Statement cites no evidence.", snippet));
        else if (cited.Count > 0 && AssertsCausation().IsMatch(claim) && !HedgePattern().IsMatch(claim))
            issues.Add(new ValidationIssue(ValidationIssueKind.Interpretation,
                "Statement is an interpretation presented as fact; mark it as a hypothesis or hedge it.", snippet));
        return new ValidationResult(issues);
    }

    [GeneratedRegex(@"\bEV-[0-9a-fA-F]{8}\b")] private static partial Regex IdPattern();
    [GeneratedRegex(@"\b(root cause|caused by|because|due to|resulted from|triggered by|responsible for)\b", RegexOptions.IgnoreCase)] private static partial Regex AssertsCausation();
    [GeneratedRegex(@"\b(likely|probably|possibly|may|might|suggests?|consistent with|appears?|could|hypothes\w+|indicat\w+)\b", RegexOptions.IgnoreCase)] private static partial Regex HedgePattern();
}

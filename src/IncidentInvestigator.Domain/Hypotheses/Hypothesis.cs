using IncidentInvestigator.Domain.Abstractions;
using IncidentInvestigator.Domain.Hypotheses.Enums;

namespace IncidentInvestigator.Domain.Hypotheses;

/// <summary>Identified by (InvestigationId, Id): hypothesis ids such as "H1" repeat across investigations.</summary>
public sealed class Hypothesis : Entity<HypothesisId>, IAggregateRoot
{
    private readonly List<EvidenceId> _supporting = [];
    private readonly List<EvidenceId> _contradicting = [];
    private readonly List<string> _missing = [];

    // For EF Core.
    private Hypothesis() { Description = null!; }

    public Hypothesis(HypothesisId id, InvestigationId investigationId, string description)
    {
        if (string.IsNullOrWhiteSpace(description)) throw new HypothesisArgumentException("Description is required.", nameof(description));
        Id = id; InvestigationId = investigationId; Description = description;
        Status = HypothesisStatus.Proposed; ConfidenceLevel = ConfidenceLevel.Low;
    }

    public InvestigationId InvestigationId { get; private set; }
    public string Description { get; private set; }
    public ConfidenceLevel ConfidenceLevel { get; private set; }
    public HypothesisStatus Status { get; private set; }
    public IReadOnlyList<EvidenceId> SupportingEvidenceIds => _supporting;
    public IReadOnlyList<EvidenceId> ContradictingEvidenceIds => _contradicting;
    public IReadOnlyList<string> MissingEvidence => _missing;

    public void Revise(string description) =>
        Description = string.IsNullOrWhiteSpace(description) ? throw new HypothesisArgumentException("Description is required.", nameof(description)) : description;

    public void AddSupporting(EvidenceId id) { if (!_supporting.Contains(id)) _supporting.Add(id); }
    public void AddContradicting(EvidenceId id) { if (!_contradicting.Contains(id)) _contradicting.Add(id); }
    public void AddMissingEvidence(string what) { if (!string.IsNullOrWhiteSpace(what) && !_missing.Contains(what)) _missing.Add(what); }
    public void SetConfidence(ConfidenceLevel level) => ConfidenceLevel = level;

    /// <summary>Sets status; a hypothesis cannot be Supported without at least one supporting evidence reference.</summary>
    public void SetStatus(HypothesisStatus status)
    {
        if (status == HypothesisStatus.Supported && _supporting.Count == 0)
            throw new HypothesisInvalidOperationException("A hypothesis cannot be Supported without supporting evidence.");
        Status = status;
    }

    public void Refute() => Status = HypothesisStatus.Refuted;
}

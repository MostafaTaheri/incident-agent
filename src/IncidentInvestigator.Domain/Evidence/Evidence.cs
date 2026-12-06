using System.Security.Cryptography;
using System.Text;
using IncidentInvestigator.Domain.Abstractions;
using IncidentInvestigator.Domain.Evidence.Enums;

namespace IncidentInvestigator.Domain.Evidence;

/// <summary>An immutable, provenance-carrying observation collected during one investigation.</summary>
public sealed class Evidence : Entity<EvidenceId>, IAggregateRoot
{
    // For EF Core.
    private Evidence() { Source = null!; ServiceName = null!; Description = null!; SourceReference = null!; DedupKey = null!; }

    public Evidence(EvidenceId id, InvestigationId investigationId, string source, EvidenceType type, string serviceName,
        DateTimeOffset observedAt, DateTimeOffset collectedAt, string description, string sourceReference, string? correlationId = null)
    {
        if (string.IsNullOrWhiteSpace(id.Value)) throw new EvidenceArgumentException("Evidence id is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(source)) throw new EvidenceArgumentException("Source is required.", nameof(source));
        if (string.IsNullOrWhiteSpace(description)) throw new EvidenceArgumentException("Description is required.", nameof(description));
        Id = id; InvestigationId = investigationId; Source = source; Type = type; ServiceName = serviceName;
        ObservedAt = observedAt; CollectedAt = collectedAt; Description = description;
        SourceReference = sourceReference; CorrelationId = correlationId;
        DedupKey = DeduplicationKey();
    }

    public InvestigationId InvestigationId { get; private set; }
    public string Source { get; private set; }
    public EvidenceType Type { get; private set; }
    public string ServiceName { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }
    public DateTimeOffset CollectedAt { get; private set; }
    public string Description { get; private set; }
    public string SourceReference { get; private set; }
    public string? CorrelationId { get; private set; }

    /// <summary>Persisted copy of <see cref="DeduplicationKey"/> backing the unique (investigation, key) index.</summary>
    public string DedupKey { get; private set; }

    /// <summary>Stable hash of what was observed; equal observations (regardless of when collected) share a key.</summary>
    public string DeduplicationKey()
    {
        var raw = $"{Source}|{Type}|{ServiceName}|{ObservedAt.UtcTicks}|{Description}|{SourceReference}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..16];
    }
}

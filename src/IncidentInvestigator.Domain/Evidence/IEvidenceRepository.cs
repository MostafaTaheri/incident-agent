namespace IncidentInvestigator.Domain.Evidence;

public interface IEvidenceRepository
{
    /// <summary>Stores evidence unless an equivalent observation exists; returns the stored (or pre-existing) item. Commits itself so a duplicate race can be resolved.</summary>
    Task<Evidence> AddOrGetExistingAsync(Evidence evidence, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Evidence>> ListAsync(InvestigationId id, CancellationToken cancellationToken = default);
    Task<Evidence?> GetAsync(InvestigationId id, EvidenceId evidenceId, CancellationToken cancellationToken = default);
}

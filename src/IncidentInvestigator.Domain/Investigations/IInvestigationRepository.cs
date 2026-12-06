namespace IncidentInvestigator.Domain.Investigations;

public interface IInvestigationRepository
{
    Task AddAsync(Investigation investigation, CancellationToken cancellationToken = default);
    Task<Investigation?> GetAsync(InvestigationId id, CancellationToken cancellationToken = default);
    Task<Investigation?> GetByIdempotencyKeyAsync(string key, CancellationToken cancellationToken = default);
    Task UpdateAsync(Investigation investigation, CancellationToken cancellationToken = default);

    /// <summary>Retention (TASK-027): hard-deletes completed investigations (and their data) older than the given age. Commits itself.</summary>
    Task<int> PurgeAsync(TimeSpan olderThan, CancellationToken cancellationToken = default);
}

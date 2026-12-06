namespace IncidentInvestigator.Domain.Hypotheses;

public interface IHypothesisRepository
{
    /// <summary>Replaces the stored hypotheses of an investigation with the given set.</summary>
    Task SaveAllAsync(InvestigationId id, IReadOnlyCollection<Hypothesis> hypotheses, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Hypothesis>> ListAsync(InvestigationId id, CancellationToken cancellationToken = default);
}

using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Domain.ToolAudits;
using Microsoft.Extensions.DependencyInjection;
using DomainEvidence = IncidentInvestigator.Domain.Evidence.Evidence;

namespace IncidentInvestigator.Tests.Shared;

/// <summary>
/// Test convenience over <see cref="IInvestigatorUnitOfWork"/>: every call runs in its own scope (like a separate request) and
/// saves, so tests can seed and inspect persisted state without managing scopes or a shared DbContext.
/// </summary>
public sealed class TestStore(IServiceProvider provider) :
    IInvestigationRepository, IEvidenceRepository, IHypothesisRepository, IReportRepository, IToolAuditRepository
{
    private async Task<T> InScope<T>(Func<IInvestigatorUnitOfWork, Task<T>> action, bool save)
    {
        await using var scope = provider.CreateAsyncScope();
        var uow = scope.ServiceProvider.GetRequiredService<IInvestigatorUnitOfWork>();
        var result = await action(uow);
        if (save) await uow.SaveChangesAsync();
        return result;
    }

    private Task InScope(Func<IInvestigatorUnitOfWork, Task> action, bool save) =>
        InScope(async u => { await action(u); return 0; }, save);

    // ---- investigations ----
    public Task AddAsync(Investigation investigation, CancellationToken ct = default) => InScope(u => u.Investigations.AddAsync(investigation, ct), true);
    public Task<Investigation?> GetAsync(InvestigationId id, CancellationToken ct = default) => InScope(u => u.Investigations.GetAsync(id, ct), false);
    public Task<Investigation?> GetByIdempotencyKeyAsync(string key, CancellationToken ct = default) => InScope(u => u.Investigations.GetByIdempotencyKeyAsync(key, ct), false);
    public Task UpdateAsync(Investigation investigation, CancellationToken ct = default) => InScope(u => u.Investigations.UpdateAsync(investigation, ct), true);
    public Task<int> PurgeAsync(TimeSpan olderThan, CancellationToken ct = default) => InScope(u => u.Investigations.PurgeAsync(olderThan, ct), false);

    // ---- evidence ----
    public Task<DomainEvidence> AddOrGetExistingAsync(DomainEvidence evidence, CancellationToken ct = default) => InScope(u => u.Evidence.AddOrGetExistingAsync(evidence, ct), false);
    public Task<IReadOnlyList<DomainEvidence>> ListAsync(InvestigationId id, CancellationToken ct = default) => InScope(u => u.Evidence.ListAsync(id, ct), false);
    public Task<DomainEvidence?> GetAsync(InvestigationId id, EvidenceId evidenceId, CancellationToken ct = default) => InScope(u => u.Evidence.GetAsync(id, evidenceId, ct), false);

    // ---- hypotheses ----
    public Task SaveAllAsync(InvestigationId id, IReadOnlyCollection<Hypothesis> hypotheses, CancellationToken ct = default) => InScope(u => u.Hypotheses.SaveAllAsync(id, hypotheses, ct), true);
    Task<IReadOnlyList<Hypothesis>> IHypothesisRepository.ListAsync(InvestigationId id, CancellationToken ct) => InScope(u => u.Hypotheses.ListAsync(id, ct), false);

    // ---- reports ----
    public Task SaveAsync(IncidentReport report, string markdown, CancellationToken ct = default) => InScope(u => u.Reports.SaveAsync(report, markdown, ct), true);
    Task<StoredReport?> IReportRepository.GetAsync(InvestigationId id, CancellationToken ct) => InScope(u => u.Reports.GetAsync(id, ct), false);

    // ---- tool audit ----
    public Task AddAsync(ToolAuditEntry entry, CancellationToken ct = default) => InScope(u => u.ToolAudits.AddAsync(entry, ct), true);
    Task<IReadOnlyList<ToolAuditEntry>> IToolAuditRepository.ListAsync(InvestigationId id, CancellationToken ct) => InScope(u => u.ToolAudits.ListAsync(id, ct), false);
}

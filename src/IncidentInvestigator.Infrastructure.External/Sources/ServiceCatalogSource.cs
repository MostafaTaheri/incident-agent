using IncidentInvestigator.Domain.Messages;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Extensions.Options;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.Sources;

public sealed class ServiceCatalogSource(IOptions<ServiceCatalogOptions> options, TimeProvider time) : IInfrastructureSource
{
    public bool Supports(string kind) => kind == "dependencies" && options.Value.Dependencies.Count > 0;

    public Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery q, CancellationToken ct)
    {
        var deps = options.Value.Dependencies;
        var now = time.GetUtcNow();
        var list = new List<InfraObservation>();
        if (deps.TryGetValue(q.Service, out var down))
            list.Add(new InfraObservation(now, q.Service, $"{q.Service} depends on: {string.Join(", ", down)}."));
        var upstream = deps.Where(kv => kv.Value.Any(v => v.StartsWith(q.Service, StringComparison.OrdinalIgnoreCase))).Select(kv => kv.Key).ToList();
        if (upstream.Count > 0) list.Add(new InfraObservation(now, q.Service, $"Services that depend on {q.Service}: {string.Join(", ", upstream)}."));
        return Task.FromResult<IReadOnlyList<InfraObservation>>(list);
    }
}

/// <summary>Routes infrastructure queries to the first configured source that supports the kind.</summary>
public sealed class CompositeInfrastructureSource(IEnumerable<IInfrastructureSource> sources) : IInfrastructureSource
{
    public bool Supports(string kind) => sources.Any(s => s.Supports(kind));
    public async Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery query, CancellationToken ct) =>
        sources.FirstOrDefault(s => s.Supports(query.Kind)) is { } s ? await s.QueryAsync(query, ct) : [];
}

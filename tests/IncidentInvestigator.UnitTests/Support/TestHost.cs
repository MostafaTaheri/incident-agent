using IncidentInvestigator.Domain.Incidents.Enums;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Incidents;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Harness;
using IncidentInvestigator.Infrastructure.DataAccess.Extensions;
using IncidentInvestigator.Tests.Shared;
using IncidentInvestigator.Infrastructure.External.Extensions;
using IncidentInvestigator.Harness.Tools;
using IncidentInvestigator.Infrastructure.External.AI;
using IncidentInvestigator.Infrastructure.DataAccess;
using IncidentInvestigator.Infrastructure.External.Simulation;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IncidentInvestigator.UnitTests.Support;

public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public sealed class TestHost : IDisposable
{
    public static readonly DateTimeOffset Anchor = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
    public ServiceProvider Provider { get; }
    public TestStore Store { get; }

    public TestHost(IChatClient client, InvestigationExecutionPolicy? policy = null)
        : this([], policy, null, null, client) { }

    public TestHost(IReadOnlyList<ScriptedTurn> script, InvestigationExecutionPolicy? policy = null,
        IEnumerable<IInvestigationTool>? extraTools = null, SimulationDataset? dataset = null, IChatClient? client = null)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Warning));
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(Anchor.AddMinutes(90)));
        services.AddInMemoryPersistence().AddSimulatedSources(dataset).AddInvestigationTools(simulated: true);
        services.AddInvestigationHarness(policy);
        services.AddSingleton<IChatClient>(client ?? new ScriptedChatClient(script));
        if (extraTools is not null)
        {
            var baseTools = services.Last(d => d.ServiceType == typeof(IEnumerable<IInvestigationTool>));
            services.Remove(baseTools);
            services.AddSingleton<IEnumerable<IInvestigationTool>>(sp =>
                ToolCatalogHelper.Combine(sp, extraTools));
        }
        Provider = services.BuildServiceProvider();
        Store = new TestStore(Provider);
    }

    public async Task<Investigation> CreateAsync(string service = "checkout-service", string environment = "production")
    {
        var incident = new Incident("Checkout failures", "Customers see HTTP 500 on checkout", IncidentSeverity.High, service, environment, Anchor.AddMinutes(60));
        var scope = new InvestigationScope(service, environment, Anchor, Anchor.AddMinutes(90));
        var inv = Investigation.Create(InvestigationId.New(), incident, scope, Anchor.AddMinutes(90));
        await Store.AddAsync(inv, default);
        return inv;
    }

    public async Task<Investigation> RunAsync(CancellationToken ct = default, string service = "checkout-service", string environment = "production")
    {
        var inv = await CreateAsync(service, environment);
        using var scope = Provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IInvestigationOrchestrator>().RunAsync(inv.Id, ct);
        return (await Store.GetAsync(inv.Id, default))!;
    }

    public void Dispose() => Provider.Dispose();
}

internal static class ToolCatalogHelper
{
    public static IEnumerable<IInvestigationTool> Combine(IServiceProvider sp, IEnumerable<IInvestigationTool> extra)
    {
        var sources = sp.GetRequiredService<IncidentInvestigator.Harness.Tools.ToolCatalogSources>();
        return IncidentInvestigator.Harness.Tools.ToolCatalog.Create(sources).Concat(extra).ToList();
    }
}

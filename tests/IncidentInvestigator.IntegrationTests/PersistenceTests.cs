using IncidentInvestigator.Domain.Evidence.Enums;
using IncidentInvestigator.Domain.Hypotheses.Enums;
using IncidentInvestigator.Domain.Incidents.Enums;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.Enums;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Domain.ToolAudits.Enums;
using IncidentInvestigator.Domain.ToolAudits;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Incidents;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Harness;
using IncidentInvestigator.Infrastructure.DataAccess.Extensions;
using IncidentInvestigator.Tests.Shared;
using IncidentInvestigator.Infrastructure.External.Extensions;
using IncidentInvestigator.Harness.Tools;
using IncidentInvestigator.Infrastructure.External.AI;
using IncidentInvestigator.Infrastructure.DataAccess;
using IncidentInvestigator.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using DomainEvidence = IncidentInvestigator.Domain.Evidence.Evidence;

namespace IncidentInvestigator.IntegrationTests;

/// <summary>Runs the persistence contract against SQLite (always) and PostgreSQL (when Docker is available).</summary>
public abstract class PersistenceContract : IAsyncLifetime
{
    protected ServiceProvider Provider = null!;
    protected abstract Task<ServiceProvider> BuildAsync();

    /// <summary>The persistence registration of this fixture; the harness test registers it again in its own container.</summary>
    protected Action<IServiceCollection> ConfigurePersistence = _ => { };
    protected TestStore Store => new(Provider);
    private static readonly DateTimeOffset T0 = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    public async Task InitializeAsync() { Provider = await BuildAsync(); await Provider.InitializeDatabaseAsync(); }
    public async Task DisposeAsync() => await Provider.DisposeAsync();

    protected static Investigation NewInvestigation(string? key = null) =>
        Investigation.Create(InvestigationId.New(), new Incident("Checkout down", "500s", IncidentSeverity.High, "checkout-service", "production", T0.AddMinutes(60)),
            new InvestigationScope("checkout-service", "production", T0, T0.AddMinutes(90), ["payments"]), T0, key);

    [SkippableFact]
    public async Task Investigation_RoundTrips_IncludingStateAndStatistics()
    {
        var inv = NewInvestigation("key-1");
        await Store.AddAsync(inv, default);
        inv.TransitionTo(InvestigationStatus.CollectingEvidence, T0.AddMinutes(1));
        inv.TransitionTo(InvestigationStatus.GeneratingReport, T0.AddMinutes(2));
        inv.UpdateStatistics(new InvestigationStatistics { Iterations = 3, ToolCalls = 7, InputTokens = 100, OutputTokens = 50, Duration = TimeSpan.FromSeconds(12) });
        inv.TransitionTo(InvestigationStatus.BudgetExceeded, T0.AddMinutes(3), "Budget exceeded: ToolCalls.");
        await Store.UpdateAsync(inv, default);

        var loaded = (await Store.GetAsync(inv.Id, default))!;
        Assert.Equal(InvestigationStatus.BudgetExceeded, loaded.Status);
        Assert.Equal("Budget exceeded: ToolCalls.", loaded.TerminationReason);
        Assert.Equal(7, loaded.Statistics.ToolCalls);
        Assert.Equal(TimeSpan.FromSeconds(12), loaded.Statistics.Duration);
        Assert.Equal("checkout-service", loaded.Scope.ServiceName);
        Assert.Contains("payments", loaded.Scope.RelatedServices);
        Assert.Equal(T0, loaded.Scope.From);
        Assert.NotNull(loaded.StartedAt);
        Assert.NotNull(loaded.CompletedAt);
        Assert.Equal(inv.Id, (await Store.GetByIdempotencyKeyAsync("key-1", default))!.Id);
        Assert.Null(await Store.GetAsync(InvestigationId.New(), default));
    }

    [SkippableFact]
    public async Task Evidence_IsPersisted_AndEquivalentObservationsDeduplicated()
    {
        var inv = NewInvestigation(); await Store.AddAsync(inv, default);
        DomainEvidence Make(string id, DateTimeOffset collected) => new(new EvidenceId(id), inv.Id, "Logs", EvidenceType.Log, "checkout-service", T0.AddMinutes(5), collected, "NullReferenceException", "ref", "c-1");
        var first = await Store.AddOrGetExistingAsync(Make("EV-00000001", T0.AddHours(1)), default);
        var dup = await Store.AddOrGetExistingAsync(Make("EV-00000002", T0.AddHours(2)), default);
        Assert.Equal(first.Id, dup.Id);
        var all = await Store.ListAsync(inv.Id, default);
        var e = Assert.Single(all);
        Assert.Equal("c-1", e.CorrelationId);
        Assert.Equal(EvidenceType.Log, e.Type);
        Assert.Equal(T0.AddMinutes(5), e.ObservedAt);
        Assert.NotNull(await Store.GetAsync(inv.Id, new EvidenceId("EV-00000001"), default));
        Assert.Null(await Store.GetAsync(InvestigationId.New(), new EvidenceId("EV-00000001"), default)); // isolation
    }

    [SkippableFact]
    public async Task Hypotheses_AreReplacedAsASet_AndKeepEvidenceLinks()
    {
        var inv = NewInvestigation(); await Store.AddAsync(inv, default);
        var h = new Hypothesis(new HypothesisId("H1"), inv.Id, "Deploy broke it");
        h.AddSupporting(new EvidenceId("EV-a")); h.AddContradicting(new EvidenceId("EV-b")); h.AddMissingEvidence("heap dump");
        h.SetStatus(HypothesisStatus.Supported); h.SetConfidence(ConfidenceLevel.Medium);
        await Store.SaveAllAsync(inv.Id, [h, new Hypothesis(new HypothesisId("H2"), inv.Id, "Other")], default);
        await Store.SaveAllAsync(inv.Id, [h], default);
        var loaded = Assert.Single(await ((IHypothesisRepository)Store).ListAsync(inv.Id, default));
        Assert.Equal(HypothesisStatus.Supported, loaded.Status);
        Assert.Equal(ConfidenceLevel.Medium, loaded.ConfidenceLevel);
        Assert.Equal("EV-a", loaded.SupportingEvidenceIds.Single().Value);
        Assert.Equal("EV-b", loaded.ContradictingEvidenceIds.Single().Value);
        Assert.Equal("heap dump", loaded.MissingEvidence.Single());
    }

    [SkippableFact]
    public async Task ToolHistory_AndReports_Persist_AndRetentionPurgesOldInvestigations()
    {
        var oldInv = NewInvestigation(); await Store.AddAsync(oldInv, default);
        oldInv.TransitionTo(InvestigationStatus.CollectingEvidence, T0); oldInv.TransitionTo(InvestigationStatus.Cancelled, T0.AddMinutes(1), "x");
        await Store.UpdateAsync(oldInv, default);
        await Store.AddAsync(new ToolAuditEntry(oldInv.Id, "c1", "SearchLogs", "service=x", ToolExecutionStatus.Succeeded, null, TimeSpan.FromMilliseconds(40), T0), default);
        var audit = await ((IToolAuditRepository)Store).ListAsync(oldInv.Id, default);
        Assert.Equal("SearchLogs", Assert.Single(audit).ToolName);

        var fresh = NewInvestigation(); await Store.AddAsync(fresh, default);
        var purged = await Store.PurgeAsync(TimeSpan.FromDays(30), default);
        Assert.Equal(1, purged);
        Assert.Null(await Store.GetAsync(oldInv.Id, default));
        Assert.NotNull(await Store.GetAsync(fresh.Id, default));
        Assert.Empty(await ((IToolAuditRepository)Store).ListAsync(oldInv.Id, default));
    }

    [SkippableFact]
    public async Task EndToEnd_Investigation_PersistsEvidenceHypothesesAndFinalAndPartialReports()
    {
        await using var sp = BuildHarness(ConfigurePersistence);
        var orchestrator = sp.GetRequiredService<IInvestigationOrchestrator>();
        var inv = NewInvestigation(); await Store.AddAsync(inv, default);
        await orchestrator.RunAsync(inv.Id, default);

        var done = (await Store.GetAsync(inv.Id, default))!;
        Assert.True(done.IsTerminal);
        Assert.NotEmpty(await Store.ListAsync(inv.Id, default));
        Assert.NotEmpty(await ((IToolAuditRepository)Store).ListAsync(inv.Id, default));
        var report = await ((IReportRepository)Store).GetAsync(inv.Id, default);
        Assert.NotNull(report);
        Assert.Equal(inv.Id, report.Report.InvestigationId);
        Assert.Contains("Incident Report", report.Markdown);
        Assert.NotEmpty((await ((IHypothesisRepository)Store).ListAsync(inv.Id, default)));
    }

    // Reuse the persistence services of this fixture but add the harness, simulated tools and a scripted model.
    private static ServiceProvider BuildHarness(Action<IServiceCollection> configurePersistence)
    {
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton<TimeProvider>(new FixedTimeProvider(T0.AddMinutes(90)));
        configurePersistence(s);
        s.AddSimulatedSources(); s.AddInvestigationTools(simulated: true);
        s.AddInvestigationHarness();
        s.AddSingleton<IChatClient>(new ScriptedChatClient(
        [
            ScriptedTurn.Of(new ScriptedCall("record_hypothesis", new Dictionary<string, object?> { ["description"] = "Bad deploy", ["status"] = "investigating", ["supporting_evidence_ids"] = "{ev:GetRecentDeployments}" }),
                            new ScriptedCall("record_hypothesis", new Dictionary<string, object?> { ["description"] = "Dependency down", ["status"] = "proposed" })),
            ScriptedTurn.Of(new ScriptedCall("conclude_investigation", new Dictionary<string, object?> { ["outcome"] = "inconclusive", ["summary"] = "Not enough evidence." }))
        ]));
        return s.BuildServiceProvider();
    }
}

public sealed class SqlitePersistenceTests : PersistenceContract
{
    private string? _file;
    protected override Task<ServiceProvider> BuildAsync()
    {
        _file = Path.Combine(Path.GetTempPath(), $"investigator-{Guid.NewGuid():N}.db");
        ConfigurePersistence = s => s.AddEfPersistence("Sqlite", $"Data Source={_file}");
        var s = new ServiceCollection();
        s.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)));
        ConfigurePersistence(s);
        return Task.FromResult(s.BuildServiceProvider());
    }
}

public sealed class PostgresPersistenceTests : PersistenceContract
{
    private Testcontainers.PostgreSql.PostgreSqlContainer? _pg;
    protected override async Task<ServiceProvider> BuildAsync()
    {
        Skip.IfNot(DockerAvailable.Value, "Docker is not available; PostgreSQL tests are skipped.");
        _pg = new Testcontainers.PostgreSql.PostgreSqlBuilder("postgres:16-alpine").Build();
        await _pg.StartAsync();
        var connectionString = _pg.GetConnectionString();
        ConfigurePersistence = s => s.AddEfPersistence("Postgres", connectionString);
        var s = new ServiceCollection();
        s.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)));
        ConfigurePersistence(s);
        return s.BuildServiceProvider();
    }

    internal static readonly Lazy<bool> DockerAvailable = new(() =>
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("docker", "info") { RedirectStandardOutput = true, RedirectStandardError = true })!;
            return p.WaitForExit(8000) && p.ExitCode == 0;
        }
        catch { return false; }
    });
}

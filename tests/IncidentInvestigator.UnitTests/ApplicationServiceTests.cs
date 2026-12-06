using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Exceptions;
using IncidentInvestigator.Application.Extensions;
using IncidentInvestigator.Application.Features.Investigations.CancelInvestigation;
using IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;
using IncidentInvestigator.Application.Features.Investigations.Exceptions;
using IncidentInvestigator.Application.Features.Investigations.GetEvidence;
using IncidentInvestigator.Application.Features.Investigations.GetHypotheses;
using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;
using IncidentInvestigator.Application.Features.Investigations.GetReport;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Incidents.Enums;
using IncidentInvestigator.Infrastructure.DataAccess.Extensions;
using IncidentInvestigator.UnitTests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IncidentInvestigator.UnitTests;

/// <summary>The Application services, called directly (no HTTP) against the in-memory persistence.</summary>
public sealed class ApplicationServiceTests : IDisposable
{
    private sealed class FakeScheduler : IInvestigationScheduler
    {
        public List<InvestigationId> Enqueued { get; } = [];
        public void Enqueue(InvestigationId id) => Enqueued.Add(id);
        public bool RequestCancel(InvestigationId id) => false; // nothing is running
    }

    private readonly FakeScheduler _scheduler = new();
    private readonly ServiceProvider _provider;

    public ApplicationServiceTests()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(TestHost.Anchor.AddMinutes(90)));
        services.AddSingleton(new InvestigationExecutionPolicy());
        services.AddSingleton<IInvestigationScheduler>(_scheduler);
        services.AddInMemoryPersistence();
        services.AddApplicationServices(new ConfigurationBuilder().Build());
        _provider = services.BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    private T Service<T>() where T : notnull => _provider.CreateScope().ServiceProvider.GetRequiredService<T>();

    private static CreateInvestigationCommand ValidCommand(string? key = null) => new("Checkout failures", "HTTP 500", IncidentSeverity.High, "checkout-service",
        "production", TestHost.Anchor.AddMinutes(60), TestHost.Anchor, TestHost.Anchor.AddMinutes(90), null, key);

    private Task<CreateInvestigationResult> CreateAsync(string? key = null) =>
        Service<ICreateInvestigationService>().CreateInvestigationAsync(ValidCommand(key));

    [Fact]
    public async Task Create_PersistsAndSchedules_AndMapsTheResult()
    {
        var result = await CreateAsync();

        Assert.True(result.Created);
        Assert.Equal("Pending", result.Investigation.Status);
        Assert.Equal("checkout-service", result.Investigation.ServiceName);
        Assert.Equal(new InvestigationId(result.Investigation.Id), Assert.Single(_scheduler.Enqueued));
        Assert.Equal(result.Investigation.Id, (await Service<IGetInvestigationService>().GetInvestigationAsync(new GetInvestigationQuery(result.Investigation.Id))).Id);
    }

    [Fact]
    public async Task Create_WithTheSameIdempotencyKey_ReturnsTheExistingInvestigation()
    {
        var first = await CreateAsync("key-1");
        var second = await CreateAsync("key-1");

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.Investigation.Id, second.Investigation.Id);
        Assert.Single(_scheduler.Enqueued);
    }

    [Fact]
    public async Task Create_WithSeveralViolations_ThrowsTheFirst_AndListsAllInDetails()
    {
        var command = ValidCommand() with { Title = " ", Environment = "mars" };

        var ex = await Assert.ThrowsAsync<InvestigationTitleRequiredException>(() => Service<ICreateInvestigationService>().CreateInvestigationAsync(command));

        Assert.Equal("Business-InvestigationTitleRequired", ex.Code);
        Assert.Equal(["title is required", "environment 'mars' is not allowed"], ex.Details);
        Assert.Empty(_scheduler.Enqueued);
    }

    [Fact]
    public async Task Create_WithAnInvertedRange_ThrowsTimeRangeInvalid()
    {
        var command = ValidCommand() with { From = TestHost.Anchor.AddMinutes(90), To = TestHost.Anchor };
        await Assert.ThrowsAsync<TimeRangeInvalidException>(() => Service<ICreateInvestigationService>().CreateInvestigationAsync(command));
    }

    [Fact]
    public async Task Get_Unknown_ThrowsNotFound_OnEveryQuery()
    {
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<InvestigationNotFoundException>(() => Service<IGetInvestigationService>().GetInvestigationAsync(new GetInvestigationQuery(id)));
        await Assert.ThrowsAsync<InvestigationNotFoundException>(() => Service<IGetEvidenceService>().GetEvidenceAsync(new GetEvidenceQuery(id)));
        await Assert.ThrowsAsync<InvestigationNotFoundException>(() => Service<IGetHypothesesService>().GetHypothesesAsync(new GetHypothesesQuery(id)));
        await Assert.ThrowsAsync<InvestigationNotFoundException>(() => Service<IGetReportService>().GetReportAsync(new GetReportQuery(id)));
        await Assert.ThrowsAsync<InvestigationNotFoundException>(() => Service<ICancelInvestigationService>().CancelInvestigationAsync(new CancelInvestigationCommand(id)));
    }

    [Fact]
    public async Task EvidenceAndHypotheses_OfANewInvestigation_AreEmpty()
    {
        var id = (await CreateAsync()).Investigation.Id;
        Assert.Empty((await Service<IGetEvidenceService>().GetEvidenceAsync(new GetEvidenceQuery(id))).Items);
        Assert.Empty((await Service<IGetHypothesesService>().GetHypothesesAsync(new GetHypothesesQuery(id))).Items);
    }

    [Fact]
    public async Task Report_BeforeTheInvestigationFinishes_IsAConflict()
    {
        var id = (await CreateAsync()).Investigation.Id;
        var ex = await Assert.ThrowsAsync<InvestigationNotFinishedException>(() => Service<IGetReportService>().GetReportAsync(new GetReportQuery(id)));
        Assert.IsAssignableFrom<ConflictException>(ex);
    }

    [Fact]
    public async Task Cancel_AnInvestigationThatIsNotRunning_CancelsItDirectly_ThenConflicts()
    {
        var id = (await CreateAsync()).Investigation.Id;

        await Service<ICancelInvestigationService>().CancelInvestigationAsync(new CancelInvestigationCommand(id));

        var cancelled = await Service<IGetInvestigationService>().GetInvestigationAsync(new GetInvestigationQuery(id));
        Assert.Equal("Cancelled", cancelled.Status);
        Assert.True(cancelled.IsTerminal);
        await Assert.ThrowsAsync<InvestigationAlreadyFinishedException>(() => Service<ICancelInvestigationService>().CancelInvestigationAsync(new CancelInvestigationCommand(id)));
        // Finished without ever producing a report.
        await Assert.ThrowsAsync<ReportNotFoundException>(() => Service<IGetReportService>().GetReportAsync(new GetReportQuery(id)));
    }
}

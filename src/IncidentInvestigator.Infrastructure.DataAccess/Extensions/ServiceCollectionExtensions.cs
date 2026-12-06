using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Domain.ToolAudits;
using IncidentInvestigator.Infrastructure.DataAccess.Evidence;
using IncidentInvestigator.Infrastructure.DataAccess.HealthChecks;
using IncidentInvestigator.Infrastructure.DataAccess.Hypotheses;
using IncidentInvestigator.Infrastructure.DataAccess.Investigations;
using IncidentInvestigator.Infrastructure.DataAccess.Options;
using IncidentInvestigator.Infrastructure.DataAccess.Reports;
using IncidentInvestigator.Infrastructure.DataAccess.ToolAudits;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IncidentInvestigator.Infrastructure.DataAccess.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers persistence for the configured <c>Persistence:Provider</c> (InMemory, Postgres or Sqlite).</summary>
    public static IServiceCollection AddDataAccessServices(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(PersistenceOptions.Section).Get<PersistenceOptions>() ?? new PersistenceOptions();
        services.Configure<PersistenceOptions>(configuration.GetSection(PersistenceOptions.Section));

        if (options.IsInMemory) return services.AddInMemoryPersistence();

        var connectionString = configuration.GetConnectionString("Investigations") ?? options.ConnectionString
                               ?? throw new InvalidOperationException("ConnectionStrings:Investigations is required.");
        return services.AddEfPersistence(options.Provider, connectionString);
    }

    /// <summary>Ephemeral persistence (see <see cref="EphemeralDatabase"/>): nothing survives the process.</summary>
    public static IServiceCollection AddInMemoryPersistence(this IServiceCollection services)
    {
        services.AddSingleton<EphemeralDatabase>();
        return services.AddPersistence((sp, o) => o.UseSqlite(sp.GetRequiredService<EphemeralDatabase>().ConnectionString));
    }

    public static IServiceCollection AddEfPersistence(this IServiceCollection services, string provider, string connectionString) =>
        services.AddPersistence((_, o) =>
        {
            if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase)) o.UseSqlite(connectionString);
            else o.UseNpgsql(connectionString, n => n.MigrationsHistoryTable(InvestigatorDbContext.MigrationsHistoryTable, InvestigatorDbContext.PostgresSchema));
        });

    private static IServiceCollection AddPersistence(this IServiceCollection services, Action<IServiceProvider, DbContextOptionsBuilder> configure)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContext<InvestigatorDbContext>(configure);
        services.AddScoped<IInvestigatorUnitOfWork, ApplicationUnitOfWork>();
        services.AddScoped<IInvestigationRepository, InvestigationRepository>();
        services.AddScoped<IEvidenceRepository, EvidenceRepository>();
        services.AddScoped<IHypothesisRepository, HypothesisRepository>();
        services.AddScoped<IReportRepository, ReportRepository>();
        services.AddScoped<IToolAuditRepository, ToolAuditRepository>();
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready", "database"]);
        return services;
    }

    /// <summary>Applies migrations (Postgres) or creates the schema (Sqlite, InMemory).</summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider sp, CancellationToken ct = default)
    {
        await using var scope = sp.CreateAsyncScope();
        var db = scope.ServiceProvider.GetService<InvestigatorDbContext>();
        if (db is null) return;
        if (db.Database.IsNpgsql()) await db.Database.MigrateAsync(ct);
        else await db.Database.EnsureCreatedAsync(ct);
    }
}

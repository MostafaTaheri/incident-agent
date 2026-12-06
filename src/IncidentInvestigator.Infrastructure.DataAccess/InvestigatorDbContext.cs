using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Evidence;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Domain.ToolAudits;
using IncidentInvestigator.Infrastructure.DataAccess.Converters;
using Microsoft.EntityFrameworkCore;
using DomainEvidence = IncidentInvestigator.Domain.Evidence.Evidence;

namespace IncidentInvestigator.Infrastructure.DataAccess;

public class InvestigatorDbContext(DbContextOptions<InvestigatorDbContext> options) : DbContext(options)
{
    public const string PostgresSchema = "investigator";
    public const string MigrationsHistoryTable = "__ef_migrations";

    public DbSet<Investigation> Investigations => Set<Investigation>();
    public DbSet<DomainEvidence> Evidence => Set<DomainEvidence>();
    public DbSet<Hypothesis> Hypotheses => Set<Hypothesis>();
    public DbSet<ToolAuditEntry> ToolAudits => Set<ToolAuditEntry>();
    public DbSet<StoredReport> Reports => Set<StoredReport>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(Database.IsNpgsql() ? PostgresSchema : null);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InvestigatorDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        configurationBuilder.Properties<DateTimeOffset?>().HaveConversion<NullableUtcDateTimeOffsetConverter>();
        configurationBuilder.Properties<InvestigationId>().HaveConversion<InvestigationIdConverter>();
        configurationBuilder.Properties<EvidenceId>().HaveConversion<EvidenceIdConverter>();
        configurationBuilder.Properties<HypothesisId>().HaveConversion<HypothesisIdConverter>();
    }
}

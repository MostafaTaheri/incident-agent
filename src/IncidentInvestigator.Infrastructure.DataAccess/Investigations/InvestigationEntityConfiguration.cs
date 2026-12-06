using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Infrastructure.DataAccess.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IncidentInvestigator.Infrastructure.DataAccess.Investigations;

public class InvestigationEntityConfiguration : BaseEntityConfiguration<Investigation, InvestigationId>
{
    public override void ConfigureEntity(EntityTypeBuilder<Investigation> builder)
    {
        builder.ToTable("investigations");

        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasMaxLength(200);
        builder.Property(x => x.TerminationReason).HasMaxLength(1000);
        // Not "CreatedAt": that column name belongs to the audit info (Creation.At).
        builder.Property(x => x.CreatedAt).HasColumnName("InvestigationCreatedAt").IsRequired();

        builder.Property(x => x.Incident).HasColumnName("IncidentJson").HasJsonConversion().IsRequired();
        builder.Property(x => x.Scope).HasColumnName("ScopeJson").HasJsonConversion().IsRequired();
        builder.Property(x => x.Statistics).HasColumnName("StatisticsJson").HasJsonConversion().IsRequired();

        builder.HasIndex(x => x.IdempotencyKey).IsUnique().HasDatabaseName("IX_investigations_IdempotencyKey");
        builder.HasIndex(x => x.CompletedAt).HasDatabaseName("IX_investigations_CompletedAt");
    }
}

using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Investigations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using DomainEvidence = IncidentInvestigator.Domain.Evidence.Evidence;

namespace IncidentInvestigator.Infrastructure.DataAccess.Evidence;

public class EvidenceEntityConfiguration : BaseEntityConfiguration<DomainEvidence, EvidenceId>
{
    public override void ConfigureEntity(EntityTypeBuilder<DomainEvidence> builder)
    {
        builder.ToTable("Evidence");

        builder.Property(x => x.Id).HasMaxLength(32);
        builder.Property(x => x.DedupKey).HasMaxLength(64).IsRequired();
        builder.Property(x => x.Source).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.ServiceName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Description).IsRequired();
        builder.Property(x => x.SourceReference).HasMaxLength(2000);
        builder.Property(x => x.CorrelationId).HasMaxLength(200);

        builder.HasIndex(x => new { x.InvestigationId, x.DedupKey }).IsUnique().HasDatabaseName("IX_Evidence_InvestigationId_DedupKey");
        builder.HasOne<Investigation>().WithMany().HasForeignKey(x => x.InvestigationId).OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_Evidence_Investigation_InvestigationId");
    }
}

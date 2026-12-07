using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Hypotheses;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Infrastructure.DataAccess.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IncidentInvestigator.Infrastructure.DataAccess.Hypotheses;

public class HypothesisEntityConfiguration : BaseEntityConfiguration<Hypothesis, HypothesisId>
{
    // Ids like "H1" repeat across investigations, so the key is composite.
    protected override void ConfigureKey(EntityTypeBuilder<Hypothesis> builder) => builder.HasKey(x => new { x.InvestigationId, x.Id });

    public override void ConfigureEntity(EntityTypeBuilder<Hypothesis> builder)
    {
        builder.ToTable("Hypothesis");

        builder.Property(x => x.Id).HasMaxLength(32);
        builder.Property(x => x.Description).IsRequired();
        builder.Property(x => x.ConfidenceLevel).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();

        // The public members are read-only views over private lists, so the lists themselves are mapped.
        builder.Ignore(x => x.SupportingEvidenceIds);
        builder.Ignore(x => x.ContradictingEvidenceIds);
        builder.Ignore(x => x.MissingEvidence);
        builder.Property<List<EvidenceId>>("_supporting").HasColumnName("SupportingJson").HasEvidenceIdListConversion().IsRequired();
        builder.Property<List<EvidenceId>>("_contradicting").HasColumnName("ContradictingJson").HasEvidenceIdListConversion().IsRequired();
        builder.Property<List<string>>("_missing").HasColumnName("MissingJson").HasJsonConversion().IsRequired();

        builder.HasOne<Investigation>().WithMany().HasForeignKey(x => x.InvestigationId).OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_Hypothesis_Investigation_InvestigationId");
    }
}

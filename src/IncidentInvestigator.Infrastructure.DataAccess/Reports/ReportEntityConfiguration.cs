using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.Reports;
using IncidentInvestigator.Infrastructure.DataAccess.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IncidentInvestigator.Infrastructure.DataAccess.Reports;

public class ReportEntityConfiguration : BaseEntityConfiguration<StoredReport, InvestigationId>
{
    public override void ConfigureEntity(EntityTypeBuilder<StoredReport> builder)
    {
        builder.ToTable("Report");

        builder.Property(x => x.Report).HasColumnName("Json").HasJsonConversion(ReportJson.Options).IsRequired();
        builder.Property(x => x.Markdown).IsRequired();

        // The report's key is its investigation's id (one report per investigation).
        builder.HasOne<Investigation>().WithOne().HasForeignKey<StoredReport>(x => x.Id).OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_Report_Investigation_Id");
    }
}

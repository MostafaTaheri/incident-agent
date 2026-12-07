using IncidentInvestigator.Domain.Investigations;
using IncidentInvestigator.Domain.ToolAudits;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IncidentInvestigator.Infrastructure.DataAccess.ToolAudits;

public class ToolAuditEntityConfiguration : BaseEntityConfiguration<ToolAuditEntry, long>
{
    public override void ConfigureEntity(EntityTypeBuilder<ToolAuditEntry> builder)
    {
        builder.ToTable("ToolCall");

        builder.Property(x => x.Id).ValueGeneratedOnAdd();
        builder.Property(x => x.CallId).HasMaxLength(200).IsRequired();
        builder.Property(x => x.ToolName).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Arguments).HasMaxLength(2000).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Reason).HasMaxLength(1000);

        builder.HasIndex(x => x.InvestigationId).HasDatabaseName("IX_ToolCall_InvestigationId");
        builder.HasOne<Investigation>().WithMany().HasForeignKey(x => x.InvestigationId).OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_ToolCall_Investigation_InvestigationId");
    }
}

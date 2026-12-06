using IncidentInvestigator.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace IncidentInvestigator.Infrastructure.DataAccess;

public abstract class BaseEntityConfiguration<TEntity, TId> : IEntityTypeConfiguration<TEntity>
    where TEntity : Entity<TId>
{
    public virtual void Configure(EntityTypeBuilder<TEntity> builder)
    {
        ConfigureKey(builder);

        builder.Property(e => e.IsDeleted).IsRequired();
        builder.HasQueryFilter(e => !e.IsDeleted);

        builder.Ignore(e => e.DomainEvents);

        builder.ComplexProperty(x => x.Creation, t =>
        {
            t.Property(x => x.OperatorName).HasColumnName("CreatorName").HasMaxLength(100);
            t.Property(x => x.OperatorId).HasColumnName("CreatorId").HasMaxLength(100);
            t.Property(x => x.At).HasColumnName("CreatedAt");
        });
        builder.ComplexProperty(x => x.Deletion, t =>
        {
            t.Property(x => x.OperatorName).HasColumnName("EraserName").HasMaxLength(100);
            t.Property(x => x.OperatorId).HasColumnName("EraserId").HasMaxLength(100);
            t.Property(x => x.At).HasColumnName("DeletedAt");
        });
        builder.ComplexProperty(x => x.Modification, t =>
        {
            t.Property(x => x.OperatorName).HasColumnName("ModifierName").HasMaxLength(100);
            t.Property(x => x.OperatorId).HasColumnName("ModifierId").HasMaxLength(100);
            t.Property(x => x.At).HasColumnName("ModifiedAt");
        });

        ConfigureEntity(builder);
    }

    /// <summary>Defaults to the single <c>Id</c> key; override for composite keys.</summary>
    protected virtual void ConfigureKey(EntityTypeBuilder<TEntity> builder) => builder.HasKey(e => e.Id);

    public abstract void ConfigureEntity(EntityTypeBuilder<TEntity> builder);
}

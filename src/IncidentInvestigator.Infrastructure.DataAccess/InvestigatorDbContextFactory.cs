using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IncidentInvestigator.Infrastructure.DataAccess;

/// <summary>Used only by `dotnet ef` to build migrations; never contains real credentials.</summary>
public sealed class InvestigatorDbContextFactory : IDesignTimeDbContextFactory<InvestigatorDbContext>
{
    public InvestigatorDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<InvestigatorDbContext>()
            .UseNpgsql("Host=localhost;Database=investigator_design;Username=design;Password=design",
                n => n.MigrationsHistoryTable(InvestigatorDbContext.MigrationsHistoryTable, InvestigatorDbContext.PostgresSchema))
            .Options);
}

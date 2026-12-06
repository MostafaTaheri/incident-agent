namespace IncidentInvestigator.Infrastructure.DataAccess.Options;

public sealed class PersistenceOptions
{
    public const string Section = "Persistence";

    /// <summary>InMemory (default), Postgres or Sqlite.</summary>
    public string Provider { get; set; } = "InMemory";

    /// <summary>Fallback when <c>ConnectionStrings:Investigations</c> is not set.</summary>
    public string? ConnectionString { get; set; }

    public bool IsInMemory => Provider.Equals("InMemory", StringComparison.OrdinalIgnoreCase);
}

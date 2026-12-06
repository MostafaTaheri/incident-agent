using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IncidentInvestigator.Infrastructure.DataAccess;

/// <summary>
/// Backs the "InMemory" persistence provider: a throw-away SQLite database in a temp file, created on first use and deleted on
/// disposal. A real relational store (unique indexes, foreign keys and transactions behave like production) that, unlike a
/// shared-cache memory database, tolerates the concurrent writers that parallel tool calls produce.
/// </summary>
public sealed class EphemeralDatabase : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"investigator-{Guid.NewGuid():N}.db");

    public EphemeralDatabase()
    {
        ConnectionString = new SqliteConnectionStringBuilder { DataSource = _path, Pooling = false }.ToString();
        using var db = new InvestigatorDbContext(new DbContextOptionsBuilder<InvestigatorDbContext>().UseSqlite(ConnectionString).Options);
        db.Database.EnsureCreated();
    }

    public string ConnectionString { get; }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _path, _path + "-journal", _path + "-wal", _path + "-shm" })
        {
            try { File.Delete(file); } catch (IOException) { /* best effort: it is a temp file */ }
        }
    }
}

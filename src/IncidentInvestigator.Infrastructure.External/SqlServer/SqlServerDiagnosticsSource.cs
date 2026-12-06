using IncidentInvestigator.Domain.Messages;
using IncidentInvestigator.Infrastructure.External.Observability;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.SqlServer;

/// <summary>Diagnostics from a fixed set of predefined, bounded, read-only queries. No caller-supplied SQL exists.</summary>
public sealed class SqlServerDiagnosticsSource(IOptions<SqlServerOptions> options, TimeProvider time) : IInfrastructureSource
{
    private readonly SqlServerOptions _o = options.Value;

    public static readonly IReadOnlyDictionary<string, string> Queries = new Dictionary<string, string>
    {
        ["db.waits"] = """
            SELECT TOP (5) wait_type, waiting_tasks_count, wait_time_ms, signal_wait_time_ms
            FROM sys.dm_os_wait_stats
            WHERE wait_type NOT IN ('SLEEP_TASK','BROKER_TASK_STOP','XE_TIMER_EVENT','XE_DISPATCHER_WAIT','LAZYWRITER_SLEEP','SQLTRACE_BUFFER_FLUSH','REQUEST_FOR_DEADLOCK_SEARCH','CHECKPOINT_QUEUE','DIRTY_PAGE_POLL','HADR_FILESTREAM_IOMGR_IOCOMPLETION','WAITFOR','LOGMGR_QUEUE','FT_IFTS_SCHEDULER_IDLE_WAIT')
            ORDER BY wait_time_ms DESC
            """,
        ["db.blocking"] = """
            SELECT TOP (10) r.session_id, r.blocking_session_id, r.wait_type, r.wait_time, DB_NAME(r.database_id) AS db, LEFT(t.text, 120) AS sql_snippet
            FROM sys.dm_exec_requests r CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) t
            WHERE r.blocking_session_id <> 0 ORDER BY r.wait_time DESC
            """,
        ["db.deadlocks"] = """
            SELECT TOP (1) cntr_value FROM sys.dm_os_performance_counters
            WHERE counter_name = 'Number of Deadlocks/sec' AND instance_name = '_Total'
            """,
        ["db.connections"] = """
            SELECT TOP (10) ISNULL(program_name, 'unknown') AS program, COUNT(*) AS sessions,
                   SUM(CASE WHEN status = 'sleeping' THEN 1 ELSE 0 END) AS idle
            FROM sys.dm_exec_sessions WHERE is_user_process = 1 AND program_name LIKE @svc
            GROUP BY program_name ORDER BY COUNT(*) DESC
            """
    };

    public bool Supports(string kind) => !string.IsNullOrWhiteSpace(_o.ConnectionString) && kind.StartsWith("db.", StringComparison.Ordinal);

    public async Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var list = new List<InfraObservation>();
        var builder = new SqlConnectionStringBuilder(_o.ConnectionString) { ApplicationIntent = ApplicationIntent.ReadOnly, ApplicationName = "incident-investigator" };
        await using var conn = new SqlConnection(builder.ConnectionString);
        try { await conn.OpenAsync(ct); }
        catch (SqlException ex) { throw new TransientToolException("SQL Server is unreachable: error " + ex.Number); }

        async Task Run(string key, Func<SqlDataReader, string> format, bool withService = false)
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = Queries[key];
            cmd.CommandTimeout = _o.CommandTimeoutSeconds;
            if (withService) cmd.Parameters.Add(new SqlParameter("@svc", System.Data.SqlDbType.NVarChar, 200) { Value = Safe.Identifier(q.Service) + "%" });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) list.Add(new InfraObservation(now, q.Service, format(r)));
        }

        switch (q.Kind)
        {
            case "db.waits":
                await Run("db.waits", r => $"Wait type {r["wait_type"]}: {r["waiting_tasks_count"]} tasks, {r["wait_time_ms"]} ms total wait ({r["signal_wait_time_ms"]} ms signal)");
                break;
            case "db.blocking":
                await Run("db.blocking", r => $"Session {r["session_id"]} blocked by {r["blocking_session_id"]} for {r["wait_time"]} ms on {r["wait_type"]} in {r["db"]}: {r["sql_snippet"]}");
                await Run("db.deadlocks", r => $"Deadlocks/sec counter (cumulative): {r[0]}");
                if (list.Count == 0) list.Add(new InfraObservation(now, q.Service, "No blocking sessions are currently present."));
                break;
            case "db.connections":
                await Run("db.connections", r => $"Application '{r["program"]}': {r["sessions"]} sessions ({r["idle"]} idle)", withService: true);
                break;
        }
        return list;
    }
}

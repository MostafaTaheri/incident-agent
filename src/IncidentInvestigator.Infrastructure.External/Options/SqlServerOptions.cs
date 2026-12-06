using Microsoft.Data.SqlClient;

namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class SqlServerOptions
{
    public const string Section = "SqlServer";
    /// <summary>Use a login holding only VIEW SERVER STATE; ApplicationIntent=ReadOnly is enforced by the source.</summary>
    public string? ConnectionString { get; set; }
    public int CommandTimeoutSeconds { get; set; } = 5;
}

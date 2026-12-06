using System.Diagnostics;

namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class RedisOptions
{
    public const string Section = "Redis";
    public string? ConnectionString { get; set; }
}

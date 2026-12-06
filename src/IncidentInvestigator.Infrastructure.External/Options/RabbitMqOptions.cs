using System.Text.Json;
using System.Text;

namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class RabbitMqOptions
{
    public const string Section = "RabbitMq";
    public string? BaseUrl { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string VirtualHost { get; set; } = "/";
    /// <summary>Only queues whose name contains the service name (case-insensitive) are returned.</summary>
    public bool FilterByService { get; set; } = true;
}

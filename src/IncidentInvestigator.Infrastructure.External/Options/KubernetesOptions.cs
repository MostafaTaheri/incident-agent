using System.Text.Json;

namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class KubernetesOptions
{
    public const string Section = "Kubernetes";
    public string ApiServer { get; set; } = "https://kubernetes.default.svc";
    /// <summary>The only namespace the agent may read. Requests can never target another namespace.</summary>
    public string Namespace { get; set; } = "default";
    /// <summary>Label whose value is the service name.</summary>
    public string ServiceLabel { get; set; } = "app";
    public string? Token { get; set; }
    public string TokenPath { get; set; } = "/var/run/secrets/kubernetes.io/serviceaccount/token";
    public string? CaCertificatePath { get; set; } = "/var/run/secrets/kubernetes.io/serviceaccount/ca.crt";
}

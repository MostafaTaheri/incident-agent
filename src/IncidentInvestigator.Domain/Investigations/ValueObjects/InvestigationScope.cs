namespace IncidentInvestigator.Domain.Investigations.ValueObjects;

/// <summary>The boundaries an investigation (and every tool call within it) may operate in.</summary>
public sealed record InvestigationScope
{
    public InvestigationScope(string serviceName, string environment, DateTimeOffset from, DateTimeOffset to,
        IReadOnlyCollection<string>? relatedServices = null)
    {
        if (string.IsNullOrWhiteSpace(serviceName)) throw new InvestigationArgumentException("Service name is required.", nameof(serviceName));
        if (string.IsNullOrWhiteSpace(environment)) throw new InvestigationArgumentException("Environment is required.", nameof(environment));
        if (to <= from) throw new InvestigationArgumentException("Time range end must be after its start.", nameof(to));
        ServiceName = serviceName.Trim();
        Environment = environment.Trim();
        From = from;
        To = to;
        RelatedServices = relatedServices ?? Array.Empty<string>();
    }

    public string ServiceName { get; }
    public string Environment { get; }
    public DateTimeOffset From { get; }
    public DateTimeOffset To { get; }
    public IReadOnlyCollection<string> RelatedServices { get; }

    public bool IncludesService(string service) =>
        string.Equals(service, ServiceName, StringComparison.OrdinalIgnoreCase)
        || RelatedServices.Contains(service, StringComparer.OrdinalIgnoreCase);

    public bool ContainsRange(DateTimeOffset from, DateTimeOffset to) => from >= From && to <= To && from < to;
}



namespace IncidentInvestigator.Infrastructure.External.Options;

public sealed class ServiceCatalogOptions
{
    public const string Section = "ServiceCatalog";
    /// <summary>service → list of dependencies, e.g. "checkout-service": ["payments-api (http)", "sqlserver-orders (database)"].</summary>
    public Dictionary<string, string[]> Dependencies { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

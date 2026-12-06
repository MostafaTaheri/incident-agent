using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace IncidentInvestigator.Api.Extensions;

public static class OpenTelemetryExtensions
{
    /// <summary>Traces and metrics; prompt contents are never recorded. OTLP export is enabled by OTEL_EXPORTER_OTLP_ENDPOINT.</summary>
    public static IServiceCollection AddTelemetry(this IServiceCollection services, IConfiguration config)
    {
        var otlp = config["OTEL_EXPORTER_OTLP_ENDPOINT"];
        var otel = services.AddOpenTelemetry().ConfigureResource(r => r.AddService("incident-investigator"));
        otel.WithTracing(t =>
        {
            t.AddSource("IncidentInvestigator", "IncidentInvestigator.Model").AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
            if (!string.IsNullOrWhiteSpace(otlp)) t.AddOtlpExporter();
        });
        otel.WithMetrics(m =>
        {
            m.AddMeter("IncidentInvestigator", "IncidentInvestigator.Model").AddAspNetCoreInstrumentation();
            if (!string.IsNullOrWhiteSpace(otlp)) m.AddOtlpExporter();
        });
        return services;
    }
}

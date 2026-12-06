using IncidentInvestigator.Api.Endpoints.Investigations;
using IncidentInvestigator.Api.Extensions;
using IncidentInvestigator.Api.Middlewares;
using IncidentInvestigator.Composition;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Scalar.AspNetCore;
using Serilog;
using Serilog.Formatting.Compact;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, logger) =>
    {
        logger.ReadFrom.Configuration(context.Configuration).ReadFrom.Services(services).Enrich.FromLogContext();
        if (context.HostingEnvironment.IsDevelopment()) logger.WriteTo.Console();
        else logger.WriteTo.Console(new RenderedCompactJsonFormatter());
        var otlp = context.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        if (!string.IsNullOrWhiteSpace(otlp)) logger.WriteTo.OpenTelemetry(o => o.Endpoint = otlp);
    });

    builder.Services.AddServices(builder.Configuration);
    builder.Services.AddCompositionServices(builder.Configuration);

    var app = builder.Build();

    await app.Services.InitializeCompositionAsync();

    app.UseSerilogRequestLogging(o => o.EnrichDiagnosticContext = (diagnostics, http) =>
    {
        if (http.Items.TryGetValue(CorrelationIdMiddleware.HeaderName, out var id) && id is not null) diagnostics.Set("CorrelationId", id);
    });
    app.UseGlobalExceptionHandler();
    app.UseEnvelopeStatusCodePages();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi().AllowAnonymous();
        app.MapScalarApiReference().AllowAnonymous();
    }

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();
    app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
    app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();
    app.MapInvestigationEndpoints();

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "The host terminated unexpectedly");
    throw;
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program;

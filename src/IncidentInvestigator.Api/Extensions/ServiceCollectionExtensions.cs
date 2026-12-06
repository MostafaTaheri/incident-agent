using Asp.Versioning;
using IncidentInvestigator.Api.Authentication.ApiKey;
using IncidentInvestigator.Api.Configurations;
using IncidentInvestigator.Api.Middlewares;
using IncidentInvestigator.Api.Services;
using IncidentInvestigator.Application.Abstractions;
using Mapster;
using Microsoft.AspNetCore.Authentication;
using Microsoft.OpenApi;

namespace IncidentInvestigator.Api.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>API-layer services: options, scheduler, authentication, versioning, OpenAPI, JSON, telemetry and health checks.</summary>
    public static IServiceCollection AddServices(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AuthOptions>(config.GetSection(AuthOptions.Section));
        services.Configure<SchedulerOptions>(config.GetSection("Scheduler"));
        services.Configure<RetentionOptions>(config.GetSection("Retention"));

        TypeAdapterConfig.GlobalSettings.Scan(typeof(MappingConfig).Assembly);

        services.AddSingleton<InvestigationScheduler>();
        services.AddSingleton<IInvestigationScheduler>(sp => sp.GetRequiredService<InvestigationScheduler>());
        services.AddHostedService(sp => sp.GetRequiredService<InvestigationScheduler>());
        services.AddHostedService<RetentionWorker>();

        services.AddScoped<ExceptionsMiddleware>();
        services.AddAuthenticationConfiguration();
        services.AddVersioning();
        services.AddOpenApiDocument();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        services.AddHealthChecks();
        services.AddTelemetry(config);
        return services;
    }

    private static IServiceCollection AddAuthenticationConfiguration(this IServiceCollection services)
    {
        services.AddAuthentication(ApiKeyAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.Read, p => p.RequireRole(Roles.Reader, Roles.Investigator))
            .AddPolicy(Policies.Write, p => p.RequireRole(Roles.Investigator));
        return services;
    }

    private static IServiceCollection AddVersioning(this IServiceCollection services)
    {
        services.AddApiVersioning(o =>
        {
            o.DefaultApiVersion = new ApiVersion(1, 0);
            o.AssumeDefaultVersionWhenUnspecified = true;
            o.ReportApiVersions = true;
            o.ApiVersionReader = ApiVersionReader.Combine(new UrlSegmentApiVersionReader(), new HeaderApiVersionReader("X-Api-Version"));
        });
        return services;
    }

    private static IServiceCollection AddOpenApiDocument(this IServiceCollection services)
    {
        services.AddOpenApi(o => o.AddDocumentTransformer((document, _, _) =>
        {
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[ApiKeyAuthenticationHandler.SchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.ApiKey,
                In = ParameterLocation.Header,
                Name = ApiKeyAuthenticationHandler.Header,
                Description = "API key issued for the Investigator or Reader role."
            };
            return Task.CompletedTask;
        }));
        return services;
    }
}

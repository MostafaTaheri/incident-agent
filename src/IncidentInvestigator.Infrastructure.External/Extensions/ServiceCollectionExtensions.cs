using IncidentInvestigator.Domain.Messages;
using IncidentInvestigator.Infrastructure.External.AI;
using IncidentInvestigator.Infrastructure.External.Kubernetes;
using IncidentInvestigator.Infrastructure.External.Observability.Elasticsearch;
using IncidentInvestigator.Infrastructure.External.Observability.Prometheus;
using IncidentInvestigator.Infrastructure.External.Observability.Sentry;
using IncidentInvestigator.Infrastructure.External.Options;
using IncidentInvestigator.Infrastructure.External.Queue;
using IncidentInvestigator.Infrastructure.External.Redis;
using IncidentInvestigator.Infrastructure.External.Simulation;
using IncidentInvestigator.Infrastructure.External.Sources;
using IncidentInvestigator.Infrastructure.External.SqlServer;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace IncidentInvestigator.Infrastructure.External.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>True when <c>Tools:Mode</c> is Real; the default is Simulated.</summary>
    public static bool UseRealSources(IConfiguration configuration) =>
        string.Equals(configuration["Tools:Mode"], "Real", StringComparison.OrdinalIgnoreCase);

    /// <summary>Model client plus the data sources (simulated or real, by <c>Tools:Mode</c>) behind the investigation tools.</summary>
    public static IServiceCollection AddExternalServices(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddModelClient(configuration);
        return UseRealSources(configuration) ? services.AddRealSources(configuration) : services.AddSimulatedSources();
    }

    public static IServiceCollection AddModelClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AiOptions>(configuration.GetSection(AiOptions.Section));
        services.TryAddSingleton<IChatClient>(sp => ChatClientFactory.Create(sp.GetRequiredService<IOptions<AiOptions>>().Value));
        return services;
    }

    public static IServiceCollection AddSimulatedSources(this IServiceCollection services, SimulationDataset? dataset = null)
    {
        services.AddSingleton<ISimulationDataProvider>(dataset is null ? StaticSimulationDataProvider.FromEmbedded() : new StaticSimulationDataProvider(dataset));
        services.AddSingleton<SimulatedSources>();
        services.AddSingleton<ILogSource>(sp => sp.GetRequiredService<SimulatedSources>());
        services.AddSingleton<IMetricSource>(sp => sp.GetRequiredService<SimulatedSources>());
        services.AddSingleton<IDeploymentSource>(sp => sp.GetRequiredService<SimulatedSources>());
        services.AddSingleton<IHealthSource>(sp => sp.GetRequiredService<SimulatedSources>());
        services.AddSingleton<IExceptionSource>(sp => sp.GetRequiredService<SimulatedSources>());
        services.AddSingleton<IInfrastructureSource>(sp => sp.GetRequiredService<SimulatedSources>());
        return services;
    }

    /// <summary>Wires real, read-only integrations. Sources that are not configured simply report "no data source".</summary>
    public static IServiceCollection AddRealSources(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ElasticsearchOptions>(configuration.GetSection(ElasticsearchOptions.Section));
        services.Configure<PrometheusOptions>(configuration.GetSection(PrometheusOptions.Section));
        services.Configure<SentryOptions>(configuration.GetSection(SentryOptions.Section));
        services.Configure<KubernetesOptions>(configuration.GetSection(KubernetesOptions.Section));
        services.Configure<SqlServerOptions>(configuration.GetSection(SqlServerOptions.Section));
        services.Configure<RedisOptions>(configuration.GetSection(RedisOptions.Section));
        services.Configure<RabbitMqOptions>(configuration.GetSection(RabbitMqOptions.Section));
        services.Configure<ServiceCatalogOptions>(configuration.GetSection(ServiceCatalogOptions.Section));
        services.TryAddSingleton(TimeProvider.System);

        services.AddHttpClient<ElasticsearchLogSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<PrometheusMetricSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<SentryExceptionSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<RabbitMqSource>(c => c.Timeout = TimeSpan.FromSeconds(30));
        services.AddHttpClient<KubernetesSource>(c => c.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(sp => KubernetesHttp.CreateHandler(sp.GetRequiredService<IOptions<KubernetesOptions>>().Value));
        services.AddSingleton<SqlServerDiagnosticsSource>();
        services.AddSingleton<RedisDiagnosticsSource>();
        services.AddSingleton<ServiceCatalogSource>();

        services.AddSingleton<ILogSource>(sp => sp.GetRequiredService<ElasticsearchLogSource>());
        services.AddSingleton<IMetricSource>(sp => sp.GetRequiredService<PrometheusMetricSource>());
        services.AddSingleton<IDeploymentSource>(sp => sp.GetRequiredService<KubernetesSource>());
        services.AddSingleton<IHealthSource>(sp => sp.GetRequiredService<KubernetesSource>());
        services.AddSingleton<IExceptionSource>(sp => sp.GetRequiredService<SentryExceptionSource>());
        services.AddSingleton<IInfrastructureSource>(sp => new CompositeInfrastructureSource([
            sp.GetRequiredService<KubernetesSource>(), sp.GetRequiredService<SqlServerDiagnosticsSource>(),
            sp.GetRequiredService<RedisDiagnosticsSource>(), sp.GetRequiredService<RabbitMqSource>(), sp.GetRequiredService<ServiceCatalogSource>()]));
        return services;
    }
}

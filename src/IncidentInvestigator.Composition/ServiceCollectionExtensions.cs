using IncidentInvestigator.Application.Extensions;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Harness;
using IncidentInvestigator.Harness.Tools;
using IncidentInvestigator.Infrastructure.DataAccess.Extensions;
using InfraExtensions = IncidentInvestigator.Infrastructure.External.Extensions.ServiceCollectionExtensions;
using IncidentInvestigator.Infrastructure.External.Extensions;
using IncidentInvestigator.Infrastructure.External.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IncidentInvestigator.Composition;

public static class ServiceCollectionExtensions
{
    /// <summary>Wires every layer. Persistence and tool sources are chosen by <c>Persistence:Provider</c> and <c>Tools:Mode</c>.</summary>
    public static IServiceCollection AddCompositionServices(this IServiceCollection services, IConfiguration configuration)
    {
        var ai = configuration.GetSection(AiOptions.Section).Get<AiOptions>() ?? new AiOptions();
        var policy = (configuration.GetSection("Policy").Get<InvestigationExecutionPolicy>() ?? new InvestigationExecutionPolicy()) with
        {
            CostPer1KInputTokensUsd = ai.CostPer1KInputTokensUsd,
            CostPer1KOutputTokensUsd = ai.CostPer1KOutputTokensUsd
        };

        services.AddApplicationServices(configuration);
        services.AddDataAccessServices(configuration);
        services.AddExternalServices(configuration);
        services.AddInvestigationHarness(policy);
        services.AddInvestigationTools(simulated: !InfraExtensions.UseRealSources(configuration));
        return services;
    }

    /// <summary>Startup work for the composed layers (database migration / schema creation).</summary>
    public static Task InitializeCompositionAsync(this IServiceProvider services, CancellationToken cancellationToken = default) =>
        services.InitializeDatabaseAsync(cancellationToken);
}

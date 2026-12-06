using IncidentInvestigator.Application.Features.Investigations.CancelInvestigation;
using IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;
using IncidentInvestigator.Application.Features.Investigations.GetEvidence;
using IncidentInvestigator.Application.Features.Investigations.GetHypotheses;
using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;
using IncidentInvestigator.Application.Features.Investigations.GetReport;
using Mapster;
using MapsterMapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IncidentInvestigator.Application.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        TypeAdapterConfig.GlobalSettings.Scan(typeof(MappingConfig).Assembly);
        services.AddMapster();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ICreateInvestigationService, CreateInvestigationService>();
        services.AddScoped<IGetInvestigationService, GetInvestigationService>();
        services.AddScoped<IGetEvidenceService, GetEvidenceService>();
        services.AddScoped<IGetHypothesesService, GetHypothesesService>();
        services.AddScoped<IGetReportService, GetReportService>();
        services.AddScoped<ICancelInvestigationService, CancelInvestigationService>();
        return services;
    }
}

using Asp.Versioning;
using Asp.Versioning.Builder;

namespace IncidentInvestigator.Api.Endpoints.Investigations;

/// <summary>Routes of the Investigations aggregate. Each use case lives in its own partial file, like the reference's partial controller.</summary>
public static partial class InvestigationEndpoints
{
    public static IEndpointRouteBuilder MapInvestigationEndpoints(this IEndpointRouteBuilder app)
    {
        ApiVersionSet versions = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1, 0)).ReportApiVersions().Build();
        var group = app.MapGroup(MappingConfig.RouteBase.Replace("v1", "v{version:apiVersion}"))
            .WithApiVersionSet(versions).HasApiVersion(new ApiVersion(1, 0)).WithTags("Investigations");

        MapCreate(group);
        MapGet(group);
        MapEvidence(group);
        MapHypotheses(group);
        MapReport(group);
        MapCancel(group);
        return app;
    }
}

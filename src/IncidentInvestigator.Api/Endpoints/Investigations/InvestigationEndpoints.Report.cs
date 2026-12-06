using IncidentInvestigator.Api.Configurations;
using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Api.Models.Responses.Investigations;
using IncidentInvestigator.Application.Features.Investigations.GetReport;
using IncidentInvestigator.Domain.Reports;

namespace IncidentInvestigator.Api.Endpoints.Investigations;

public static partial class InvestigationEndpoints
{
    private static void MapReport(RouteGroupBuilder group) =>
        group.MapGet("/{id:guid}/report", GetReportAsync)
            .WithName("GetInvestigationReport")
            .RequireAuthorization(Policies.Read)
            .Produces<GetReportResponse>(StatusCodes.Status200OK)
            .Produces<string>(StatusCodes.Status200OK, "text/markdown")
            .Produces<GeneralResponse>(StatusCodes.Status401Unauthorized)
            .Produces<GeneralResponse>(StatusCodes.Status404NotFound)
            .Produces<GeneralResponse>(StatusCodes.Status409Conflict);

    private static async Task<IResult> GetReportAsync(Guid id, string? format, IGetReportService service, HttpContext http, CancellationToken ct)
    {
        var result = await service.GetReportAsync(new GetReportQuery(id), ct);
        var wantsMarkdown = string.Equals(format, "markdown", StringComparison.OrdinalIgnoreCase) || string.Equals(format, "md", StringComparison.OrdinalIgnoreCase)
            || http.Request.Headers.Accept.ToString().Contains("text/markdown", StringComparison.OrdinalIgnoreCase);
        return wantsMarkdown ? Results.Text(result.Markdown, "text/markdown") : Results.Json(new GetReportResponse(result.Report), ReportJson.Options);
    }
}

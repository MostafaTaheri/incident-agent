using IncidentInvestigator.Api.Models.Responses.Abstractions;
using IncidentInvestigator.Domain.Reports;

namespace IncidentInvestigator.Api.Models.Responses.Investigations;

/// <summary>The structured report; serialized with <see cref="ReportJson.Options"/>.</summary>
public sealed class GetReportResponse(IncidentReport data) : BaseResponse<IncidentReport>(data);

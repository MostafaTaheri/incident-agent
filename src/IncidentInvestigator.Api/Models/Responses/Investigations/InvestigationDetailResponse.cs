using IncidentInvestigator.Api.Models.Responses.Abstractions;

namespace IncidentInvestigator.Api.Models.Responses.Investigations;

public sealed record StatisticsDetailResponse(int Iterations, int ModelRequests, int ToolCalls, int RejectedToolCalls, long InputTokens, long OutputTokens,
    decimal EstimatedCostUsd, double DurationSeconds);

public sealed record InvestigationDetailResponse(
    Guid Id, string Status, bool IsTerminal, string Title, string ServiceName, string Environment,
    DateTimeOffset From, DateTimeOffset To, DateTimeOffset CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt,
    string? TerminationReason, StatisticsDetailResponse Statistics, IReadOnlyDictionary<string, string> Links);

public sealed class CreateInvestigationResponse(InvestigationDetailResponse data) : BaseResponse<InvestigationDetailResponse>(data);

public sealed class GetInvestigationResponse(InvestigationDetailResponse data) : BaseResponse<InvestigationDetailResponse>(data);

namespace IncidentInvestigator.Api.Models.Responses.Abstractions;

/// <summary>Success envelope: <c>{ success: true, errors: [], data }</c>.</summary>
public class BaseResponse<T>(T data) : GeneralResponse
{
    public T Data { get; init; } = data;
}

namespace IncidentInvestigator.Api.Models.Responses.Abstractions;

/// <summary>One failure in the response envelope. <see cref="Code"/> is stable and machine-readable.</summary>
public sealed record ApiError(string Code, string Message, IReadOnlyList<string> Details);

/// <summary>Envelope for responses without a payload and for every error: <c>{ success, errors[] }</c>.</summary>
public class GeneralResponse
{
    public bool Success { get; init; } = true;
    public IReadOnlyList<ApiError> Errors { get; init; } = [];

    public static GeneralResponse Ok() => new();

    public static GeneralResponse Fail(string code, string message, IReadOnlyList<string>? details = null) =>
        new() { Success = false, Errors = [new ApiError(code, message, details ?? [])] };
}

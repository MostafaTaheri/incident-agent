namespace IncidentInvestigator.Application.Exceptions;

/// <summary>Root of every Application failure. <see cref="Code"/> is a stable machine-readable key; the Api decides the HTTP status.</summary>
public abstract class BaseException(string code, string message, IReadOnlyList<string>? details = null, Exception? inner = null)
    : Exception(message, inner)
{
    public string Code { get; } = code;
    public IReadOnlyList<string> Details { get; private set; } = details ?? [];

    internal void SetDetails(IReadOnlyList<string> details) => Details = details;
}

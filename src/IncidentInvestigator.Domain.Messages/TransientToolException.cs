namespace IncidentInvestigator.Domain.Messages;

/// <summary>Thrown by data sources/tools for failures worth one bounded retry (network blips, 5xx).</summary>
public sealed class TransientToolException(string message, Exception? inner = null) : Exception(message, inner);

using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;

namespace IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;

/// <param name="Created">False when an earlier request with the same idempotency key is replayed.</param>
public sealed record CreateInvestigationResult(InvestigationResult Investigation, bool Created);

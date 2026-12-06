using IncidentInvestigator.Domain;
using IncidentInvestigator.Domain.Investigations;

namespace IncidentInvestigator.Application.Abstractions;

/// <summary>Schedules investigations for background execution and supports cooperative cancellation.</summary>
public interface IInvestigationScheduler
{
    void Enqueue(InvestigationId id);
    bool RequestCancel(InvestigationId id);
}

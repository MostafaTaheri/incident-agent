using IncidentInvestigator.Domain.Investigations.Enums;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Features.Investigations.Exceptions;
using IncidentInvestigator.Domain.Investigations;

namespace IncidentInvestigator.Application.Features.Investigations.CancelInvestigation;

public sealed class CancelInvestigationService(
    IInvestigatorUnitOfWork unitOfWork, IInvestigationScheduler scheduler, TimeProvider time) : ICancelInvestigationService
{
    public async Task CancelInvestigationAsync(CancelInvestigationCommand command, CancellationToken cancellationToken = default)
    {
        var id = new InvestigationId(command.InvestigationId);
        var inv = await unitOfWork.Investigations.GetAsync(id, cancellationToken) ?? throw new InvestigationNotFoundException(command.InvestigationId);
        if (inv.IsTerminal) throw new InvestigationAlreadyFinishedException(inv.Status.ToString());
        if (scheduler.RequestCancel(id)) return;
        // Not running (still queued or orphaned): cancel directly.
        inv.TransitionTo(InvestigationStatus.Cancelled, time.GetUtcNow(), "Cancelled by request.");
        await unitOfWork.Investigations.UpdateAsync(inv, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
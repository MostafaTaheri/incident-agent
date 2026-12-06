using IncidentInvestigator.Domain.Incidents.ValueObjects;
using IncidentInvestigator.Domain.Investigations.ValueObjects;
using IncidentInvestigator.Domain;
using IncidentInvestigator.Application.Abstractions;
using IncidentInvestigator.Application.Features.Investigations.GetInvestigation;
using IncidentInvestigator.Application.Policies;
using IncidentInvestigator.Domain.Incidents;
using IncidentInvestigator.Domain.Investigations;
using MapsterMapper;

namespace IncidentInvestigator.Application.Features.Investigations.CreateInvestigation;

public sealed class CreateInvestigationService(
    IInvestigatorUnitOfWork unitOfWork,
    IInvestigationScheduler scheduler,
    InvestigationExecutionPolicy policy,
    TimeProvider time,
    IMapper mapper) : ICreateInvestigationService
{
    public async Task<CreateInvestigationResult> CreateInvestigationAsync(CreateInvestigationCommand command, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(command.IdempotencyKey))
        {
            var existing = await unitOfWork.Investigations.GetByIdempotencyKeyAsync(command.IdempotencyKey, cancellationToken);
            if (existing is not null) return new CreateInvestigationResult(mapper.Map<InvestigationResult>(existing), false);
        }

        var now = time.GetUtcNow();
        var onset = command.IncidentStart ?? now.AddMinutes(-30);
        var from = command.From ?? onset.AddMinutes(-60);
        var to = command.To ?? (onset.AddMinutes(30) > now ? now : onset.AddMinutes(30));
        await new CreateInvestigationValidator(command, policy, now, from, to).AssertValidationAsync();

        var incident = new Incident(command.Title.Trim(), command.Description?.Trim() ?? string.Empty, command.Severity,
            command.ServiceName.Trim(), command.Environment.Trim().ToLowerInvariant(), onset);
        var scope = new InvestigationScope(incident.ServiceName, incident.Environment, from, to, command.RelatedServices);
        var investigation = Investigation.Create(InvestigationId.New(), incident, scope, now, command.IdempotencyKey);

        await unitOfWork.Investigations.AddAsync(investigation, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        scheduler.Enqueue(investigation.Id);
        return new CreateInvestigationResult(mapper.Map<InvestigationResult>(investigation), true);
    }
}
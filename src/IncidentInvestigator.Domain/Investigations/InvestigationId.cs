using IncidentInvestigator.Domain.Abstractions;

namespace IncidentInvestigator.Domain;

public readonly record struct InvestigationId(Guid Value)
{
    public static InvestigationId New() => new(SequentialGuidGenerator.Generate());
    public override string ToString() => Value.ToString("N");
}

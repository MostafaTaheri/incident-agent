namespace IncidentInvestigator.Domain;

public readonly record struct HypothesisId(string Value)
{
    public override string ToString() => Value;
}

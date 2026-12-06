namespace IncidentInvestigator.Domain;

public readonly record struct EvidenceId(string Value)
{
    public override string ToString() => Value;
}

using IncidentInvestigator.Infrastructure.External.AI;

namespace IncidentInvestigator.UnitTests.Support;

public static class Scripts
{
    public static ScriptedCall Call(string name, params (string Key, object? Value)[] args) =>
        new(name, args.ToDictionary(a => a.Key, a => a.Value));

    public static ScriptedTurn Turn(params ScriptedCall[] calls) => ScriptedTurn.Of(calls);

    /// <summary>A complete, well-grounded investigation of the default checkout dataset.</summary>
    public static IReadOnlyList<ScriptedTurn> HappyPath() =>
    [
        Turn(
            Call("record_hypothesis", ("description", "Deployment 2.31.0 introduced a NullReferenceException in TaxClient"), ("status", "investigating"),
                ("supporting_evidence_ids", "{ev:GetRecentDeployments}"), ("missing_evidence", new[] { "exception stack traces" })),
            Call("record_hypothesis", ("description", "Downstream dependency failure"), ("status", "investigating"),
                ("contradicting_evidence_ids", "{ev:GetServiceHealth}")),
            Call("GetRecentExceptions", ("service", "checkout-service"))),
        Turn(
            Call("record_hypothesis", ("hypothesis_id", "H1"), ("description", "Deployment 2.31.0 introduced a NullReferenceException in TaxClient"), ("status", "supported"),
                ("supporting_evidence_ids", "{ev:GetRecentExceptions},{ev:GetErrorRate},{ev:GetRecentDeployments}")),
            Call("record_hypothesis", ("hypothesis_id", "H2"), ("description", "Downstream dependency failure"), ("status", "refuted"),
                ("contradicting_evidence_ids", "{ev:GetRecentExceptions}"))),
        Turn(Call("conclude_investigation", ("outcome", "concluded"),
            ("summary", "The 2.31.0 deployment likely introduced a NullReferenceException in TaxClient causing checkout 500s."),
            ("summary_evidence_ids", "{ev:GetRecentExceptions},{ev:GetRecentDeployments}"),
            ("recommendations", new object[] { new Dictionary<string, object?> { ["action"] = "Roll back checkout-service to 2.30.4", ["kind"] = "remediation", ["evidence_ids"] = new[] { "{ev:GetRecentDeployments}" } } })))
    ];
}

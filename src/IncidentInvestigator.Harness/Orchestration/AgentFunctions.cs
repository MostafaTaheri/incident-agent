using System.Text.Json;
using System.Text.Json.Nodes;
using IncidentInvestigator.Application.Abstractions;
using Microsoft.Extensions.AI;

namespace IncidentInvestigator.Harness.Orchestration;

/// <summary>Builds the (non-invocable) function declarations offered to the model. The harness executes every call itself.</summary>
public static class AgentFunctions
{
    public const string RecordHypothesis = "record_hypothesis";
    public const string Conclude = "conclude_investigation";

    public static bool IsPseudoTool(string name) => name is RecordHypothesis or Conclude;

    public static IList<AITool> Build(IEnumerable<IInvestigationTool> tools)
    {
        var list = new List<AITool>();
        foreach (var t in tools.OrderBy(t => t.Definition.Name, StringComparer.Ordinal))
        {
            var d = t.Definition;
            var props = new JsonObject();
            var required = new JsonArray();
            foreach (var p in d.Parameters)
            {
                var node = new JsonObject
                {
                    ["type"] = p.Type switch { ToolParameterType.Integer => "integer", ToolParameterType.Number => "number", ToolParameterType.Boolean => "boolean", _ => "string" },
                    ["description"] = p.Description + (p.Type == ToolParameterType.DateTime ? " (ISO-8601 UTC)" : "")
                };
                if (p.AllowedValues is { Count: > 0 }) node["enum"] = new JsonArray(p.AllowedValues.Select(v => (JsonNode?)JsonValue.Create(v)).ToArray());
                props[p.Name] = node;
                // service/from/to are filled from the investigation scope when omitted.
                if (p.Required && p.Name is not ("service" or "from" or "to" or "environment")) required.Add(p.Name);
            }
            list.Add(AIFunctionFactory.CreateDeclaration(d.Name, d.Description, Schema(props, required)));
        }

        list.Add(AIFunctionFactory.CreateDeclaration(RecordHypothesis,
            "Record or revise a root-cause hypothesis. Cite only evidence ids that appear in tool results. Reuse hypothesis_id to revise.",
            Schema(new JsonObject
            {
                ["hypothesis_id"] = Str("Existing hypothesis id (e.g. H1) to revise; omit for a new hypothesis."),
                ["description"] = Str("A testable claim about the cause."),
                ["status"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("proposed", "investigating", "supported", "refuted", "inconclusive") },
                ["supporting_evidence_ids"] = Arr("Evidence ids that support the hypothesis."),
                ["contradicting_evidence_ids"] = Arr("Evidence ids that contradict the hypothesis."),
                ["missing_evidence"] = Arr("What evidence is still needed to confirm or refute it.")
            }, new JsonArray("description", "status"))));

        list.Add(AIFunctionFactory.CreateDeclaration(Conclude,
            "Finish the investigation. Call exactly once when evidence is sufficient or more calls will not help.",
            Schema(new JsonObject
            {
                ["outcome"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("concluded", "inconclusive") },
                ["summary"] = Str("Executive summary; cite evidence ids; state what is unknown."),
                ["summary_evidence_ids"] = Arr("Evidence ids cited by the summary."),
                ["recommendations"] = new JsonObject
                {
                    ["type"] = "array",
                    ["description"] = "Next steps for humans.",
                    ["items"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JsonObject
                        {
                            ["action"] = Str("What to do."),
                            ["kind"] = new JsonObject { ["type"] = "string", ["enum"] = new JsonArray("verification", "remediation") },
                            ["evidence_ids"] = Arr("Supporting evidence ids.")
                        },
                        ["required"] = new JsonArray("action", "kind")
                    }
                }
            }, new JsonArray("outcome", "summary"))));
        return list;
    }

    private static JsonObject Str(string d) => new() { ["type"] = "string", ["description"] = d };
    private static JsonObject Arr(string d) => new() { ["type"] = "array", ["description"] = d, ["items"] = new JsonObject { ["type"] = "string" } };

    private static JsonElement Schema(JsonObject props, JsonArray required)
    {
        var o = new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = required };
        return JsonSerializer.SerializeToElement(o);
    }
}

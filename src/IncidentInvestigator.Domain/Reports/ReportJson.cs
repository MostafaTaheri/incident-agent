using System.Text.Json;

namespace IncidentInvestigator.Domain.Reports;

/// <summary>Serializer settings shared by report storage and the API.</summary>
public static class ReportJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(), new InvestigationIdJson() }
    };

    private sealed class InvestigationIdJson : System.Text.Json.Serialization.JsonConverter<InvestigationId>
    {
        public override InvestigationId Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => new(Guid.Parse(r.GetString()!));
        public override void Write(Utf8JsonWriter w, InvestigationId v, JsonSerializerOptions o) => w.WriteStringValue(v.Value);
    }
}

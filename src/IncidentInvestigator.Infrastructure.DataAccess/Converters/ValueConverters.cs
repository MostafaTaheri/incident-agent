using System.Text.Json;
using System.Text.Json.Serialization;
using IncidentInvestigator.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace IncidentInvestigator.Infrastructure.DataAccess.Converters;

internal static class DbJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static string To<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T From<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)!;
}

public sealed class InvestigationIdConverter() : ValueConverter<InvestigationId, Guid>(v => v.Value, v => new InvestigationId(v));
public sealed class EvidenceIdConverter() : ValueConverter<EvidenceId, string>(v => v.Value, v => new EvidenceId(v));
public sealed class HypothesisIdConverter() : ValueConverter<HypothesisId, string>(v => v.Value, v => new HypothesisId(v));

/// <summary>Stores every <see cref="DateTimeOffset"/> as a UTC <see cref="DateTime"/> so ordering and comparison work on every provider.</summary>
public sealed class UtcDateTimeOffsetConverter() : ValueConverter<DateTimeOffset, DateTime>(
    v => v.UtcDateTime, v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

public sealed class NullableUtcDateTimeOffsetConverter() : ValueConverter<DateTimeOffset?, DateTime?>(
    v => v == null ? null : v.Value.UtcDateTime, v => v == null ? null : new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)));

/// <summary>Serializes a value object to a JSON text column.</summary>
public sealed class JsonValueConverter<T>(JsonSerializerOptions? options = null) : ValueConverter<T, string>(
    v => JsonSerializer.Serialize(v, options ?? DbJson.Options),
    v => JsonSerializer.Deserialize<T>(v, options ?? DbJson.Options)!);

/// <summary>Change tracking by serialized form, so replacing an immutable value object with an equal one is not an update.</summary>
public sealed class JsonValueComparer<T>(JsonSerializerOptions? options = null) : ValueComparer<T>(
    (a, b) => JsonSerializer.Serialize(a, options ?? DbJson.Options) == JsonSerializer.Serialize(b, options ?? DbJson.Options),
    v => JsonSerializer.Serialize(v, options ?? DbJson.Options).GetHashCode(),
    v => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, options ?? DbJson.Options), options ?? DbJson.Options)!);

public static class PropertyBuilderExtensions
{
    public static Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<T> HasJsonConversion<T>(
        this Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<T> builder, JsonSerializerOptions? options = null) =>
        builder.HasConversion(new JsonValueConverter<T>(options), new JsonValueComparer<T>(options));

    /// <summary>Maps a list of ids as a JSON array of their raw values (compact and provider-neutral).</summary>
    public static Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<List<EvidenceId>> HasEvidenceIdListConversion(
        this Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<List<EvidenceId>> builder) =>
        builder.HasConversion(
            new ValueConverter<List<EvidenceId>, string>(
                v => DbJson.To(v.Select(e => e.Value).ToArray()),
                v => DbJson.From<string[]>(v).Select(s => new EvidenceId(s)).ToList()),
            new ValueComparer<List<EvidenceId>>(
                (a, b) => a!.SequenceEqual(b!),
                v => v.Aggregate(0, (h, e) => HashCode.Combine(h, e.Value)),
                v => v.ToList()));
}

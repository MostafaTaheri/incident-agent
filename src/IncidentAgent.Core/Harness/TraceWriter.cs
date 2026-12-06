using System.Text.Json;

namespace IncidentAgent.Harness;

/// <summary>Appends one JSON line per event so any run can be replayed/inspected.</summary>
public sealed class TraceWriter : IDisposable
{
    private static readonly JsonSerializerOptions Opts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly StreamWriter? _w;
    public TraceWriter(string? path)
    {
        if (path is null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _w = new StreamWriter(path, false) { AutoFlush = true };
    }
    public void Write(string type, object data) =>
        _w?.WriteLine(JsonSerializer.Serialize(new { ts = DateTimeOffset.UtcNow, type, data }, Opts));
    public void Dispose() => _w?.Dispose();
}

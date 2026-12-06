using IncidentInvestigator.Domain.Messages;
using IncidentInvestigator.Infrastructure.External.Observability;
using System.Diagnostics;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.Redis;

/// <summary>Read-only Redis diagnostics: PING, INFO and SLOWLOG GET only; admin commands are disabled.</summary>
public sealed class RedisDiagnosticsSource(IOptions<RedisOptions> options, TimeProvider time) : IInfrastructureSource, IAsyncDisposable
{
    private readonly RedisOptions _o = options.Value;
    private ConnectionMultiplexer? _mux;

    public bool Supports(string kind) => !string.IsNullOrWhiteSpace(_o.ConnectionString) && kind.StartsWith("redis.", StringComparison.Ordinal);

    public async Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery q, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        ConnectionMultiplexer mux;
        try { mux = _mux ??= await ConnectionMultiplexer.ConnectAsync(ConfigurationOptions.Parse(_o.ConnectionString!).Also(c => { c.AllowAdmin = false; c.AbortOnConnectFail = false; c.ConnectTimeout = 3000; })); }
        catch (RedisException ex) { throw new TransientToolException("Redis is unreachable: " + ex.GetType().Name); }
        var server = mux.GetServers().FirstOrDefault(s => !s.IsReplica) ?? mux.GetServers().FirstOrDefault()
                     ?? throw new InvalidOperationException("No Redis endpoints available.");
        var list = new List<InfraObservation>();

        if (q.Kind == "redis.latency")
        {
            var ping = await mux.GetDatabase().PingAsync();
            list.Add(new InfraObservation(now, q.Service, $"Redis PING round-trip: {ping.TotalMilliseconds:0.##} ms"));
            foreach (var e in await server.SlowlogGetAsync(5))
                list.Add(new InfraObservation(new DateTimeOffset(e.Time, TimeSpan.Zero), q.Service, $"Slow command ({e.Duration.TotalMilliseconds:0.#} ms): {e.Arguments.FirstOrDefault()}"));
            return list;
        }

        var info = (await server.InfoAsync()).SelectMany(g => g).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        string V(string k) => info.GetValueOrDefault(k, "?");
        list.Add(new InfraObservation(now, q.Service,
            $"Redis: {V("connected_clients")} clients ({V("blocked_clients")} blocked), memory {V("used_memory_human")} of max {V("maxmemory_human")}, " +
            $"evicted_keys={V("evicted_keys")}, rejected_connections={V("rejected_connections")}, keyspace_misses={V("keyspace_misses")}, role={V("role")}, uptime_s={V("uptime_in_seconds")}"));
        return list;
    }

    public async ValueTask DisposeAsync() { if (_mux is not null) await _mux.CloseAsync(); }
}

internal static class RedisExt { public static T Also<T>(this T v, Action<T> a) { a(v); return v; } }

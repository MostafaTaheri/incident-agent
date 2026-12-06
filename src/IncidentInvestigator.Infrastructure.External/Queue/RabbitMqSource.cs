using IncidentInvestigator.Domain.Messages;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using IncidentInvestigator.Infrastructure.External.Observability;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Extensions.Options;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.Queue;

/// <summary>Read-only RabbitMQ management API reader (GET /api/queues/{vhost}).</summary>
public sealed class RabbitMqSource(HttpClient http, IOptions<RabbitMqOptions> options, TimeProvider time) : IInfrastructureSource
{
    private readonly RabbitMqOptions _o = options.Value;
    public bool Supports(string kind) => !string.IsNullOrWhiteSpace(_o.BaseUrl) && kind.StartsWith("queue.", StringComparison.Ordinal);

    public async Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery q, CancellationToken ct)
    {
        var svc = Safe.Identifier(q.Service);
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{_o.BaseUrl!.TrimEnd('/')}/api/queues/{Uri.EscapeDataString(_o.VirtualHost)}");
        if (_o.Username is not null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_o.Username}:{_o.Password}")));
        using var doc = await Http.SendJsonAsync(http, req, "RabbitMQ", ct);
        var now = time.GetUtcNow();
        var list = new List<InfraObservation>();
        foreach (var queue in doc.RootElement.EnumerateArray())
        {
            var name = Http.Str(queue, "name") ?? "?";
            if (_o.FilterByService && !name.Contains(svc, StringComparison.OrdinalIgnoreCase)) continue;
            if (q.Kind == "queue.backlog")
                list.Add(new InfraObservation(now, q.Service, $"Queue {name}: {Http.Str(queue, "messages") ?? "0"} messages ({Http.Str(queue, "messages_ready") ?? "0"} ready, {Http.Str(queue, "messages_unacknowledged") ?? "0"} unacked); " +
                    $"publish rate {Http.Str(queue, "message_stats.publish_details.rate") ?? "n/a"}/s, ack rate {Http.Str(queue, "message_stats.ack_details.rate") ?? "n/a"}/s"));
            else
                list.Add(new InfraObservation(now, q.Service, $"Queue {name}: {Http.Str(queue, "consumers") ?? "0"} consumer(s), utilisation {Http.Str(queue, "consumer_utilisation") ?? "n/a"}, state {Http.Str(queue, "state")}"));
        }
        return list.Take(25).ToList();
    }
}

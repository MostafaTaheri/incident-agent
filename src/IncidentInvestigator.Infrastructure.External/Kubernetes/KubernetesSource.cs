using IncidentInvestigator.Domain.Messages;
using System.Text.Json;
using IncidentInvestigator.Infrastructure.External.Observability;
using IncidentInvestigator.Infrastructure.External.Sources;
using Microsoft.Extensions.Options;

using IncidentInvestigator.Infrastructure.External.Options;
namespace IncidentInvestigator.Infrastructure.External.Kubernetes;

/// <summary>
/// Read-only Kubernetes access using GET requests only, restricted to one namespace. Pair with an RBAC Role granting
/// only get/list on pods, events, deployments, replicasets and pod metrics (see docs/kubernetes-rbac.yaml).
/// </summary>
public sealed class KubernetesSource(HttpClient http, IOptions<KubernetesOptions> options) : IInfrastructureSource, IDeploymentSource, IHealthSource
{
    private readonly KubernetesOptions _o = options.Value;

    private static readonly HashSet<string> Kinds = ["k8s.pods", "k8s.restarts", "k8s.deployment", "k8s.events", "k8s.resources"];
    public bool Supports(string kind) => Kinds.Contains(kind);

    public async Task<IReadOnlyList<InfraObservation>> QueryAsync(InfraQuery q, CancellationToken ct) => q.Kind switch
    {
        "k8s.pods" => await PodsAsync(q, restarts: false, ct),
        "k8s.restarts" => await PodsAsync(q, restarts: true, ct),
        "k8s.deployment" => await DeploymentAsync(q, ct),
        "k8s.events" => await EventsAsync(q, ct),
        "k8s.resources" => await ResourcesAsync(q, ct),
        _ => []
    };

    private string Selector(string service) => $"labelSelector={Uri.EscapeDataString($"{_o.ServiceLabel}={Safe.Identifier(service)}")}";
    private string Ns => Uri.EscapeDataString(Safe.Identifier(_o.Namespace, "namespace"));

    private async Task<JsonDocument> FetchAsync(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(_o.ApiServer.TrimEnd('/') + "/"), path.TrimStart('/')));
        var token = _o.Token ?? (File.Exists(_o.TokenPath) ? (await File.ReadAllTextAsync(_o.TokenPath, ct)).Trim() : null);
        if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new("Bearer", token);
        return await Http.SendJsonAsync(http, req, "Kubernetes", ct);
    }

    private async Task<IReadOnlyList<InfraObservation>> PodsAsync(InfraQuery q, bool restarts, CancellationToken ct)
    {
        using var doc = await FetchAsync($"/api/v1/namespaces/{Ns}/pods?{Selector(q.Service)}", ct);
        var list = new List<InfraObservation>();
        foreach (var pod in Items(doc))
        {
            var name = Http.Str(pod, "metadata.name") ?? "?";
            var phase = Http.Str(pod, "status.phase") ?? "Unknown";
            var statuses = Http.Path(pod, "status.containerStatuses") is { ValueKind: JsonValueKind.Array } cs ? cs.EnumerateArray().ToList() : [];
            var ready = statuses.Count(s => s.TryGetProperty("ready", out var r) && r.GetBoolean());
            var restartCount = statuses.Sum(s => s.TryGetProperty("restartCount", out var r) ? r.GetInt32() : 0);
            var last = statuses.Select(s => Http.Path(s, "lastState.terminated")).FirstOrDefault(t => t is not null);
            var waiting = statuses.Select(s => Http.Str(s, "state.waiting.reason")).FirstOrDefault(r => r is not null);
            var lastText = last is { } t ? $"; last termination: {Http.Str(t, "reason")} (exit code {Http.Str(t, "exitCode")}) at {Http.Str(t, "finishedAt")}" : "";
            var at = DateTimeOffset.TryParse(last is { } t2 ? Http.Str(t2, "finishedAt") : Http.Str(pod, "status.startTime"), out var parsed) ? parsed.ToUniversalTime() : q.To;
            if (restarts && restartCount == 0) continue;
            list.Add(new InfraObservation(at, q.Service,
                restarts ? $"Pod {name} restarted {restartCount} time(s){lastText}"
                         : $"Pod {name}: phase {phase}, {ready}/{statuses.Count} containers ready, {restartCount} restart(s){(waiting is null ? "" : $", waiting: {waiting}")}{lastText}"));
        }
        return list;
    }

    private async Task<IReadOnlyList<InfraObservation>> DeploymentAsync(InfraQuery q, CancellationToken ct)
    {
        using var doc = await FetchAsync($"/apis/apps/v1/namespaces/{Ns}/deployments?{Selector(q.Service)}", ct);
        return Items(doc).Select(d =>
        {
            var spec = Http.Str(d, "spec.replicas") ?? "?"; var ready = Http.Str(d, "status.readyReplicas") ?? "0";
            var updated = Http.Str(d, "status.updatedReplicas") ?? "0"; var avail = Http.Str(d, "status.availableReplicas") ?? "0";
            var conditions = Http.Path(d, "status.conditions") is { ValueKind: JsonValueKind.Array } c
                ? string.Join("; ", c.EnumerateArray().Select(x => $"{Http.Str(x, "type")}={Http.Str(x, "status")}" + (Http.Str(x, "reason") is { } r ? $" ({r})" : ""))) : "";
            return new InfraObservation(q.To, q.Service, $"Deployment {Http.Str(d, "metadata.name")}: desired {spec}, ready {ready}, updated {updated}, available {avail}. Conditions: {conditions}");
        }).ToList();
    }

    private async Task<IReadOnlyList<InfraObservation>> EventsAsync(InfraQuery q, CancellationToken ct)
    {
        using var doc = await FetchAsync($"/api/v1/namespaces/{Ns}/events", ct);
        var svc = Safe.Identifier(q.Service);
        var list = new List<InfraObservation>();
        foreach (var e in Items(doc))
        {
            var obj = Http.Str(e, "involvedObject.name") ?? "";
            if (!obj.StartsWith(svc, StringComparison.OrdinalIgnoreCase)) continue;
            if (!DateTimeOffset.TryParse(Http.Str(e, "lastTimestamp") ?? Http.Str(e, "eventTime") ?? Http.Str(e, "metadata.creationTimestamp"), out var at)) continue;
            at = at.ToUniversalTime();
            if (at < q.From || at > q.To) continue;
            list.Add(new InfraObservation(at, q.Service, $"{Http.Str(e, "type")} {Http.Str(e, "reason")} on {obj} (x{Http.Str(e, "count") ?? "1"}): {Http.Str(e, "message")}"));
        }
        return list.OrderBy(x => x.At).ToList();
    }

    private async Task<IReadOnlyList<InfraObservation>> ResourcesAsync(InfraQuery q, CancellationToken ct)
    {
        using var pods = await FetchAsync($"/api/v1/namespaces/{Ns}/pods?{Selector(q.Service)}", ct);
        var limits = new Dictionary<string, string>();
        foreach (var pod in Items(pods))
            if (Http.Path(pod, "spec.containers") is { ValueKind: JsonValueKind.Array } cs)
                foreach (var c in cs.EnumerateArray())
                    limits[$"{Http.Str(pod, "metadata.name")}/{Http.Str(c, "name")}"] =
                        $"requests cpu={Http.Str(c, "resources.requests.cpu") ?? "-"} mem={Http.Str(c, "resources.requests.memory") ?? "-"}, limits cpu={Http.Str(c, "resources.limits.cpu") ?? "-"} mem={Http.Str(c, "resources.limits.memory") ?? "-"}";
        var list = new List<InfraObservation>();
        try
        {
            using var metrics = await FetchAsync($"/apis/metrics.k8s.io/v1beta1/namespaces/{Ns}/pods?{Selector(q.Service)}", ct);
            foreach (var pm in Items(metrics))
                if (Http.Path(pm, "containers") is { ValueKind: JsonValueKind.Array } cs)
                    foreach (var c in cs.EnumerateArray())
                    {
                        var key = $"{Http.Str(pm, "metadata.name")}/{Http.Str(c, "name")}";
                        list.Add(new InfraObservation(q.To, q.Service, $"Container {key}: usage cpu={Http.Str(c, "usage.cpu")} mem={Http.Str(c, "usage.memory")}; {(limits.TryGetValue(key, out var l) ? l : "limits unknown")}"));
                    }
        }
        catch (InvalidOperationException) { list.AddRange(limits.Select(kv => new InfraObservation(q.To, q.Service, $"Container {kv.Key}: {kv.Value} (usage unavailable: metrics API not accessible)"))); }
        return list;
    }

    // ---- deployments (ReplicaSet rollout history) ----
    public async Task<IReadOnlyList<DeploymentRecord>> ListAsync(string service, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        using var doc = await FetchAsync($"/apis/apps/v1/namespaces/{Ns}/replicasets?{Selector(service)}", ct);
        var sets = Items(doc).Select(rs => (At: DateTimeOffset.TryParse(Http.Str(rs, "metadata.creationTimestamp"), out var d) ? d.ToUniversalTime() : default,
            Image: Http.Path(rs, "spec.template.spec.containers") is { ValueKind: JsonValueKind.Array } c && c.GetArrayLength() > 0 ? Http.Str(c[0], "image") : null,
            Revision: Http.Str(rs, "metadata.annotations.deployment.kubernetes.io/revision"))).Where(x => x.At != default).OrderBy(x => x.At).ToList();
        var list = new List<DeploymentRecord>();
        for (var i = 0; i < sets.Count; i++)
        {
            if (sets[i].At < from || sets[i].At > to) continue;
            list.Add(new DeploymentRecord(sets[i].At, service, ImageTag(sets[i].Image), i > 0 ? ImageTag(sets[i - 1].Image) : null,
                $"rollout revision {sets[i].Revision ?? "?"} (image {sets[i].Image})", null));
        }
        return list;
    }

    // ---- health ----
    public async Task<HealthRecord?> GetAsync(string service, CancellationToken ct)
    {
        using var doc = await FetchAsync($"/apis/apps/v1/namespaces/{Ns}/deployments?{Selector(service)}", ct);
        var d = Items(doc).FirstOrDefault();
        if (d.ValueKind != JsonValueKind.Object) return null;
        _ = int.TryParse(Http.Str(d, "spec.replicas"), out var desired);
        _ = int.TryParse(Http.Str(d, "status.availableReplicas"), out var avail);
        var status = desired == 0 ? "Stopped" : avail == 0 ? "Down" : avail < desired ? "Degraded" : "Healthy";
        return new HealthRecord(DateTimeOffset.UtcNow, service, status, $"{avail}/{desired} replicas available");
    }

    private static string ImageTag(string? image) => image is null ? "unknown" : image.Contains(':') ? image[(image.LastIndexOf(':') + 1)..] : "latest";
    private static IEnumerable<JsonElement> Items(JsonDocument d) => d.RootElement.TryGetProperty("items", out var items) ? items.EnumerateArray().Select(i => i.Clone()).ToList() : [];
}

public static class KubernetesHttp
{
    /// <summary>Trusts the in-cluster CA when one is configured; otherwise the system trust store is used.</summary>
    public static HttpMessageHandler CreateHandler(KubernetesOptions o)
    {
        var handler = new HttpClientHandler();
        if (!string.IsNullOrWhiteSpace(o.CaCertificatePath) && File.Exists(o.CaCertificatePath))
        {
            var ca = System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificateFromFile(o.CaCertificatePath);
            handler.ServerCertificateCustomValidationCallback = (_, cert, chain, errors) =>
            {
                if (errors == System.Net.Security.SslPolicyErrors.None) return true;
                if (cert is null || chain is null) return false;
                chain.ChainPolicy.TrustMode = System.Security.Cryptography.X509Certificates.X509ChainTrustMode.CustomRootTrust;
                chain.ChainPolicy.CustomTrustStore.Add(ca);
                return chain.Build(cert);
            };
        }
        return handler;
    }
}

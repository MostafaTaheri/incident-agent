using IncidentInvestigator.Infrastructure.External.Options;
using IncidentInvestigator.Domain.Messages;
using System.Net;
using System.Text;
using IncidentInvestigator.Infrastructure.External.Kubernetes;
using IncidentInvestigator.Infrastructure.External.Observability.Elasticsearch;
using IncidentInvestigator.Infrastructure.External.Observability.Prometheus;
using IncidentInvestigator.Infrastructure.External.Observability.Sentry;
using IncidentInvestigator.Infrastructure.External.Queue;
using IncidentInvestigator.Infrastructure.External.SqlServer;
using IncidentInvestigator.Infrastructure.External.Sources;
using IncidentInvestigator.UnitTests.Support;
using Microsoft.Extensions.Options;

namespace IncidentInvestigator.UnitTests;

public sealed class FakeHandler(Func<HttpRequestMessage, (HttpStatusCode, string)> respond) : HttpMessageHandler
{
    public List<(HttpMethod Method, string Url, string? Body)> Requests { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add((request.Method, request.RequestUri!.ToString(), request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
        var (code, body) = respond(request);
        return new HttpResponseMessage(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

public class ElasticsearchSourceTests
{
    private static readonly DateTimeOffset T = TestHost.Anchor;

    [Fact]
    public async Task BuildsTemplatedQuery_AndParsesHits()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, """
            {"hits":{"hits":[
              {"_source":{"@timestamp":"2026-01-15T10:58:00Z","service":{"name":"checkout-service"},"log":{"level":"error"},"message":"NullReferenceException in TaxClient","trace":{"id":"c-1"},"error":{"stack_trace":"at TaxClient.Calculate"}}},
              {"_source":{"@timestamp":"2026-01-15T10:59:00Z","service.name":"checkout-service","log.level":"warn","message":"retrying"}}]}}
            """));
        var src = new ElasticsearchLogSource(new HttpClient(h) { BaseAddress = new Uri("http://es") }, Options.Create(new ElasticsearchOptions { BaseUrl = "http://es", ApiKey = "k" }));
        var logs = await src.SearchAsync(new LogQuery("checkout-service", T, T.AddHours(2), "Null\" } ], \"query\": {", "error", null, true, 50), default);

        Assert.Equal(2, logs.Count);
        Assert.Equal("c-1", logs[0].CorrelationId);
        Assert.Equal("at TaxClient.Calculate", logs[0].Exception);
        Assert.Equal("warn", logs[1].Level);
        var req = h.Requests.Single();
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.EndsWith("/logs-*/_search", req.Url);
        // The hostile text stays inside a JSON string; the query structure is unchanged.
        using var doc = System.Text.Json.JsonDocument.Parse(req.Body!);
        var filters = doc.RootElement.GetProperty("query").GetProperty("bool").GetProperty("filter");
        Assert.Equal(5, filters.GetArrayLength());
        Assert.Contains("exists", filters[4].ToString());
        Assert.Equal(51, doc.RootElement.GetProperty("size").GetInt32());
    }

    [Fact]
    public async Task RejectsHostileServiceNames_BeforeAnyRequest()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, "{}"));
        var src = new ElasticsearchLogSource(new HttpClient(h), Options.Create(new ElasticsearchOptions()));
        await Assert.ThrowsAsync<ArgumentException>(() => src.SearchAsync(new LogQuery("x\" OR 1=1", T, T.AddHours(1), null, null, null, false, 10), default));
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task ServerError_IsTransient_ClientError_IsPermanent_AndBodiesAreNotEchoed()
    {
        var src5 = new ElasticsearchLogSource(new HttpClient(new FakeHandler(_ => (HttpStatusCode.BadGateway, "secret-body"))), Options.Create(new ElasticsearchOptions()));
        var ex5 = await Assert.ThrowsAsync<IncidentInvestigator.Domain.Messages.TransientToolException>(() => src5.SearchAsync(new LogQuery("svc", T, T.AddHours(1), null, null, null, false, 10), default));
        Assert.DoesNotContain("secret-body", ex5.Message);
        var src4 = new ElasticsearchLogSource(new HttpClient(new FakeHandler(_ => (HttpStatusCode.Unauthorized, "secret-body"))), Options.Create(new ElasticsearchOptions()));
        var ex4 = await Assert.ThrowsAsync<InvalidOperationException>(() => src4.SearchAsync(new LogQuery("svc", T, T.AddHours(1), null, null, null, false, 10), default));
        Assert.DoesNotContain("secret-body", ex4.Message);
    }
}

public class PrometheusSourceTests
{
    private static string Series(params (long ts, double v)[] pts) =>
        "{\"status\":\"success\",\"data\":{\"result\":[{\"values\":[" + string.Join(",", pts.Select(p => $"[{p.ts},\"{p.v.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"]")) + "]}]}}";

    [Fact]
    public async Task QueriesTemplatedPromQl_AndComputesBaselineFromShiftedWindow()
    {
        var from = TestHost.Anchor; var to = from.AddHours(1);
        var h = new FakeHandler(r =>
        {
            var start = long.Parse(System.Web.HttpUtility.ParseQueryString(r.RequestUri!.Query)["start"]!);
            return start == from.ToUnixTimeSeconds()
                ? (HttpStatusCode.OK, Series((from.ToUnixTimeSeconds(), 10), (from.ToUnixTimeSeconds() + 60, 14)))
                : (HttpStatusCode.OK, Series((start, 0.4), (start + 60, 0.6)));
        });
        var src = new PrometheusMetricSource(new HttpClient(h), Options.Create(new PrometheusOptions { BaseUrl = "http://prom" }));
        var series = await src.QueryAsync(new MetricQuery("checkout-service", MetricKind.ErrorRate, from, to), default);

        Assert.NotNull(series);
        Assert.Equal(2, series.Points.Count);
        Assert.Equal(0.5, series.Baseline!.Value, 3);
        Assert.Equal("%", series.Unit);
        Assert.Equal(2, h.Requests.Count);
        var q = System.Web.HttpUtility.ParseQueryString(new Uri(h.Requests[0].Url).Query)["query"]!;
        Assert.Contains("service=\"checkout-service\"", q);
        Assert.DoesNotContain("{service}", q);
        var shifted = long.Parse(System.Web.HttpUtility.ParseQueryString(new Uri(h.Requests[1].Url).Query)["start"]!);
        Assert.Equal(from.AddHours(-24).ToUnixTimeSeconds(), shifted);
    }

    [Fact]
    public async Task BaselineFailure_DoesNotFailTheQuery()
    {
        var n = 0;
        var h = new FakeHandler(_ => ++n == 1 ? (HttpStatusCode.OK, Series((1768471200, 5))) : (HttpStatusCode.InternalServerError, ""));
        var src = new PrometheusMetricSource(new HttpClient(h), Options.Create(new PrometheusOptions()));
        var s = await src.QueryAsync(new MetricQuery("svc", MetricKind.Cpu, TestHost.Anchor, TestHost.Anchor.AddHours(1)), default);
        Assert.NotNull(s);
        Assert.Null(s.Baseline);
    }

    [Fact]
    public async Task RejectsInjectionInServiceName() =>
        await Assert.ThrowsAsync<ArgumentException>(() => new PrometheusMetricSource(new HttpClient(new FakeHandler(_ => (HttpStatusCode.OK, "{}"))), Options.Create(new PrometheusOptions()))
            .QueryAsync(new MetricQuery("a\"} or vector(1) #", MetricKind.ErrorRate, TestHost.Anchor, TestHost.Anchor.AddHours(1)), default));
}

public class SentrySourceTests
{
    [Fact]
    public async Task MapsIssues_AndUsesBearerToken()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, """
            [{"id":"1","shortId":"CHK-412","title":"NullReferenceException","culprit":"TaxClient.Calculate","count":"412","lastSeen":"2026-01-15T10:58:00Z","metadata":{"type":"NullReferenceException","value":"Object reference not set"}}]
            """));
        var http = new HttpClient(h);
        var src = new SentryExceptionSource(http, Options.Create(new SentryOptions { Organization = "acme", Token = "tok" }));
        var top = await src.TopIssuesAsync("checkout-service", TestHost.Anchor, TestHost.Anchor.AddHours(2), 5, default);
        var i = Assert.Single(top);
        Assert.Equal("CHK-412", i.IssueId);
        Assert.Equal(412, i.Count);
        Assert.Equal("TaxClient.Calculate", i.Culprit);
        Assert.Contains("/projects/acme/checkout-service/issues/", h.Requests[0].Url);
        Assert.Contains("sort=freq", h.Requests[0].Url);
    }

    [Fact]
    public async Task AffectedTransactions_ParseTagValues()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, """{"topValues":[{"value":"POST /checkout","count":300},{"value":"GET /cart","count":12}]}"""));
        var src = new SentryExceptionSource(new HttpClient(h), Options.Create(new SentryOptions { Organization = "acme" }));
        var tx = await src.AffectedTransactionsAsync("checkout-service", "CHK-412", default);
        Assert.Equal(("POST /checkout", 300), tx[0]);
    }
}

public class KubernetesSourceTests
{
    private static KubernetesSource Make(FakeHandler h, string ns = "prod") =>
        new(new HttpClient(h) { BaseAddress = new Uri("https://k8s") }, Options.Create(new KubernetesOptions { ApiServer = "https://k8s", Namespace = ns, Token = "t" }));

    [Fact]
    public async Task Pods_ReportOomKills_AndOnlyUseGetOnTheConfiguredNamespace()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, """
            {"items":[{"metadata":{"name":"checkout-abc"},"status":{"phase":"Running","startTime":"2026-01-15T10:00:00Z",
              "containerStatuses":[{"ready":false,"restartCount":4,"state":{"waiting":{"reason":"CrashLoopBackOff"}},
                "lastState":{"terminated":{"reason":"OOMKilled","exitCode":137,"finishedAt":"2026-01-15T10:57:00Z"}}}]}}]}
            """));
        var src = Make(h);
        var obs = await src.QueryAsync(new InfraQuery("k8s.pods", "checkout", TestHost.Anchor, TestHost.Anchor.AddHours(2)), default);
        var o = Assert.Single(obs);
        Assert.Contains("OOMKilled", o.Summary);
        Assert.Contains("CrashLoopBackOff", o.Summary);
        Assert.All(h.Requests, r => { Assert.Equal(HttpMethod.Get, r.Method); Assert.Contains("/namespaces/prod/", r.Url); });
        var restarts = await src.QueryAsync(new InfraQuery("k8s.restarts", "checkout", TestHost.Anchor, TestHost.Anchor.AddHours(2)), default);
        Assert.Contains("restarted 4", Assert.Single(restarts).Summary);
    }

    [Fact]
    public async Task Events_AreFilteredByServiceAndWindow()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, """
            {"items":[
             {"type":"Warning","reason":"OOMKilling","count":3,"message":"Memory cgroup out of memory","lastTimestamp":"2026-01-15T10:57:00Z","involvedObject":{"name":"checkout-abc"}},
             {"type":"Normal","reason":"Pulled","message":"x","lastTimestamp":"2026-01-15T10:10:00Z","involvedObject":{"name":"other-xyz"}},
             {"type":"Normal","reason":"Old","message":"x","lastTimestamp":"2025-12-01T10:10:00Z","involvedObject":{"name":"checkout-abc"}}]}
            """));
        var obs = await Make(h).QueryAsync(new InfraQuery("k8s.events", "checkout", TestHost.Anchor, TestHost.Anchor.AddHours(2)), default);
        Assert.Contains("OOMKilling", Assert.Single(obs).Summary);
    }

    [Fact]
    public async Task ReplicaSets_BecomeDeploymentHistory_AndHealthReflectsReplicas()
    {
        var h = new FakeHandler(r => r.RequestUri!.AbsolutePath.Contains("replicasets")
            ? (HttpStatusCode.OK, """
                {"items":[
                  {"metadata":{"creationTimestamp":"2026-01-10T09:00:00Z","annotations":{"deployment.kubernetes.io/revision":"6"}},"spec":{"template":{"spec":{"containers":[{"image":"reg/checkout:2.30.4"}]}}}},
                  {"metadata":{"creationTimestamp":"2026-01-15T10:55:00Z","annotations":{"deployment.kubernetes.io/revision":"7"}},"spec":{"template":{"spec":{"containers":[{"image":"reg/checkout:2.31.0"}]}}}}]}
                """)
            : (HttpStatusCode.OK, """{"items":[{"metadata":{"name":"checkout"},"spec":{"replicas":6},"status":{"availableReplicas":3}}]}"""));
        var src = Make(h);
        var deploys = await src.ListAsync("checkout", TestHost.Anchor, TestHost.Anchor.AddHours(2), default);
        var d = Assert.Single(deploys);
        Assert.Equal("2.31.0", d.Version);
        Assert.Equal("2.30.4", d.PreviousVersion);
        var health = await src.GetAsync("checkout", default);
        Assert.Equal("Degraded", health!.Status);
    }

    [Fact]
    public async Task HostileNamespaceOrServiceNames_AreRejected()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, "{\"items\":[]}"));
        await Assert.ThrowsAsync<ArgumentException>(() => Make(h, "prod/../kube-system").QueryAsync(new InfraQuery("k8s.pods", "checkout", TestHost.Anchor, TestHost.Anchor.AddHours(1)), default));
        await Assert.ThrowsAsync<ArgumentException>(() => Make(h).QueryAsync(new InfraQuery("k8s.pods", "a,b=c", TestHost.Anchor, TestHost.Anchor.AddHours(1)), default));
        Assert.Empty(h.Requests);
    }
}

public class RabbitAndSqlTests
{
    [Fact]
    public async Task RabbitMq_ReturnsOnlyQueuesOfTheService()
    {
        var h = new FakeHandler(_ => (HttpStatusCode.OK, """
            [{"name":"orders.checkout.events","messages":52000,"messages_ready":51000,"messages_unacknowledged":1000,"consumers":0,"state":"running","message_stats":{"publish_details":{"rate":120.5},"ack_details":{"rate":0}}},
             {"name":"billing.invoices","messages":3,"consumers":2}]
            """));
        var src = new RabbitMqSource(new HttpClient(h), Options.Create(new RabbitMqOptions { BaseUrl = "http://rmq", Username = "ro", Password = "pw" }), TimeProvider.System);
        var backlog = await src.QueryAsync(new InfraQuery("queue.backlog", "checkout", TestHost.Anchor, TestHost.Anchor.AddHours(1)), default);
        Assert.Contains("52000 messages", Assert.Single(backlog).Summary);
        var consumers = await src.QueryAsync(new InfraQuery("queue.consumers", "checkout", TestHost.Anchor, TestHost.Anchor.AddHours(1)), default);
        Assert.Contains("0 consumer", Assert.Single(consumers).Summary);
    }

    [Fact]
    public void SqlServerSource_OnlyHasPredefinedReadOnlyQueries_AndIsInertWithoutConfig()
    {
        foreach (var (_, sql) in SqlServerDiagnosticsSource.Queries)
        {
            Assert.StartsWith("SELECT", sql.TrimStart(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotMatch(@"(?i)\b(insert|update|delete|drop|alter|truncate|exec|merge|create|grant)\b", sql);
            if (sql.Contains("sys.dm_exec_sessions")) Assert.Contains("@svc", sql);
        }
        Assert.False(new SqlServerDiagnosticsSource(Options.Create(new SqlServerOptions()), TimeProvider.System).Supports("db.waits"));
        Assert.True(new SqlServerDiagnosticsSource(Options.Create(new SqlServerOptions { ConnectionString = "Server=x" }), TimeProvider.System).Supports("db.waits"));
        Assert.False(new SqlServerDiagnosticsSource(Options.Create(new SqlServerOptions { ConnectionString = "Server=x" }), TimeProvider.System).Supports("k8s.pods"));
    }

    [Fact]
    public async Task ServiceCatalog_ListsDownstreamAndUpstream()
    {
        var src = new ServiceCatalogSource(Options.Create(new ServiceCatalogOptions
        {
            Dependencies = new(StringComparer.OrdinalIgnoreCase) { ["checkout"] = ["payments (http)", "orders-db (database)"], ["storefront"] = ["checkout (http)"] }
        }), TimeProvider.System);
        var obs = await src.QueryAsync(new InfraQuery("dependencies", "checkout", TestHost.Anchor, TestHost.Anchor.AddHours(1)), default);
        Assert.Contains(obs, o => o.Summary.Contains("depends on: payments"));
        Assert.Contains(obs, o => o.Summary.Contains("storefront"));
    }
}

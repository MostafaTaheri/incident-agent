using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IncidentInvestigator.Infrastructure.External.AI;
using IncidentInvestigator.IntegrationTests.Support;
using Microsoft.Extensions.AI;

namespace IncidentInvestigator.IntegrationTests;

public class ApiTests
{
    private static IReadOnlyList<ScriptedTurn> HappyPath() =>
    [
        ScriptedTurn.Of(
            new ScriptedCall("record_hypothesis", new Dictionary<string, object?> { ["description"] = "Deployment 2.31.0 broke TaxClient", ["status"] = "investigating", ["supporting_evidence_ids"] = "{ev:GetRecentDeployments}" }),
            new ScriptedCall("record_hypothesis", new Dictionary<string, object?> { ["description"] = "Dependency failure", ["status"] = "investigating" }),
            new ScriptedCall("GetRecentExceptions", new Dictionary<string, object?> { ["service"] = "checkout-service" })),
        ScriptedTurn.Of(
            new ScriptedCall("record_hypothesis", new Dictionary<string, object?> { ["hypothesis_id"] = "H1", ["description"] = "Deployment 2.31.0 broke TaxClient", ["status"] = "supported", ["supporting_evidence_ids"] = "{ev:GetRecentExceptions},{ev:GetErrorRate}" }),
            new ScriptedCall("record_hypothesis", new Dictionary<string, object?> { ["hypothesis_id"] = "H2", ["description"] = "Dependency failure", ["status"] = "refuted", ["contradicting_evidence_ids"] = "{ev:GetRecentExceptions}" })),
        ScriptedTurn.Of(new ScriptedCall("conclude_investigation", new Dictionary<string, object?> { ["outcome"] = "concluded", ["summary"] = "The 2.31.0 deployment likely caused NullReferenceExceptions.", ["summary_evidence_ids"] = "{ev:GetRecentExceptions}" }))
    ];

    [Fact]
    public async Task Health_IsAnonymous()
    {
        await using var f = new ApiFactory(new ScriptedChatClient([]));
        Assert.Equal(HttpStatusCode.OK, (await f.Client(null).GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Endpoints_RequireAuthentication_AndRoles()
    {
        await using var f = new ApiFactory(new ScriptedChatClient([]));
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client(null).PostAsJsonAsync("/api/v1/investigations", ApiFactory.ValidBody())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Client("wrong").GetAsync($"/api/v1/investigations/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client(TestKeys.Reader).PostAsJsonAsync("/api/v1/investigations", ApiFactory.ValidBody())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Client(TestKeys.Reader).PostAsync($"/api/v1/investigations/{Guid.NewGuid()}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client(TestKeys.Reader).GetAsync($"/api/v1/investigations/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task FullFlow_CreatePollEvidenceHypothesesReport()
    {
        await using var f = new ApiFactory(new ScriptedChatClient(HappyPath()));
        var client = f.Client();
        var create = await client.PostAsJsonAsync("/api/v1/investigations", ApiFactory.ValidBody());
        Assert.Equal(HttpStatusCode.Accepted, create.StatusCode);
        var created = await create.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(created.GetProperty("success").GetBoolean());
        Assert.Equal(0, created.GetProperty("errors").GetArrayLength());
        var id = created.GetProperty("data").GetProperty("id").GetString()!;
        Assert.Equal($"/api/v1/investigations/{id}", create.Headers.Location?.ToString());

        var done = await ApiFactory.WaitForTerminalAsync(client, id);
        Assert.Equal("Completed", done.GetProperty("status").GetString());
        Assert.True(done.GetProperty("statistics").GetProperty("toolCalls").GetInt32() >= 5);

        var evidence = (await (await client.GetAsync($"/api/v1/investigations/{id}/evidence")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("items");
        Assert.True(evidence.GetArrayLength() >= 5);
        Assert.All(evidence.EnumerateArray(), e => Assert.StartsWith("EV-", e.GetProperty("id").GetString()));

        var hyps = (await (await client.GetAsync($"/api/v1/investigations/{id}/hypotheses")).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("items");
        Assert.Equal(2, hyps.GetArrayLength());
        Assert.Contains(hyps.EnumerateArray(), h => h.GetProperty("status").GetString() == "Supported");

        var report = await client.GetAsync($"/api/v1/investigations/{id}/report");
        Assert.Equal(HttpStatusCode.OK, report.StatusCode);
        var json = (await report.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
        Assert.Equal("Completed", json.GetProperty("outcome").GetString());
        Assert.False(json.GetProperty("isPartial").GetBoolean());

        var md = await client.GetAsync($"/api/v1/investigations/{id}/report?format=markdown");
        Assert.Equal("text/markdown", md.Content.Headers.ContentType?.MediaType);
        Assert.Contains("## Root Cause Hypotheses", await md.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("""{"serviceName":"checkout-service","environment":"production"}""", "Business-InvestigationTitleRequired")]
    [InlineData("""{"title":"t","serviceName":"x","environment":"mars"}""", "Business-EnvironmentNotAllowed")]
    [InlineData("""{"title":"t","serviceName":"x","environment":"production","from":"2026-01-10T00:00:00Z","to":"2026-01-15T00:00:00Z"}""", "Business-TimeRangeTooLong")]
    [InlineData("""{"title":"t","serviceName":"x","environment":"production","from":"2026-01-15T11:00:00Z","to":"2026-01-15T10:00:00Z"}""", "Business-TimeRangeInvalid")]
    public async Task InvalidRequests_Return400_WithErrorEnvelope(string body, string code)
    {
        await using var f = new ApiFactory(new ScriptedChatClient([]));
        var r = await f.Client().PostAsync("/api/v1/investigations", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("application/json", r.Content.Headers.ContentType?.MediaType);
        var json = await r.Content.ReadFromJsonAsync<JsonElement>();
        Assert.False(json.GetProperty("success").GetBoolean());
        Assert.Equal(code, json.GetProperty("errors")[0].GetProperty("code").GetString());
        Assert.Contains(json.GetProperty("errors")[0].GetProperty("details").EnumerateArray(), d => d.GetString()!.StartsWith("CorrelationId: "));
    }

    [Fact]
    public async Task MalformedJson_Returns400_ValidationError()
    {
        await using var f = new ApiFactory(new ScriptedChatClient([]));
        var r = await f.Client().PostAsync("/api/v1/investigations", new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal("ValidationError", (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task OverlongIdempotencyKey_Returns400()
    {
        await using var f = new ApiFactory(new ScriptedChatClient([]));
        var client = f.Client();
        client.DefaultRequestHeaders.Add("Idempotency-Key", new string('k', 201));
        var r = await client.PostAsJsonAsync("/api/v1/investigations", ApiFactory.ValidBody());
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task IdempotencyKey_ReturnsTheSameInvestigation()
    {
        await using var f = new ApiFactory(new ScriptedChatClient(HappyPath()));
        var client = f.Client();
        client.DefaultRequestHeaders.Add("Idempotency-Key", "abc-123");
        var first = await client.PostAsJsonAsync("/api/v1/investigations", ApiFactory.ValidBody());
        var second = await client.PostAsJsonAsync("/api/v1/investigations", ApiFactory.ValidBody());
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetString(),
                     (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetString());
    }

    [Fact]
    public async Task UnknownInvestigation_Returns404_OnEveryRoute()
    {
        await using var f = new ApiFactory(new ScriptedChatClient([]));
        var c = f.Client(); var id = Guid.NewGuid();
        foreach (var path in new[] { "", "/evidence", "/hypotheses", "/report" })
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/investigations/{id}{path}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/v1/investigations/{id}/cancel", null)).StatusCode);
        var notFound = await c.GetAsync("/api/v1/investigations/not-a-guid");
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        Assert.Equal("NotFound", (await notFound.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors")[0].GetProperty("code").GetString());
        var missing = await c.GetAsync($"/api/v1/investigations/{id}");
        Assert.Equal("NotFound-InvestigationNotFound", (await missing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors")[0].GetProperty("code").GetString());
    }

    [Fact]
    public async Task Cancel_RunningInvestigation_EndsCancelled_WithPartialReport_AndTerminalCancelIs409()
    {
        await using var f = new ApiFactory(new BlockingChatClient());
        var client = f.Client();
        var created = await (await client.PostAsJsonAsync("/api/v1/investigations", ApiFactory.ValidBody())).Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("data").GetProperty("id").GetString()!;

        // Wait until the run is actually executing, then check the report is "not ready".
        for (var i = 0; i < 100; i++) { if ((await client.GetFromJsonAsync<JsonElement>($"/api/v1/investigations/{id}")).GetProperty("data").GetProperty("status").GetString() == "Analyzing") break; await Task.Delay(50); }
        var notReady = await client.GetAsync($"/api/v1/investigations/{id}/report");
        Assert.Equal(HttpStatusCode.Conflict, notReady.StatusCode);
        Assert.Equal("Conflict-InvestigationNotFinished", (await notReady.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors")[0].GetProperty("code").GetString());

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync($"/api/v1/investigations/{id}/cancel", null)).StatusCode);
        var done = await ApiFactory.WaitForTerminalAsync(client, id);
        Assert.Equal("Cancelled", done.GetProperty("status").GetString());

        var report = (await client.GetFromJsonAsync<JsonElement>($"/api/v1/investigations/{id}/report")).GetProperty("data");
        Assert.True(report.GetProperty("isPartial").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/investigations/{id}/cancel", null)).StatusCode);
    }
}

public sealed class BlockingChatClient : IChatClient
{
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return new ChatResponse();
    }
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

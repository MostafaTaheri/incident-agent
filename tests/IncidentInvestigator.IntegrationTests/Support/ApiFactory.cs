using System.Net.Http.Json;
using System.Text.Json;
using IncidentInvestigator.Infrastructure.External.AI;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace IncidentInvestigator.IntegrationTests.Support;

public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public static class TestKeys
{
    public const string Investigator = "test-investigator-key";
    public const string Reader = "test-reader-key";
}

public sealed class ApiFactory(IChatClient chat) : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Anchor = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Auth:Keys:0:Name", "ops");
        builder.UseSetting("Auth:Keys:0:Key", TestKeys.Investigator);
        builder.UseSetting("Auth:Keys:0:Roles:0", "Investigator");
        builder.UseSetting("Auth:Keys:1:Name", "viewer");
        builder.UseSetting("Auth:Keys:1:Key", TestKeys.Reader);
        builder.UseSetting("Auth:Keys:1:Roles:0", "Reader");
        builder.UseSetting("Retention:RetentionDays", "0");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<IChatClient>();
            s.AddSingleton(chat);
            s.RemoveAll<TimeProvider>();
            s.AddSingleton<TimeProvider>(new FixedTimeProvider(Anchor.AddMinutes(90)));
        });
    }

    public HttpClient Client(string? key = TestKeys.Investigator)
    {
        var c = CreateClient();
        if (key is not null) c.DefaultRequestHeaders.Add("X-Api-Key", key);
        return c;
    }

    public static object ValidBody() => new
    {
        title = "Checkout failures",
        description = "Customers see HTTP 500 on checkout",
        severity = "High",
        serviceName = "checkout-service",
        environment = "production",
        incidentStart = Anchor.AddMinutes(60),
        from = Anchor,
        to = Anchor.AddMinutes(90)
    };

    public static async Task<JsonElement> WaitForTerminalAsync(HttpClient client, string id, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(20));
        while (DateTime.UtcNow < deadline)
        {
            var r = await client.GetAsync($"/api/v1/investigations/{id}");
            var body = (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data");
            if (body.GetProperty("isTerminal").GetBoolean()) return body;
            await Task.Delay(50);
        }
        throw new TimeoutException("Investigation did not reach a terminal state.");
    }
}

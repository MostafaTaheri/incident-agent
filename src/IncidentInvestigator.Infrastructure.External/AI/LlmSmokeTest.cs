using System.Diagnostics;
using Microsoft.Extensions.AI;

namespace IncidentInvestigator.Infrastructure.External.AI;

public sealed record LlmSmokeTestResult(bool Succeeded, string? Reply, TimeSpan Latency, long? InputTokens, long? OutputTokens, string? Error);

public sealed record SmokeAnswer(string Status, string Echo);

/// <summary>Verifies a model endpoint end to end: system+user messages, cancellation, latency/token capture and structured output.</summary>
public sealed class LlmSmokeTest(IChatClient client)
{
    public async Task<LlmSmokeTestResult> RunAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var response = await client.GetResponseAsync(
            [
                new ChatMessage(ChatRole.System, "You are a connectivity check. Reply with the single word PONG."),
                new ChatMessage(ChatRole.User, "ping")
            ], new ChatOptions { Temperature = 0 }, ct);
            return new LlmSmokeTestResult(!string.IsNullOrWhiteSpace(response.Text), response.Text, sw.Elapsed,
                response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount, null);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new LlmSmokeTestResult(false, null, sw.Elapsed, null, null, ex.GetType().Name + ": " + ex.Message);
        }
    }

    public async Task<SmokeAnswer?> RunStructuredAsync(CancellationToken ct = default)
    {
        var r = await client.GetResponseAsync<SmokeAnswer>(
            [new ChatMessage(ChatRole.System, "Answer in JSON only."), new ChatMessage(ChatRole.User, "Return status \"ok\" and echo \"ping\".")],
            new ChatOptions { Temperature = 0 }, cancellationToken: ct);
        return r.TryGetResult(out var v) ? v : null;
    }
}

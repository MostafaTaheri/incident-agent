using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;

namespace IncidentInvestigator.Infrastructure.External.AI;

public sealed record ScriptedCall(string Name, IReadOnlyDictionary<string, object?> Arguments);

/// <summary>One model turn: optional text and function calls. Argument strings may contain {ev:ToolName} placeholders.</summary>
public sealed record ScriptedTurn(string? Text, IReadOnlyList<ScriptedCall> Calls)
{
    public static ScriptedTurn Of(params ScriptedCall[] calls) => new(null, calls);
    public static ScriptedTurn TextOnly(string text) => new(text, []);
}

/// <summary>
/// Deterministic, offline <see cref="IChatClient"/> that replays a script. Used by unit tests and by the evaluation
/// runner to exercise the harness without a model. {ev:Tool} placeholders resolve to evidence ids the harness actually issued.
/// </summary>
public sealed partial class ScriptedChatClient(IReadOnlyList<ScriptedTurn> script, long inputTokensPerTurn = 500, long outputTokensPerTurn = 100) : IChatClient
{
    private int _turn;
    public int TurnsServed => _turn;
    public List<IReadOnlyList<ChatMessage>> Requests { get; } = [];

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var history = messages.ToList();
        lock (Requests) Requests.Add(history);
        var index = Interlocked.Increment(ref _turn) - 1;
        // When the script is exhausted, stop calling functions; the harness decides what happens next.
        var turn = index < script.Count ? script[index] : ScriptedTurn.TextOnly("(script exhausted)");
        var evidence = ExtractEvidence(history);

        var contents = new List<AIContent>();
        if (!string.IsNullOrEmpty(turn.Text)) contents.Add(new TextContent(turn.Text));
        var n = 0;
        foreach (var c in turn.Calls)
        {
            var args = c.Arguments.ToDictionary(kv => kv.Key, kv => Resolve(kv.Value, evidence));
            contents.Add(new FunctionCallContent($"call-{index}-{n++}", c.Name, args));
        }
        var response = new ChatResponse(new ChatMessage(ChatRole.Assistant, contents))
        {
            Usage = new UsageDetails { InputTokenCount = inputTokensPerTurn, OutputTokenCount = outputTokensPerTurn, TotalTokenCount = inputTokensPerTurn + outputTokensPerTurn }
        };
        return Task.FromResult(response);
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }

    private static object? Resolve(object? value, Dictionary<string, List<string>> evidence) => value switch
    {
        string s => Placeholder().Replace(s, m => evidence.TryGetValue(m.Groups[1].Value, out var ids) ? string.Join(",", ids) : "EV-00000000"),
        IEnumerable<object?> list when value is not string => list.Select(v => Resolve(v, evidence)).ToList(),
        IReadOnlyDictionary<string, object?> d => d.ToDictionary(kv => kv.Key, kv => Resolve(kv.Value, evidence)),
        _ => value
    };

    private static Dictionary<string, List<string>> ExtractEvidence(IEnumerable<ChatMessage> history)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var message in history)
            foreach (var content in message.Contents)
            {
                var text = content switch { TextContent t => t.Text, FunctionResultContent r => r.Result?.ToString(), _ => null };
                if (text is null) continue;
                foreach (Match block in ToolBlock().Matches(text))
                {
                    var tool = block.Groups[1].Value;
                    var ids = EvidenceId().Matches(block.Groups[2].Value).Select(m => m.Groups[1].Value).ToList();
                    if (!map.TryGetValue(tool, out var list)) map[tool] = list = [];
                    foreach (var id in ids.Where(i => !list.Contains(i))) list.Add(id);
                }
            }
        return map;
    }

    [GeneratedRegex(@"\{ev:([A-Za-z0-9_]+)\}")] private static partial Regex Placeholder();
    [GeneratedRegex(@"<tool_result tool=""([^""]+)""[^>]*>(.*?)</tool_result>", RegexOptions.Singleline)] private static partial Regex ToolBlock();
    [GeneratedRegex(@"\[(EV-[0-9a-f]{8})\]")] private static partial Regex EvidenceId();
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace IncidentAgent.Llm;

public abstract record Block;
public sealed record TextBlock(string Text) : Block;
public sealed record ToolUseBlock(string Id, string Name, JsonElement Input) : Block;
public sealed record ToolResultBlock(string ToolUseId, string Content, bool IsError) : Block;

public sealed record Message(string Role, IReadOnlyList<Block> Content);

public sealed record ToolDefinition(string Name, string Description, JsonNode InputSchema);

public sealed record LlmResponse(IReadOnlyList<Block> Content, string StopReason, int InputTokens, int OutputTokens);

public interface ILlmClient
{
    Task<LlmResponse> CompleteAsync(string system, IReadOnlyList<Message> messages,
        IReadOnlyList<ToolDefinition> tools, CancellationToken ct);
}

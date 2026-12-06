using IncidentAgent.Llm;

namespace IncidentAgent.Harness;

/// <summary>Shrinks old tool results once the transcript passes a size threshold. Evidence IDs are kept.</summary>
public sealed class ContextCompactor(int maxChars = 60_000, int keepRecent = 4, int stubChars = 300)
{
    public static int Size(IEnumerable<Message> msgs) => msgs.Sum(m => m.Content.Sum(b => b switch
    {
        TextBlock t => t.Text.Length, ToolResultBlock r => r.Content.Length, ToolUseBlock u => u.Input.GetRawText().Length, _ => 0 }));

    public List<Message> Compact(List<Message> msgs)
    {
        if (Size(msgs) <= maxChars) return msgs;
        var cutoff = Math.Max(0, msgs.Count - keepRecent);
        var result = new List<Message>(msgs.Count);
        for (var i = 0; i < msgs.Count; i++)
        {
            if (i >= cutoff) { result.Add(msgs[i]); continue; }
            result.Add(msgs[i] with
            {
                Content = msgs[i].Content.Select(b => b is ToolResultBlock r && r.Content.Length > stubChars
                    ? r with { Content = r.Content[..stubChars] + "\n[...compacted; key facts are in the scratchpad]" }
                    : b).ToList()
            });
        }
        return result;
    }
}

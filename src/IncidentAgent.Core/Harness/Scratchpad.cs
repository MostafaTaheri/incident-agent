using System.Text;

namespace IncidentAgent.Harness;

/// <summary>Structured investigation notes. Re-injected every turn so they survive context compaction.</summary>
public sealed class Scratchpad
{
    public static readonly string[] Kinds = ["fact", "hypothesis", "ruled_out"];
    private readonly List<(string Kind, string Text)> _notes = [];

    public int Count => _notes.Count;
    public void Add(string kind, string text) => _notes.Add((kind, text));

    public string Render()
    {
        if (_notes.Count == 0) return "(empty)";
        var sb = new StringBuilder();
        foreach (var g in _notes.GroupBy(n => n.Kind))
        {
            sb.AppendLine($"{g.Key}:");
            foreach (var n in g) sb.AppendLine($"  - {n.Text}");
        }
        return sb.ToString().TrimEnd();
    }
}

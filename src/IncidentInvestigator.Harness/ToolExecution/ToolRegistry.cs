using IncidentInvestigator.Application.Abstractions;

namespace IncidentInvestigator.Harness.ToolExecution;

/// <summary>Discovers tools from DI (<see cref="IEnumerable{IInvestigationTool}"/>); names must be unique.</summary>
public sealed class ToolRegistry : IToolRegistry
{
    private readonly Dictionary<string, IInvestigationTool> _tools;

    public ToolRegistry(IEnumerable<IInvestigationTool> tools)
    {
        _tools = new Dictionary<string, IInvestigationTool>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tools)
        {
            if (!_tools.TryAdd(t.Definition.Name, t))
                throw new InvalidOperationException($"Duplicate tool registration: {t.Definition.Name}");
        }
    }

    public IReadOnlyCollection<IInvestigationTool> All => _tools.Values;
    public bool TryGet(string name, out IInvestigationTool tool) => _tools.TryGetValue(name, out tool!);
}

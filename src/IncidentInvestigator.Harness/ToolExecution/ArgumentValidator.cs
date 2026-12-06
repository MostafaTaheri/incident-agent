using IncidentInvestigator.Application.Abstractions;

namespace IncidentInvestigator.Harness.ToolExecution;

public static class ArgumentValidator
{
    /// <summary>Validates arguments against the tool definition. Returns an error message, or null when valid.</summary>
    public static string? Validate(ToolDefinition tool, ToolArguments args)
    {
        var known = tool.Parameters.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var name in args.Names)
            if (!known.ContainsKey(name)) return $"Unknown argument '{name}'.";

        foreach (var p in tool.Parameters)
        {
            if (!args.Has(p.Name))
            {
                if (p.Required) return $"Missing required argument '{p.Name}'.";
                continue;
            }
            switch (p.Type)
            {
                case ToolParameterType.Integer when args.GetInt(p.Name) is null: return $"Argument '{p.Name}' must be an integer.";
                case ToolParameterType.Number when args.GetDouble(p.Name) is null: return $"Argument '{p.Name}' must be a number.";
                case ToolParameterType.Boolean when args.GetBool(p.Name) is null: return $"Argument '{p.Name}' must be a boolean.";
                case ToolParameterType.DateTime when args.GetDateTime(p.Name) is null: return $"Argument '{p.Name}' must be an ISO-8601 timestamp.";
            }
            if (p.AllowedValues is { Count: > 0 } allowed &&
                !allowed.Contains(args.GetString(p.Name) ?? "", StringComparer.OrdinalIgnoreCase))
                return $"Argument '{p.Name}' must be one of: {string.Join(", ", allowed)}.";
            if (p.Type == ToolParameterType.String && (args.GetString(p.Name)?.Length ?? 0) > 500)
                return $"Argument '{p.Name}' is too long.";
        }
        return null;
    }
}

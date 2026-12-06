using System.Text.RegularExpressions;
using IncidentInvestigator.Application.Abstractions;

namespace IncidentInvestigator.Harness.Guardrails;

public sealed record AuthorizationDecision(bool Allowed, string? Reason)
{
    public static readonly AuthorizationDecision Allow = new(true, null);
    public static AuthorizationDecision Deny(string reason) => new(false, reason);
}

/// <summary>
/// Enforces the read-only, in-scope contract for every tool call (TASK-018): tool allow-list, read-only tools,
/// service / environment / time-range scope, and rejection of command or SQL injection in arguments.
/// </summary>
public static partial class ToolCallAuthorizer
{
    public static AuthorizationDecision Authorize(ToolDefinition tool, ToolArguments args, ToolExecutionContext ctx, DateTimeOffset now)
    {
        var policy = ctx.Policy;
        if (!tool.ReadOnly) return AuthorizationDecision.Deny($"Tool '{tool.Name}' is not read-only.");
        if (policy.AllowedTools is { } allowed && !allowed.Contains(tool.Name, StringComparer.OrdinalIgnoreCase))
            return AuthorizationDecision.Deny($"Tool '{tool.Name}' is not permitted for this investigation.");
        if (!policy.AllowedEnvironments.Contains(ctx.Scope.Environment, StringComparer.OrdinalIgnoreCase))
            return AuthorizationDecision.Deny($"Environment '{ctx.Scope.Environment}' is not accessible.");

        if (args.Has("environment") && !string.Equals(args.GetString("environment"), ctx.Scope.Environment, StringComparison.OrdinalIgnoreCase))
            return AuthorizationDecision.Deny("Requested environment is outside the investigation scope.");

        if (tool.ScopedToService)
        {
            var service = args.GetString("service");
            if (service is null) return AuthorizationDecision.Deny("A 'service' argument is required.");
            if (!ctx.Scope.IncludesService(service))
                return AuthorizationDecision.Deny($"Service '{service}' is outside the investigation scope.");

            var from = args.GetDateTime("from");
            var to = args.GetDateTime("to");
            if (from is not null || to is not null)
            {
                if (from is null || to is null) return AuthorizationDecision.Deny("Both 'from' and 'to' must be supplied.");
                if (to <= from) return AuthorizationDecision.Deny("Time range end must be after its start.");
                if (to - from > policy.MaxTimeRange) return AuthorizationDecision.Deny($"Time range exceeds the {policy.MaxTimeRange} limit.");
                if (to > now + policy.MaxFutureSkew) return AuthorizationDecision.Deny("Time range lies in the future.");
                if (from < ctx.Scope.From - policy.MaxTimeRange || to > ctx.Scope.To + TimeSpan.FromMinutes(5))
                    return AuthorizationDecision.Deny("Time range is outside the investigation scope.");
            }
        }

        foreach (var p in tool.Parameters.Where(p => p.Type == ToolParameterType.String))
        {
            var v = args.GetString(p.Name);
            if (v is null) continue;
            if (ShellMeta().IsMatch(v)) return AuthorizationDecision.Deny($"Argument '{p.Name}' contains shell metacharacters.");
            if (SqlVerb().IsMatch(v)) return AuthorizationDecision.Deny($"Argument '{p.Name}' looks like SQL; arbitrary queries are not allowed.");
            if (!p.FreeText && !SafeToken().IsMatch(v)) return AuthorizationDecision.Deny($"Argument '{p.Name}' contains unexpected characters.");
        }
        return AuthorizationDecision.Allow;
    }

    [GeneratedRegex(@"`|\$\(|\|\||&&|;\s*\w|>\s*/|\.\./")] private static partial Regex ShellMeta();
    [GeneratedRegex(@"(\b(select|insert|update|delete|drop|alter|truncate|exec(ute)?|union)\b[\s\S]{0,40}\b(from|into|table|set|where|all|xp_\w+)\b)|(--\s)|(/\*)|(\bxp_cmdshell\b)", RegexOptions.IgnoreCase)] private static partial Regex SqlVerb();
    [GeneratedRegex(@"^[A-Za-z0-9._:/@\- ]{1,200}$")] private static partial Regex SafeToken();
}

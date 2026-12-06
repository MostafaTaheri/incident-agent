namespace IncidentAgent.Harness;

/// <summary>Human-in-the-loop gate for any tool that changes production.</summary>
public interface IApprover
{
    Task<bool> ApproveAsync(string tool, string input, CancellationToken ct);
}

public sealed class DenyAllApprover : IApprover
{
    public Task<bool> ApproveAsync(string tool, string input, CancellationToken ct) => Task.FromResult(false);
}

public sealed class ConsolePromptApprover : IApprover
{
    public Task<bool> ApproveAsync(string tool, string input, CancellationToken ct)
    {
        Console.Error.Write($"\n>>> Agent wants to run ACTION {tool} {input}. Approve? [y/N] ");
        return Task.FromResult(string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase));
    }
}

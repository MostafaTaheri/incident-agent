namespace IncidentAgent.Harness;

public sealed class BudgetTracker(int maxSteps, int maxTokens, double? maxCostUsd = null,
    double inPricePerMTok = 3, double outPricePerMTok = 15)
{
    public int Steps { get; private set; }
    public int Tokens { get; private set; }
    public double Cost { get; private set; }

    public void RecordStep(int inputTokens, int outputTokens)
    {
        Steps++;
        Tokens += inputTokens + outputTokens;
        Cost += inputTokens / 1e6 * inPricePerMTok + outputTokens / 1e6 * outPricePerMTok;
    }

    public string? Exceeded => Steps >= maxSteps ? $"step budget ({maxSteps}) exhausted"
        : Tokens >= maxTokens ? $"token budget ({maxTokens}) exhausted"
        : maxCostUsd is { } m && Cost >= m ? $"cost budget (${m:0.00}) exhausted" : null;
}

namespace IncidentInvestigator.Domain.Investigations.Enums;

public enum InvestigationStatus
{
    Pending,
    CollectingEvidence,
    Analyzing,
    GeneratingReport,
    Completed,
    Failed,
    Cancelled,
    BudgetExceeded,
    Inconclusive
}

public static class InvestigationStatusExtensions
{
    public static bool IsTerminal(this InvestigationStatus s) => s is
        InvestigationStatus.Completed or InvestigationStatus.Failed or InvestigationStatus.Cancelled
        or InvestigationStatus.BudgetExceeded or InvestigationStatus.Inconclusive;
}

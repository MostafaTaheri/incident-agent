namespace IncidentInvestigator.Api.Configurations;

public sealed class RetentionOptions
{
    public int RetentionDays { get; set; } = 90;
    public int SweepIntervalMinutes { get; set; } = 360;
}

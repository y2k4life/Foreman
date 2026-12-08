namespace Foreman.Application.Domain.Vitals;

/// <summary>The fixed thresholds every row is judged by, so readers can show them.</summary>
public sealed class VitalsThresholds
{
    /// <summary>Months of stock below which a falling supply is critical.</summary>
    public double CriticalMinutes { get; set; }

    /// <summary>Months of stock below which a falling supply is watched.</summary>
    public double WatchMinutes { get; set; }

    /// <summary>Health (%) below which one lost food group (-4%) or more pollution takes it below 0%.</summary>
    public double HealthWatch { get; set; }
}

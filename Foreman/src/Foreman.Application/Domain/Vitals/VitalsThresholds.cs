namespace Foreman.Application.Domain.Vitals;

/// <summary>The thresholds every row is judged by, so readers can show them.</summary>
public sealed class VitalsThresholds
{
    /// <summary>Runs out within this many real minutes at the game's speed: watch (yellow).</summary>
    public double YellowMinutes { get; set; }

    /// <summary>Runs out within this many real minutes at the game's speed: critical (red), act now.</summary>
    public double RedMinutes { get; set; }

    /// <summary>Health (%) below which one lost food group (-4%) or more pollution takes it below 0%.</summary>
    public double HealthWatch { get; set; }
}

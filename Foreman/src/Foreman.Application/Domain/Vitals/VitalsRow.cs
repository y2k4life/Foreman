namespace Foreman.Application.Domain.Vitals;

/// <summary>One fixed row of the vitals table.</summary>
public sealed class VitalsRow
{
    public VitalsRow(string area, VitalsLevel level, string status, string why)
    {
        Area = area;
        Level = level;
        LevelNow = level;
        Status = status;
        Why = why;
    }

    public string Area { get; }

    /// <summary>The worse of <see cref="LevelNow"/> and the run-out's level: what to act on.</summary>
    public VitalsLevel Level { get; set; }

    /// <summary>The level from what is happening now alone (power dropped, no free workers, starving).</summary>
    public VitalsLevel LevelNow { get; set; }

    public string Status { get; }

    public string Why { get; }

    /// <summary>When it runs out at its trend; null for rows without one (needs, waste).</summary>
    public VitalsRunOut? RunOut { get; set; }
}

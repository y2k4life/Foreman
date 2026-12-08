using System.Collections.Generic;

namespace Foreman.Application.Domain.Power;

public sealed class RecentGrid
{
    public int Seconds { get; set; }

    public int TicksPerSecond { get; set; }

    public long Ticks { get; set; }

    public int ShortTicks { get; set; }

    public double ShortPct { get; set; }

    public int ShortSpells { get; set; }

    public int LongestSpellSeconds { get; set; }

    /// <summary>Game seconds since the last second with a short step (0 = the newest); null when none was short.</summary>
    public int? LastShortSecondsAgo { get; set; }

    public int MissingMaxKw { get; set; }

    public double MissingAvgKw { get; set; }

    public int CapacityMinKw { get; set; }

    public double CapacityAvgKw { get; set; }

    public int DemandMaxKw { get; set; }

    public double DemandAvgKw { get; set; }

    public double ConsumedAvgKw { get; set; }

    public int MarginMinKw { get; set; }

    public List<SecondRow>? Series { get; set; }
}

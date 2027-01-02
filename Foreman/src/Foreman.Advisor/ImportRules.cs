namespace Foreman.Advisor;

/// <summary>What one imported product needs and what its ships and mines can bring.</summary>
internal sealed class ImportSupply
{
    /// <summary>Use per minute.</summary>
    public double Used { get; init; }

    public double Stored { get; init; }

    /// <summary>Storage on the island that holds it, depot modules included.</summary>
    public double IslandCapacity { get; init; }

    /// <summary>What the owned, running mines make per minute.</summary>
    public double MineRate { get; init; }

    /// <summary>What the mines hold now, waiting for a ship.</summary>
    public double MineStock { get; init; }

    /// <summary>Average hold per ship.</summary>
    public double Hold { get; init; }

    /// <summary>Average round trip in minutes.</summary>
    public double RoundTrip { get; init; }
}

/// <summary>What holds the deliveries back.</summary>
internal enum ImportLimit
{
    /// <summary>The ships cannot sail more often: more ships or faster trips bring more.</summary>
    Ships,

    /// <summary>The ships bring what the base uses and wait for room: nothing holds it back.</summary>
    Use,

    /// <summary>The mines hold less than a load, so each ship waits for them to fill its hold.</summary>
    Mines,

    /// <summary>Nothing is used: the ships wait at the depot for room, and no trip is made.</summary>
    NothingUsed,
}

/// <summary>The supply for a number of ships, as <see cref="ImportRules.Plan"/> works it out.</summary>
internal sealed class ImportPlan
{
    public int Ships { get; init; }

    /// <summary>Average delivered per minute.</summary>
    public double Average { get; init; }

    public ImportLimit Limit { get; init; }

    /// <summary>Minutes between deliveries.</summary>
    public double Gap { get; init; }

    /// <summary>What the base uses from one ship's unloading to the next arrival: island storage must hold it.</summary>
    public double Needed { get; init; }

    public bool StorageTooSmall { get; init; }

    /// <summary>When the ships follow use but the mines make less: the mines' stock falls this much per minute.</summary>
    public double MineStockFalls { get; init; }

    /// <summary>Minutes until the mines hold less than a load at <see cref="MineStockFalls"/>, then they set the pace.</summary>
    public double? MinesLimitIn { get; init; }
}

/// <summary>
/// A ship on a mine or oil rig leaves the depot with a full hold. While the mines hold at least a load it fills at once,
/// so the trips follow what the base uses (a ship waits at the depot until there is room), limited only by how often
/// the ships can sail; the mines' own rate matters once their stock is under a load (found 2026-12-30: an oil rig with
/// 8,500 / 10,000 in stock was called the limit, with "storage too small"). Island storage must last from one ship's
/// unloading to the next arrival.
/// </summary>
internal static class ImportRules
{
    public static ImportPlan Plan(ImportSupply s, int ships)
    {
        double shipRate = s.RoundTrip > 0 ? ships * s.Hold / s.RoundTrip : 0;
        if (s.Hold <= 0 || shipRate <= 0)
        {
            return new ImportPlan { Ships = ships };
        }

        double between = s.RoundTrip / ships;
        if (s.MineStock >= s.Hold && s.Used <= 0)
        {
            return new ImportPlan { Ships = ships, Limit = ImportLimit.NothingUsed };
        }

        if (s.MineStock >= s.Hold)
        {
            bool shipLimited = shipRate < s.Used;
            double average = shipLimited ? shipRate : s.Used;
            double falls = average - s.MineRate;
            double needed = s.Used * between;
            return new ImportPlan
            {
                Ships = ships,
                Average = average,
                Limit = shipLimited ? ImportLimit.Ships : ImportLimit.Use,
                Gap = average > 0 ? Math.Max(between, s.Hold / average) : between,
                Needed = needed,
                StorageTooSmall = s.Used > 0 && s.IslandCapacity > 0 && needed > s.IslandCapacity,
                MineStockFalls = falls > 0 ? falls : 0,
                MinesLimitIn = falls > 0 ? (s.MineStock - s.Hold) / falls : null,
            };
        }

        double mineDeliveries = s.MineRate / s.Hold;
        double deliveries = Math.Min(ships / s.RoundTrip, mineDeliveries);
        if (deliveries <= 0)
        {
            return new ImportPlan { Ships = ships, Limit = ImportLimit.Mines };
        }

        double gap = 1 / deliveries;
        double need = s.Used * gap;
        return new ImportPlan
        {
            Ships = ships,
            Average = deliveries * s.Hold,
            Limit = ships / s.RoundTrip <= mineDeliveries ? ImportLimit.Ships : ImportLimit.Mines,
            Gap = gap,
            Needed = need,
            StorageTooSmall = s.Used > 0 && s.IslandCapacity > 0 && need > s.IslandCapacity,
        };
    }
}

namespace Foreman.Application.Domain.Vitals;

/// <summary>One food: eaten now against what is made on average, and how long the stock lasts.</summary>
public sealed class FoodBalance
{
    public string Product { get; set; } = "";

    public string Name { get; set; } = "";

    public string Category { get; set; } = "";

    public bool HealthGroup { get; set; }

    public double Eaten { get; set; }

    /// <summary>Crops: the farms' own yearly estimate over their rotation, per month. A note only (planted farms not yet
    /// harvested); <see cref="Average"/> is what counts.</summary>
    public double FarmAverage { get; set; }

    public double YearMade { get; set; }

    public double LastMonthMade { get; set; }

    /// <summary>What was actually made per month, averaged over the last 24 game months (harvests come in batches);
    /// last year's output when there is no history; 0 when all its makers are stopped.</summary>
    public double Average { get; set; }

    public double Stored { get; set; }

    public bool OnSale { get; set; }

    /// <summary>How many people one unit feeds for a day, as the game counts food (a month of food = 30 per person).</summary>
    public double PeopleDaysPerUnit { get; set; }

    /// <summary>Game months the stock lasts while eaten faster than made on average; null when it keeps up.</summary>
    public double? MonthsLeft { get; set; }

    /// <summary><see cref="MonthsLeft"/> in real minutes at the speed the game runs.</summary>
    public double? RealMinutesLeft { get; set; }

    public string Verdict { get; set; } = "";
}

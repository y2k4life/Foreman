namespace Foreman.Application.Domain.Vitals;

/// <summary>One food: eaten now against what is made on average, and how long the stock lasts.</summary>
public sealed class FoodBalance
{
    public string Product { get; set; } = "";

    public string Name { get; set; } = "";

    public string Category { get; set; } = "";

    public bool HealthGroup { get; set; }

    public double Eaten { get; set; }

    /// <summary>Crops: the farms' own yearly estimate over their rotation, per month.</summary>
    public double FarmAverage { get; set; }

    public double YearMade { get; set; }

    public double LastMonthMade { get; set; }

    /// <summary>The farm estimate for crops, last year's output for the rest (tofu, bread).</summary>
    public double Average { get; set; }

    public double Stored { get; set; }

    public bool OnSale { get; set; }

    /// <summary>Game months the stock lasts while eaten faster than made on average; null when it keeps up.</summary>
    public double? MonthsLeft { get; set; }

    /// <summary><see cref="MonthsLeft"/> in real minutes at the speed the game runs.</summary>
    public double? RealMinutesLeft { get; set; }

    public string Verdict { get; set; } = "";
}

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// A simulated stock: the true value each day, and the game's records of it (per day, and per month as the game's
/// <c>ItemStats</c> build them: made and used summed, the stock as the month's highest).
/// </summary>
public sealed class StockRecords
{
    public const int DaysPerMonth = 30;

    public required StockCase Case { get; init; }

    public required double[] DayMade { get; init; }

    public required double[] DayUsed { get; init; }

    /// <summary>The stock at the end of each day.</summary>
    public required double[] DayStock { get; init; }

    public required double[] MonthMade { get; init; }

    public required double[] MonthUsed { get; init; }

    public required double[] MonthStored { get; init; }

    /// <summary>The first day use could not be met (the stock went empty); null when it never did.</summary>
    public int? EmptyDay { get; init; }

    /// <summary>The day harm starts: empty plus <see cref="StockCase.HarmAfterEmptyMonths"/>; null when it never does.</summary>
    public int? HarmDay { get; init; }

    /// <summary>
    /// Per day, when harm would come if the uncertain makers (a rain-fed farm) brought nothing from that day on; null
    /// when it would not within the case, or the case has no uncertain maker. A warning for relying on them is not false.
    /// </summary>
    public int?[]? SureHarmDay { get; init; }

    /// <summary>The makers at the end of each day; null without a chain (and for saves, which hold no states).</summary>
    public IReadOnlyList<MakerNow>[]? DayChain { get; init; }

    /// <summary>The users could reach the stock that day; null means always.</summary>
    public bool[]? DayReaches { get; init; }

    public int Days => DayStock.Length;
}

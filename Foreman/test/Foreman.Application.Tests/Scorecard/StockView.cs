namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// What a method may see at one reading: only the records up to that day, as the mod reads them from the game
/// (the last 24 finished months, the last 120 finished days, and the stock now).
/// </summary>
public sealed class StockView
{
    public const int MonthsRead = 24;

    public const int DaysRead = 120;

    /// <summary>The day of the reading (the end of it), from 0.</summary>
    public required int Day { get; init; }

    public required double StoredNow { get; init; }

    /// <summary>Finished months, oldest first.</summary>
    public required IReadOnlyList<double> MonthMade { get; init; }

    public required IReadOnlyList<double> MonthUsed { get; init; }

    public required IReadOnlyList<double> MonthStored { get; init; }

    /// <summary>Finished days, oldest first.</summary>
    public required IReadOnlyList<double> DayMade { get; init; }

    public required IReadOnlyList<double> DayUsed { get; init; }

    public required IReadOnlyList<double> DayStock { get; init; }

    /// <summary>The makers now; null when the records hold no chain.</summary>
    public IReadOnlyList<MakerNow>? Chain { get; init; }

    /// <summary>The users can reach the stock now (markets open).</summary>
    public bool Reaches { get; init; } = true;

    public double Capacity { get; init; } = double.MaxValue;

    /// <summary>Game months from a fix to supply being back.</summary>
    public double LeadMonths { get; init; }

    /// <summary>Game months from empty to harm.</summary>
    public double HarmAfterEmptyMonths { get; init; }

    /// <summary>The case's kind: "Food", "Maintenance", "Fuel" or "Supply".</summary>
    public string Kind { get; init; } = "";

    public static StockView At(StockRecords records, int day)
    {
        int months = (day + 1) / StockRecords.DaysPerMonth;
        int monthFrom = Math.Max(0, months - MonthsRead);
        int dayFrom = Math.Max(0, day - DaysRead);
        return new StockView
        {
            Day = day,
            StoredNow = records.DayStock[day],
            MonthMade = records.MonthMade[monthFrom..months],
            MonthUsed = records.MonthUsed[monthFrom..months],
            MonthStored = records.MonthStored[monthFrom..months],
            DayMade = records.DayMade[dayFrom..day],
            DayUsed = records.DayUsed[dayFrom..day],
            DayStock = records.DayStock[dayFrom..day],
            Chain = records.DayChain?[day],
            Reaches = records.DayReaches?[day] ?? true,
            Capacity = records.Case.Capacity,
            LeadMonths = records.Case.LeadMonths,
            HarmAfterEmptyMonths = records.Case.HarmAfterEmptyMonths,
            Kind = records.Case.Kind,
        };
    }
}

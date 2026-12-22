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
        };
    }
}

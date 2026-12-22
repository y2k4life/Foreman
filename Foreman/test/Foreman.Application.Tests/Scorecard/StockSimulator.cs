namespace Foreman.Application.Tests.Scorecard;

/// <summary>Runs a <see cref="StockCase"/> day by day and records it the way the game does.</summary>
public static class StockSimulator
{
    private const double Empty = 1e-9;

    public static StockRecords Run(StockCase stockCase)
    {
        int days = stockCase.Months * StockRecords.DaysPerMonth;
        var dayMade = new double[days];
        var dayUsed = new double[days];
        var dayStock = new double[days];
        double stock = stockCase.Start;
        int? emptyDay = null;
        for (int day = 0; day < days; day++)
        {
            double room = Math.Max(0, stockCase.Capacity - stock);
            double made = stockCase.Made(day);
            if (made > room)
            {
                made = stockCase.WaitsForRoom ? 0 : room;
            }

            double wanted = stockCase.Used(day);
            double used = Math.Min(wanted, stock + made);
            stock = Math.Min(stockCase.Capacity, stock + made - used);
            if (emptyDay is null && wanted - used > Empty)
            {
                emptyDay = day;
            }

            dayMade[day] = made;
            dayUsed[day] = used;
            dayStock[day] = stock;
        }

        int months = stockCase.Months;
        int? harmDay = emptyDay is int empty ? empty + (int)Math.Round(stockCase.HarmAfterEmptyMonths * StockRecords.DaysPerMonth) : null;
        return new StockRecords
        {
            Case = stockCase,
            DayMade = dayMade,
            DayUsed = dayUsed,
            DayStock = dayStock,
            MonthMade = Enumerable.Range(0, months).Select(m => Month(dayMade, m).Sum()).ToArray(),
            MonthUsed = Enumerable.Range(0, months).Select(m => Month(dayUsed, m).Sum()).ToArray(),
            MonthStored = Enumerable.Range(0, months).Select(m => Month(dayStock, m).Max()).ToArray(),
            EmptyDay = emptyDay,
            HarmDay = harmDay is int harm && harm < days ? harm : null,
        };
    }

    private static IEnumerable<double> Month(double[] values, int month) =>
        values.Skip(month * StockRecords.DaysPerMonth).Take(StockRecords.DaysPerMonth);
}

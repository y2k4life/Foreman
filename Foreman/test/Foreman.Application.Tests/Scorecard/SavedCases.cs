namespace Foreman.Application.Tests.Scorecard;

/// <summary>One stock of a save, as records the scorer can replay, and the days to read it on.</summary>
public sealed class SavedCase
{
    public required StockRecords Records { get; init; }

    /// <summary>The end of every finished month after the warm-up: the whole history, once a month.</summary>
    public required IReadOnlyList<int> MonthlyReads { get; init; }

    /// <summary>Every day the game kept day by day (the last 120), after the warm-up; empty for maintenance.</summary>
    public required IReadOnlyList<int> DailyReads { get; init; }
}

/// <summary>
/// Turns a capture into records like the simulator's, so a save is scored with the same scorer. What the game did not
/// keep is filled from the month: before the last 120 days a day is a 30th of its month's made and used, and the stock
/// is the month's highest. Harm is the first day the stock sat empty (a month's highest at 0 means empty all month)
/// after the warm-up, plus the kind's delay, as in <see cref="SyntheticCases"/>; for the food everyone eats (all food,
/// or the only food), also the first month nothing was eaten with food in storage: people always eat, so nobody was
/// fed (markets paused, deliveries stopped; found 2026-12-22 in `late-paused`). A real player fixes things, so a
/// warning that was acted on scores as a false alarm; misses and flicker are exact.
/// </summary>
public static class SavedCases
{
    private const int Days = StockRecords.DaysPerMonth;

    /// <summary>A stock at or below this is empty (units; for a maintenance pool also 1% of its size).</summary>
    private const double Empty = 0.5;

    /// <summary>Each stock of the capture, plus all food together in people-days when more than one food is eaten.</summary>
    public static IReadOnlyList<SavedCase> From(SavedCapture capture)
    {
        var stocks = capture.Stocks.ToList();
        var foods = stocks.Where(stock => stock.Kind == "food" && stock.PeopleDaysPerUnit > 0).ToList();
        if (foods.Count > 1)
        {
            stocks.Add(AllFood(foods));
        }

        // The food everyone eats: all food together, or the only food. One food not eaten may only mean people eat others.
        return stocks.Select(stock => Build(capture, stock, feedsEveryone: stock.Product == "all" || (foods.Count == 1 && foods[0] == stock))).ToList();
    }

    /// <summary>All food in people-days: each food's series times the people-days a unit feeds, summed.</summary>
    public static SavedStock AllFood(IReadOnlyList<SavedStock> foods)
    {
        SavedSeries Sum(Func<SavedStock, SavedSeries> series) => new()
        {
            Made = SumAligned(foods.Select(food => (series(food).Made, food.PeopleDaysPerUnit))),
            Used = SumAligned(foods.Select(food => (series(food).Used, food.PeopleDaysPerUnit))),
            Stored = SumAligned(foods.Select(food => (series(food).Stored, food.PeopleDaysPerUnit))),
        };

        return new SavedStock
        {
            Product = "all",
            Kind = "food",
            PeopleDaysPerUnit = 1,
            StoredNow = foods.Sum(food => food.StoredNow * food.PeopleDaysPerUnit),
            Months = Sum(food => food.Months),
            Days = Sum(food => food.Days),
        };
    }

    public static SavedCase Build(SavedCapture capture, SavedStock stock, bool feedsEveryone = false)
    {
        int months = Longest(stock.Months);
        double[] monthMade = AlignEnd(stock.Months.Made, months);
        double[] monthUsed = AlignEnd(stock.Months.Used, months);
        double[] monthStored = AlignEnd(stock.Months.Stored, months);

        // The days finished in the month in progress (day 1 = none yet).
        int partial = Math.Clamp(capture.Now.Day - 1, 0, Days - 1);
        int total = months * Days + partial;
        var dayMade = new double[total];
        var dayUsed = new double[total];
        var dayStock = new double[total];
        for (int day = 0; day < total; day++)
        {
            int month = day / Days;
            if (month < months)
            {
                dayMade[day] = monthMade[month] / Days;
                dayUsed[day] = monthUsed[month] / Days;
                dayStock[day] = monthStored[month];
            }
            else
            {
                dayStock[day] = months > 0 ? monthStored[months - 1] : 0;
            }
        }

        // The days the game kept end with the last finished day: the day before now. Products keep made and used
        // month by month only (the stock has days), so a series with no days keeps the month's 30th.
        int kept = Longest(stock.Days);
        int keptFrom = total - kept;
        Overlay(dayMade, stock.Days.Made, total);
        Overlay(dayUsed, stock.Days.Used, total);
        Overlay(dayStock, stock.Days.Stored, total);

        StockCase stockCase = CaseOf(stock, dayStock.FirstOrDefault());
        int warmUp = stockCase.WarmUpMonths * Days;
        double empty = stock.Kind == "maintenance" ? Math.Max(Empty, stock.Capacity * 0.01) : Empty;
        int firstUse = Array.FindIndex(dayUsed, used => used > 0);
        int? emptyDay = null;
        if (firstUse >= 0)
        {
            for (int day = Math.Max(warmUp, firstUse + 1); day < total; day++)
            {
                if (dayStock[day] <= empty)
                {
                    emptyDay = day;
                    break;
                }
            }
        }

        int? harmDay = emptyDay is int at ? at + (int)Math.Round(stockCase.HarmAfterEmptyMonths * Days) : null;
        if (feedsEveryone && firstUse >= 0 && UnfedMonth(monthUsed, monthStored, Math.Max(stockCase.WarmUpMonths, firstUse / Days + 1), empty) is int unfed
            && (harmDay is null || unfed * Days < harmDay))
        {
            harmDay = unfed * Days;
        }

        var records = new StockRecords
        {
            Case = stockCase,
            DayMade = dayMade,
            DayUsed = dayUsed,
            DayStock = dayStock,
            MonthMade = monthMade,
            MonthUsed = monthUsed,
            MonthStored = monthStored,
            EmptyDay = emptyDay,
            HarmDay = harmDay < total ? harmDay : null,
        };

        return new SavedCase
        {
            Records = records,
            MonthlyReads = Enumerable.Range(stockCase.WarmUpMonths, Math.Max(0, months - stockCase.WarmUpMonths))
                .Select(month => month * Days + Days - 1)
                .ToList(),
            DailyReads = Enumerable.Range(Math.Max(warmUp, keptFrom), Math.Max(0, total - Math.Max(warmUp, keptFrom)))
                .Where(_ => kept > 0)
                .ToList(),
        };
    }

    /// <summary>The first month from <paramref name="from"/> with nothing eaten while food was in storage; null when none.</summary>
    private static int? UnfedMonth(double[] used, double[] stored, int from, double empty)
    {
        for (int month = from; month < used.Length; month++)
        {
            if (used[month] <= 0 && stored[month] > empty)
            {
                return month;
            }
        }

        return null;
    }

    private static StockCase CaseOf(SavedStock stock, double start)
    {
        string name = stock.Product == "all" ? "all food (people-days)" : stock.Product.Replace("Product_Virtual_", "", StringComparison.Ordinal).Replace("Product_", "", StringComparison.Ordinal);
        (string kind, double lead, double harm) = stock.Kind switch
        {
            "food" => ("Food", SyntheticCases.FoodLead, 0.0),
            "maintenance" => ("Maintenance", SyntheticCases.ShortLead, SyntheticCases.MaintenanceCushion),
            _ => ("Fuel", SyntheticCases.ShortLead, 0.0),
        };

        return new StockCase
        {
            Name = $"{kind}: {name}",
            Kind = kind,
            Months = Longest(stock.Months),
            Start = start,
            Capacity = stock.Capacity > 0 ? stock.Capacity : double.MaxValue,
            // Not simulated: the records come from the save.
            Used = _ => 0,
            Made = _ => 0,
            HarmAfterEmptyMonths = harm,
            LeadMonths = lead,
        };
    }

    /// <summary>Puts the days the game kept over the end of <paramref name="days"/>, the last on the last.</summary>
    private static void Overlay(double[] days, IReadOnlyList<double> kept, int total)
    {
        int from = total - kept.Count;
        for (int i = Math.Max(0, -from); i < kept.Count; i++)
        {
            days[from + i] = kept[i];
        }
    }

    private static int Longest(SavedSeries series) => Math.Max(series.Made.Count, Math.Max(series.Used.Count, series.Stored.Count));

    /// <summary>The values lined up at the newest end, zeros before a series started (the game registers a stat on
    /// its first write).</summary>
    private static double[] AlignEnd(IReadOnlyList<double> values, int length)
    {
        var aligned = new double[length];
        int offset = length - values.Count;
        for (int i = Math.Max(0, -offset); i < values.Count; i++)
        {
            aligned[offset + i] = values[i];
        }

        return aligned;
    }

    private static List<double> SumAligned(IEnumerable<(List<double> Values, double Factor)> series)
    {
        var list = series.ToList();
        int length = list.Count == 0 ? 0 : list.Max(x => x.Values.Count);
        var sum = new double[length];
        foreach ((List<double> values, double factor) in list)
        {
            double[] aligned = AlignEnd(values, length);
            for (int i = 0; i < length; i++)
            {
                sum[i] += aligned[i] * factor;
            }
        }

        return [.. sum];
    }
}

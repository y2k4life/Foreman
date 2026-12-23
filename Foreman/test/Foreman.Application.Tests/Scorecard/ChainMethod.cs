using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// "Chain: can make now" (the private <c>vitals-design.md</c>, agreed 2026-12-22): supply is judged by the makers'
/// state now, not by what the history says was made. Working or waiting for room counts at full output; stopped counts
/// 0; starved with its inputs in stock (a delivery problem) counts 0; otherwise the inputs' stocks and their makers'
/// rate set the pace, two links deep, the weakest input first. The stock is run forward day by day against the use
/// (the last 6 months, growing as the last 24 grew when the growth is clear of the noise) until it is empty; that time, plus the harm delay, minus the lead
/// time, is the run-out. A rain-fed farm is counted both ways: if only it keeps the stock up, the answer is Watch at
/// most. Stocked but not reaching the users is Critical now. Without a chain it falls back to today's method.
/// </summary>
public sealed class ChainMethod : IStockMethod
{
    private const int RecentMonths = 6;

    private static readonly TodayMethod s_history = new();

    public string Name => "Chain (can make now)";

    public VitalsLevel Judge(StockView view, RunOutClock clock)
    {
        if (!view.Reaches || view.StoredNow <= 0)
        {
            return VitalsLevel.Critical;
        }

        if (view.Chain is null)
        {
            return s_history.Judge(view, clock);
        }

        (double used, double growth) = Use(view);
        double horizonMonths = clock.Settings.YellowMinutes * clock.Speed + view.LeadMonths - view.HarmAfterEmptyMonths;
        VitalsLevel Level(bool countUncertain)
        {
            double? months = MonthsToEmpty(view, used, growth, horizonMonths, countUncertain);
            return months is not double left ? VitalsLevel.Ok
                : clock.LevelOf(clock.RealMinutes(Math.Max(0, left + view.HarmAfterEmptyMonths - view.LeadMonths)), VitalsLevel.Critical);
        }

        VitalsLevel hoped = Level(countUncertain: true);
        VitalsLevel sure = Level(countUncertain: false);
        return sure > hoped ? (VitalsLevel)Math.Max((int)hoped, Math.Min((int)sure, (int)VitalsLevel.Watch)) : hoped;
    }

    /// <summary>Use a game month now (the mean of the last 6 finished months) and its growth a month (never less than 0).</summary>
    internal static (double Used, double Growth) Use(StockView view)
    {
        IReadOnlyList<double> months = view.MonthUsed;
        if (months.Count == 0)
        {
            return (view.DayUsed.TakeLast(StockRecords.DaysPerMonth).Sum(), 0);
        }

        double used = months.TakeLast(RecentMonths).Average();
        if (months.Count < RecentMonths)
        {
            return (used, 0);
        }

        // Least squares; the growth counts only when it is more than twice its standard error (use in steps, such as
        // refuels, is noise, not growth).
        int n = months.Count;
        double meanX = (n - 1) / 2.0;
        double meanY = months.Average();
        double sxx = months.Select((_, x) => (x - meanX) * (x - meanX)).Sum();
        double slope = months.Select((y, x) => (x - meanX) * (y - meanY)).Sum() / sxx;
        double residuals = months.Select((y, x) => Math.Pow(y - meanY - slope * (x - meanX), 2)).Sum();
        double error = Math.Sqrt(residuals / (n - 2) / sxx);
        return (used, slope > 2 * error ? slope : 0);
    }

    /// <summary>Game months until the stock is empty, run forward a day at a time; null when it holds past the horizon.</summary>
    internal static double? MonthsToEmpty(StockView view, double used, double growth, double horizonMonths, bool countUncertain)
    {
        const int days = StockRecords.DaysPerMonth;
        IReadOnlyList<MakerNow> chain = view.Chain!;
        double[] rates = chain.Select(maker => Counts(maker, countUncertain) ? maker.Rate / days : 0).ToArray();
        double[][] inputs = chain.Select(maker => maker.Inputs.Select(input => input.Stock).ToArray()).ToArray();
        double stock = view.StoredNow;
        int horizon = (int)Math.Ceiling(Math.Max(0, horizonMonths) * days);
        for (int day = 1; day <= horizon; day++)
        {
            double use = (used + growth * day / days) / days;
            double room = Math.Max(0, view.Capacity - stock) + use;
            for (int m = 0; m < chain.Count; m++)
            {
                double can = Math.Min(rates[m], room);
                IReadOnlyList<InputNow> list = chain[m].Inputs;
                for (int i = 0; i < list.Count; i++)
                {
                    inputs[m][i] += list[i].Rate / days;
                    can = Math.Min(can, inputs[m][i] / list[i].PerUnit);
                }

                for (int i = 0; i < list.Count; i++)
                {
                    inputs[m][i] -= can * list[i].PerUnit;
                }

                stock += can;
                room -= can;
            }

            stock = Math.Min(view.Capacity, stock - use);
            if (stock <= 0)
            {
                return (double)day / days;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether a maker counts at its full rate (its inputs still limit it): not when stopped, not when starved with every
    /// input in stock for a month (the input is there but does not arrive: the route is the fix), not a rain-fed farm when only the
    /// sure supply is counted.
    /// </summary>
    private static bool Counts(MakerNow maker, bool countUncertain)
    {
        if (maker.State == MakerState.Stopped || (maker.Uncertain && !countUncertain))
        {
            return false;
        }

        // A month of every input on hand: the input is there, it does not arrive.
        bool stocked = maker.Inputs.Count > 0 && maker.Inputs.All(input => input.Stock >= input.PerUnit * maker.Rate);
        return !(maker.State == MakerState.Starved && stocked);
    }
}

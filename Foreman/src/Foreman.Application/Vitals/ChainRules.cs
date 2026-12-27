using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>
/// "Can make now" (agreed 2026-12-22, scored in the vitals scorecard): a stock's run-out from the state of its makers
/// now, not from what the history says was made. A maker working, or waiting for room for the product itself (a
/// backlog), counts at its full rate; a stopped one counts 0; a starved one counts 0 while a month of each input is in
/// stock (the input is there but does not arrive), else what its inputs allow. Inputs run down as they are used and
/// fill at what their own makers make now: the weakest one sets the pace, two links deep. The stock is run forward a
/// day at a time against the use (the last 6 game months, growing as the last 24 grew when the growth is clear of
/// the noise, for no longer than those 24 months) until it is empty. The level counts the harm delay (maintenance:
/// buildings hold their own points) and the lead time (a fix takes that long to work). A rain-fed farm is uncertain:
/// when the stock relies on it, the level is what it would be without it, and the text says to make it steady.
/// </summary>
public static class ChainRules
{
    private const int DaysPerMonth = 30;

    private const int RecentMonths = 6;

    private const int MaxSteps = 3000;

    /// <param name="measure">What runs out, for the text ("Diesel stock").</param>
    /// <param name="capacity">The most the stock holds; <see cref="double.MaxValue"/> when unknown.</param>
    /// <param name="usedMonths">Used each game month, oldest first (the last 24).</param>
    /// <param name="leadMonths">Game months from a fix to supply being back (food 6, others 1).</param>
    /// <param name="harmAfterMonths">Game months from empty to harm (maintenance 6, others 0).</param>
    public static VitalsRunOut Stock(string measure, string unit, double stored, double capacity, IReadOnlyList<double> usedMonths,
        IReadOnlyList<ChainMaker> makers, double leadMonths, double harmAfterMonths, RunOutClock clock, VitalsLevel max = VitalsLevel.Critical)
    {
        (double used, double growth) = Use(usedMonths);
        var runOut = new VitalsRunOut
        {
            Measure = measure,
            Unit = unit,
            Now = stored,
            Line = "empty",
            MaxLevel = max,
            State = "chain",
            BasedOnMonths = usedMonths.Count,
            ChangePerMonth = Round(CanMake(makers, countUncertain: true) - used),
            SlopePerMonth = Round(-growth),
            Significant = growth > 0,
        };

        double horizon = Math.Max(clock.Settings.YellowMinutes * clock.Speed, HoldsMonths(clock)) + leadMonths;
        // The growth was seen over the history only: it is not stretched further ahead than that.
        double growthMonths = usedMonths.Count;
        double? hoped = MonthsToEmpty(stored, capacity, used, growth, makers, horizon, countUncertain: true, growthMonths);
        double? sure = makers.Any(maker => maker.Uncertain)
            ? MonthsToEmpty(stored, capacity, used, growth, makers, horizon, countUncertain: false, growthMonths)
            : hoped;
        VitalsLevel Level(double? months) => months is double left
            ? clock.LevelOf(clock.RealMinutes(Math.Max(0, left + harmAfterMonths - leadMonths)), max)
            : VitalsLevel.Ok;

        VitalsLevel hopedLevel = Level(hoped);
        VitalsLevel sureLevel = Level(sure);
        bool weather = sureLevel > hopedLevel;
        double? months = weather ? sure : hoped;
        // Uncertain is not ignored (agreed 2026-12-26): when the stock relies on the uncertain makers, the level is what
        // it would be without them, and the text says they need to be made steady.
        runOut.Level = weather ? sureLevel : hopedLevel;
        string basis = $"can make {Number(CanMake(makers, countUncertain: !weather))} a game month now, used {Number(used)}"
            + (growth > 0 ? $" and growing {Number(growth)} a month" : "");
        if (months is not double left || clock.RealMinutes(left) >= RunOutRules.HoldsMinutes)
        {
            runOut.Text = $"{measure}: holds ({basis})";
            return runOut;
        }

        double minutes = clock.RealMinutes(left);
        runOut.GameMonthsLeft = Round(left);
        runOut.RealMinutesLeft = Round(minutes);
        runOut.Text = $"{measure}: empty in {RunOutRules.FormatMinutes(minutes)} ({Number(left)} game months at "
            + $"{RunOutRules.FormatSpeed(clock.Speed)}), {basis}"
            + (weather ? ", if the rain-fed farms bring nothing: it relies on them, so irrigate them or add an irrigated farm" : "");
        return runOut;
    }

    /// <summary>Use a game month now (the mean of the last 6 months) and its growth a month: 0 unless over twice its standard error.</summary>
    public static (double Used, double Growth) Use(IReadOnlyList<double> months)
    {
        if (months.Count == 0)
        {
            return (0, 0);
        }

        double used = months.Skip(Math.Max(0, months.Count - RecentMonths)).Average();
        if (months.Count < RecentMonths)
        {
            return (used, 0);
        }

        int n = months.Count;
        double meanX = (n - 1) / 2.0;
        double meanY = months.Average();
        double sxx = months.Select((_, x) => (x - meanX) * (x - meanX)).Sum();
        double slope = months.Select((y, x) => (x - meanX) * (y - meanY)).Sum() / sxx;
        double residuals = months.Select((y, x) => Math.Pow(y - meanY - slope * (x - meanX), 2)).Sum();
        double error = Math.Sqrt(residuals / (n - 2) / sxx);
        return (used, slope > 2 * error ? slope : 0);
    }

    /// <summary>
    /// Game months until the stock is empty, run forward a day at a time; null when it holds past the horizon. Use grows
    /// by <paramref name="growth"/> a month for <paramref name="growthMonths"/> months (as long as the history it was
    /// seen over), then stays there.
    /// </summary>
    public static double? MonthsToEmpty(double stored, double capacity, double used, double growth, IReadOnlyList<ChainMaker> makers,
        double horizonMonths, bool countUncertain, double growthMonths = double.MaxValue)
    {
        double[] rates = makers.Select(maker => Counts(maker, countUncertain) ? maker.PerMonth / DaysPerMonth : 0).ToArray();
        var inputs = new Dictionary<ChainInput, double>();
        foreach (ChainUse use in makers.SelectMany(maker => maker.Inputs))
        {
            inputs[use.Input] = use.Input.Stock;
        }

        // A day a step; a horizon over 3000 days takes longer steps, so it stays cheap.
        double stock = stored;
        int horizon = (int)Math.Ceiling(Math.Max(0, horizonMonths) * DaysPerMonth);
        int step = Math.Max(1, (int)Math.Ceiling((double)horizon / MaxSteps));
        for (int day = step; day <= horizon; day += step)
        {
            foreach (ChainInput input in inputs.Keys.ToList())
            {
                inputs[input] += input.PerMonth * step / DaysPerMonth;
            }

            double use = (used + growth * Math.Min((double)day / DaysPerMonth, growthMonths)) * step / DaysPerMonth;
            double room = Math.Max(0, capacity - stock) + use;
            for (int m = 0; m < makers.Count; m++)
            {
                double can = Math.Min(rates[m] * step, room);
                foreach (ChainUse input in makers[m].Inputs)
                {
                    can = Math.Min(can, inputs[input.Input] / input.PerUnit);
                }

                foreach (ChainUse input in makers[m].Inputs)
                {
                    inputs[input.Input] -= can * input.PerUnit;
                }

                stock += can;
                room -= can;
            }

            stock = Math.Min(capacity, stock - use);
            if (stock <= 0)
            {
                return (double)day / DaysPerMonth;
            }
        }

        return null;
    }

    /// <summary>What the makers that count make a game month at full rate, before their inputs.</summary>
    public static double CanMake(IReadOnlyList<ChainMaker> makers, bool countUncertain) =>
        makers.Where(maker => Counts(maker, countUncertain)).Sum(maker => maker.PerMonth);

    /// <summary>
    /// Whether a maker counts at its full rate (its inputs still limit it): not when stopped, not when starved with a
    /// month of every input in stock (it is there but does not arrive: the route is the fix), not a rain-fed farm when
    /// only the sure supply is counted.
    /// </summary>
    private static bool Counts(ChainMaker maker, bool countUncertain)
    {
        if (maker.State == ChainMakerState.Stopped || (maker.Uncertain && !countUncertain))
        {
            return false;
        }

        bool stocked = maker.Inputs.Count > 0 && maker.Inputs.All(use => use.Input.Stock >= use.PerUnit * maker.PerMonth);
        return !(maker.State == ChainMakerState.Starved && stocked);
    }

    /// <summary>Game months past which a run-out is not counted down (<see cref="RunOutRules.HoldsMinutes"/>).</summary>
    private static double HoldsMonths(RunOutClock clock) => RunOutRules.HoldsMinutes * clock.Speed;

    private static double Round(double value) => Math.Round(value, 2);

    private static string Number(double value) => Math.Round(value, 1).ToString("0.#", CultureInfo.InvariantCulture);
}

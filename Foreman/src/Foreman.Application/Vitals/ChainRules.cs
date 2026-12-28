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
    /// <param name="storedMonths">The stock each game month, oldest first; with it, makers counted at their observed rate
    /// keep up while the stock held (they work on demand).</param>
    public static VitalsRunOut Stock(string measure, string unit, double stored, double capacity, IReadOnlyList<double> usedMonths,
        IReadOnlyList<ChainMaker> makers, double leadMonths, double harmAfterMonths, RunOutClock clock, VitalsLevel max = VitalsLevel.Critical,
        IReadOnlyList<double>? storedMonths = null)
    {
        makers = Cycling(makers, storedMonths);
        (double used, double growth) = Use(usedMonths);
        // The stock held with every maker making (seen 2026-12-27, normal-play: Diesel by ship, Parts, Electronics and
        // Maintenance I flat for 24 months, judged empty in 19-30 min from batches of use and growth stretched 7 game
        // years ahead at 3x): the makers kept up with that use, so the use is the lower of now and its mean over the
        // months (a batch of use evens out; use that fell is not raised), without growth.
        // The chain is still followed: a shortage up it shows before the stock falls.
        bool held = usedMonths.Count > 0 && Held(stored, storedMonths, makers, usedMonths.Max());
        if (held)
        {
            (used, growth) = (Math.Min(used, usedMonths.Average()), 0);
        }

        (makers, bool onDemand) = OnDemand(makers, storedMonths, used + growth * usedMonths.Count);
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
        double? hoped = Run(stored, capacity, used, growth, makers, horizon, countUncertain: true, growthMonths, out (string Name, double Months)? hopedLimit);
        (string Name, double Months)? sureLimit = hopedLimit;
        double? sure = makers.Any(maker => maker.Uncertain)
            ? Run(stored, capacity, used, growth, makers, horizon, countUncertain: false, growthMonths, out sureLimit)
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
            + (held ? $"; the stock held over {usedMonths.Count} game months with every maker making" : "")
            + (growth > 0 ? $" and growing {Number(growth)} a month" : "")
            + (onDemand ? "; the stock held, so the makers counted by what they made keep up on demand" : "");
        if (months is not double left || clock.RealMinutes(left) >= RunOutRules.HoldsMinutes)
        {
            runOut.Text = $"{measure}: holds ({basis})";
            return runOut;
        }

        double minutes = clock.RealMinutes(left);
        (string Name, double Months)? limit = weather ? sureLimit : hopedLimit;
        if (limit is { } start)
        {
            basis += $"; it starts at {start.Name}, empty in {Number(start.Months)} game months";
            runOut.StartsAt = start.Name;
        }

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

        (double slope, double error) = Slope(months);
        return (used, slope > 2 * error ? slope : 0);
    }

    /// <summary>
    /// Nothing has used it for the last <see cref="RecentMonths"/> game months: it holds, whatever the trend of the
    /// months before says (seen 2026-12-27: Mechanical Parts "empty in ~14 min" months after its only user stopped).
    /// </summary>
    public static bool NotUsedNow(IReadOnlyList<double> usedMonths) =>
        usedMonths.Count >= RecentMonths && usedMonths.Skip(usedMonths.Count - RecentMonths).All(used => used <= 0);

    /// <summary>
    /// The stock fell over the months: clear of the noise (its slope under minus twice its standard error) and by more
    /// than <see cref="FellShare"/> of its mean over them (a stock that held near full falls a little, and that is not
    /// a decline).
    /// </summary>
    public static bool Fell(IReadOnlyList<double> storedMonths)
    {
        if (storedMonths.Count < RecentMonths)
        {
            return false;
        }

        (double slope, double error) = Slope(storedMonths);
        double mean = storedMonths.Average();
        return slope < -2 * error && -slope * storedMonths.Count > FellShare * Math.Max(1, mean);
    }

    /// <summary>
    /// The stock held over the months (it did not fall, and it is not now under their lowest by more than
    /// <see cref="FellShare"/> of their mean and <paramref name="batch"/>, the largest month of use: the game keeps each
    /// month's highest stock, so a batch taken at once dips under it, seen 2026-12-27 when the cargo ship refuelled)
    /// and every maker is making, none of them uncertain: they kept up with the use of those months.
    /// </summary>
    public static bool Held(double stored, IReadOnlyList<double>? storedMonths, IReadOnlyList<ChainMaker> makers, double batch = 0)
    {
        if (storedMonths is null || storedMonths.Count < RecentMonths || makers.Count == 0
            || makers.Any(maker => maker.State != ChainMakerState.Making || maker.Uncertain) || Fell(storedMonths))
        {
            return false;
        }

        double mean = storedMonths.Average();
        return mean > 0 && stored >= storedMonths.Min() - FellShare * mean - Math.Max(0, batch);
    }

    /// <summary>A fall over the months smaller than this share of the mean stock is a stock that held.</summary>
    private const double FellShare = 0.05;

    /// <summary>
    /// Makers that switch on and off count at the share of last month they worked while the stock did not fall (seen
    /// 2026-12-27, Sandbox: 14 distillations blocked, starved and working in turn, 2 working at that second, read
    /// "Heavy oil empty in ~4 min" while the stock rose 7 to 109 over 14 months at 36% working). Only a maker that would
    /// count for nothing now is raised, never lowered; a stock that fell keeps the makers as they are now.
    /// </summary>
    private static IReadOnlyList<ChainMaker> Cycling(IReadOnlyList<ChainMaker> makers, IReadOnlyList<double>? storedMonths)
    {
        if (storedMonths is null || storedMonths.Count < RecentMonths || Fell(storedMonths))
        {
            return makers;
        }

        return makers
            .Select(maker => maker.WorkedShare is double share && share > 0 && !maker.Uncertain && !Counts(maker, countUncertain: false)
                ? new ChainMaker(maker.Name, ChainMakerState.Making, maker.PerMonth * Math.Min(1, share), maker.Uncertain, maker.Inputs,
                    maker.Observed, maker.WorkedShare)
                : maker)
            .ToList();
    }

    /// <summary>
    /// Makers counted at their observed rate work on demand while the stock held: they made what was used, so their
    /// rate is the use, not their limit. They are raised to cover the use (and its growth) the others leave; when the
    /// stock fell, what they made is all they can, and a real decline shows.
    /// </summary>
    private static (IReadOnlyList<ChainMaker> Makers, bool OnDemand) OnDemand(IReadOnlyList<ChainMaker> makers, IReadOnlyList<double>? storedMonths, double useAtMost)
    {
        List<ChainMaker> observed = makers.Where(maker => maker.Observed && maker.State == ChainMakerState.Making).ToList();
        double observedRate = observed.Sum(maker => maker.PerMonth);
        if (observed.Count == 0 || observedRate <= 0 || storedMonths is null || storedMonths.Count < RecentMonths || Fell(storedMonths))
        {
            return (makers, false);
        }

        double others = makers.Where(maker => !observed.Contains(maker) && Counts(maker, countUncertain: false)).Sum(maker => maker.PerMonth);
        double need = useAtMost - others;
        if (need <= observedRate)
        {
            return (makers, false);
        }

        double scale = need / observedRate;
        return (makers
            .Select(maker => observed.Contains(maker)
                ? new ChainMaker(maker.Name, maker.State, maker.PerMonth * scale, maker.Uncertain, maker.Inputs, observed: true)
                : maker)
            .ToList(), true);
    }

    private static (double Slope, double Error) Slope(IReadOnlyList<double> months)
    {
        int n = months.Count;
        double meanX = (n - 1) / 2.0;
        double meanY = months.Average();
        double sxx = months.Select((_, x) => (x - meanX) * (x - meanX)).Sum();
        double slope = months.Select((y, x) => (x - meanX) * (y - meanY)).Sum() / sxx;
        double residuals = months.Select((y, x) => Math.Pow(y - meanY - slope * (x - meanX), 2)).Sum();
        return (slope, Math.Sqrt(residuals / Math.Max(1, n - 2) / sxx));
    }

    /// <summary>
    /// Game months until the stock is empty, run forward a day at a time; null when it holds past the horizon. Use grows
    /// by <paramref name="growth"/> a month for <paramref name="growthMonths"/> months (as long as the history it was
    /// seen over), then stays there.
    /// </summary>
    public static double? MonthsToEmpty(double stored, double capacity, double used, double growth, IReadOnlyList<ChainMaker> makers,
        double horizonMonths, bool countUncertain, double growthMonths = double.MaxValue) =>
        Run(stored, capacity, used, growth, makers, horizonMonths, countUncertain, growthMonths, out _);

    /// <summary>
    /// <see cref="MonthsToEmpty"/>, and where the shortage starts (one judgment per chain): the input up the chain that
    /// ran dry first before the stock did, with its game months to empty; null when none did (the makers' rate is the
    /// limit, or it holds).
    /// </summary>
    private static double? Run(double stored, double capacity, double used, double growth, IReadOnlyList<ChainMaker> makers,
        double horizonMonths, bool countUncertain, double growthMonths, out (string Name, double Months)? limit)
    {
        limit = null;
        double[] rates = makers.Select(maker => Counts(maker, countUncertain) ? maker.PerMonth / DaysPerMonth : 0).ToArray();
        var inputs = new Dictionary<ChainInput, double>();
        foreach (ChainUse use in makers.SelectMany(maker => maker.Inputs))
        {
            AddInput(use.Input, inputs, 1);
        }

        // A day a step; a horizon over 3000 days takes longer steps, so it stays cheap.
        double stock = stored;
        int horizon = (int)Math.Ceiling(Math.Max(0, horizonMonths) * DaysPerMonth);
        int step = Math.Max(1, (int)Math.Ceiling((double)horizon / MaxSteps));
        for (int day = step; day <= horizon; day += step)
        {
            var supplied = new HashSet<ChainInput>();
            foreach (ChainUse first in makers.SelectMany(maker => maker.Inputs))
            {
                Supply(first.Input, inputs, supplied, step);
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
            if (limit is null)
            {
                foreach (KeyValuePair<ChainInput, double> input in inputs)
                {
                    if (input.Value <= DryStock && input.Key.Stock > DryStock)
                    {
                        limit = (input.Key.Name, (double)day / DaysPerMonth);
                        break;
                    }
                }
            }

            if (stock <= 0)
            {
                return (double)day / DaysPerMonth;
            }
        }

        limit = null;
        return null;
    }

    /// <summary>An input's stock at or under this has run dry.</summary>
    private const double DryStock = 1e-6;

    /// <summary>The deepest link of the chain followed: inputs of inputs, as far as this (a loop stops there too).</summary>
    public const int MaxDepth = 4;

    private static void AddInput(ChainInput input, Dictionary<ChainInput, double> stocks, int depth)
    {
        if (stocks.ContainsKey(input))
        {
            return;
        }

        stocks[input] = input.Stock;
        if (depth < MaxDepth)
        {
            foreach (ChainUse use in input.Inputs)
            {
                AddInput(use.Input, stocks, depth + 1);
            }
        }
    }

    /// <summary>
    /// One step of an input: its own inputs first, then its makers make their rate as far as those allow (taking
    /// them), then its other users take theirs. Each input once a step, however many makers share it.
    /// </summary>
    private static void Supply(ChainInput input, Dictionary<ChainInput, double> stocks, HashSet<ChainInput> supplied, int step)
    {
        if (!supplied.Add(input))
        {
            return;
        }

        List<ChainUse> uses = input.Inputs.Where(use => stocks.ContainsKey(use.Input)).ToList();
        foreach (ChainUse use in uses)
        {
            Supply(use.Input, stocks, supplied, step);
        }

        double can = input.PerMonth * step / DaysPerMonth;
        foreach (ChainUse use in uses)
        {
            can = Math.Min(can, Math.Max(0, stocks[use.Input]) / use.PerUnit);
        }

        foreach (ChainUse use in uses)
        {
            stocks[use.Input] -= can * use.PerUnit;
        }

        stocks[input] = Math.Max(0, stocks[input] + can - input.OthersPerMonth * step / DaysPerMonth);
    }

    /// <summary>What the makers that count make a game month at full rate, before their inputs.</summary>
    public static double CanMake(IReadOnlyList<ChainMaker> makers, bool countUncertain) =>
        makers.Where(maker => Counts(maker, countUncertain)).Sum(maker => maker.PerMonth);

    /// <summary>
    /// Whether a maker counts at its full rate (its inputs still limit it): not when stopped, not when starved with a
    /// month of every input in stock (it is there but does not arrive: the route is the fix), not when starved of
    /// inputs the chain does not follow (nothing visible makes them: nothing says when they come; seen 2026-12-27, a
    /// depot with its input turned off read "can make 220"), not a rain-fed farm when only the sure supply is counted.
    /// </summary>
    private static bool Counts(ChainMaker maker, bool countUncertain)
    {
        if (maker.State == ChainMakerState.Stopped || (maker.Uncertain && !countUncertain)
            || (maker.State == ChainMakerState.Starved && maker.Inputs.Count == 0))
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

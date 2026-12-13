using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Trends;

namespace Foreman.Application.Vitals;

/// <summary>
/// When a vital runs out, in real time. The trend of each row's measure gives the game months until it reaches its
/// line (a stock empty, a headroom or room at 0); divided by the speed the game runs at, that is real minutes. Under
/// <see cref="YellowMinutes"/> it is watch, under <see cref="RedMinutes"/> critical: red means start now and there is
/// still time, not too late. One game month is a minute of play at 1x.
/// </summary>
public static class RunOutRules
{
    /// <summary>Runs out within this many real minutes: watch (yellow).</summary>
    public const double YellowMinutes = 60;

    /// <summary>Runs out within this many real minutes: critical (red).</summary>
    public const double RedMinutes = 30;

    /// <summary>Real minutes past which a run-out is not counted down: the row holds (10 hours).</summary>
    public const double HoldsMinutes = 600;

    /// <summary>The slowest speed counted, so a game that barely runs does not give endless minutes.</summary>
    private const double MinSpeed = 0.1;

    /// <summary>Game months as real minutes at <paramref name="speed"/> (1 game month = 1 minute at 1x).</summary>
    public static double RealMinutes(double gameMonths, double speed) => gameMonths / Math.Max(speed, MinSpeed);

    /// <summary>The level for real minutes left, no worse than <paramref name="max"/>.</summary>
    public static VitalsLevel LevelOf(double? realMinutes, VitalsLevel max)
    {
        VitalsLevel level = realMinutes is not double minutes ? VitalsLevel.Ok
            : minutes < RedMinutes ? VitalsLevel.Critical
            : minutes < YellowMinutes ? VitalsLevel.Watch
            : VitalsLevel.Ok;
        return level > max ? max : level;
    }

    /// <summary>
    /// A stock that empties at the trend of its made − used (<see cref="Trend.OfFlows"/>): maintenance, a supply,
    /// Unity. <paramref name="trend"/> is null when there are fewer than <see cref="Trend.MinPoints"/> months.
    /// A jump in the last few months that the trend cannot confirm yet (<see cref="Trend.Warning"/>): for the better
    /// (a fix) the row is only checked, so it calms down; for the worse it counts at once, the sooner of the two, but
    /// only when the stock fell too: <paramref name="storedMonths"/> (the stock each game month, oldest first) shows
    /// whether it did. A refill that used a lot for a month or two while the stock held is not a new rate.
    /// </summary>
    public static VitalsRunOut Stock(string measure, string unit, double stored, Trend? trend, double speed,
        VitalsLevel max = VitalsLevel.Critical, IReadOnlyList<double>? storedMonths = null)
    {
        var runOut = new VitalsRunOut { Measure = measure, Unit = unit, Now = stored, Line = "empty", MaxLevel = max };
        if (!Fitted(runOut, trend, isLevel: false))
        {
            return runOut;
        }

        if (trend!.Loads == 1)
        {
            runOut.State = "batches";
            runOut.Text = $"{measure}: one month far above the rest in the last {trend.N} game months (a delivery, or "
                + "something new started); waiting for more months to tell";
            return runOut;
        }

        double? months;
        if (trend.Recent)
        {
            // A change 5 to 7 months ago: too few months since then for a slope, the average since the change.
            runOut.State = "average";
            months = trend.Mean < 0 ? Math.Max(0, stored) / -trend.Mean : null;
        }
        else
        {
            runOut.State = "trend";
            months = trend.MonthsToEmpty(stored);
        }

        if (trend.Warning is { } shift)
        {
            double rateBefore = trend.Recent ? trend.Mean : trend.Rate;
            if (shift.Rate > rateBefore)
            {
                runOut.State = "checking";
                runOut.ChangedMonthsAgo = shift.Months;
                runOut.ChangePerMonth = Round(shift.Rate);
                runOut.Text = $"{measure}: {shift.What} changed {shift.Months} game months ago, for the better (made − used now "
                    + $"{Number(shift.Rate)} a game month); checking";
                return runOut;
            }

            if (trend.WarningMonthsToEmpty(stored) is double sooner && (months is null || sooner < months)
                && StockFell(storedMonths, shift.Months, shift.Rate))
            {
                runOut.State = "shift";
                runOut.ChangedMonthsAgo = shift.Months;
                runOut.ChangePerMonth = Round(shift.Rate);
                months = sooner;
            }
        }

        return Finish(runOut, months, speed, isLevel: false);
    }

    /// <summary>
    /// A level that falls to a line at its trend (<see cref="Trend.Of"/> on the values): power headroom, housing room,
    /// spare workers, health. <paramref name="now"/> is the level now; at or below <paramref name="line"/> it is there.
    /// </summary>
    public static VitalsRunOut Level(string measure, string unit, double now, double line, string lineText, Trend? trend,
        double speed, VitalsLevel max = VitalsLevel.Critical)
    {
        var runOut = new VitalsRunOut { Measure = measure, Unit = unit, Now = now, Line = lineText, MaxLevel = max };
        if (now <= line)
        {
            runOut.State = "now";
            return Finish(runOut, 0, speed, isLevel: true);
        }

        if (!Fitted(runOut, trend, isLevel: true))
        {
            return runOut;
        }

        if (trend!.Recent)
        {
            // A change 3 to 7 months ago: too few months since then for a slope.
            runOut.State = "average";
            return Finish(runOut, null, speed, isLevel: true);
        }

        runOut.State = "trend";
        return Finish(runOut, trend.MonthsToLine(now, line), speed, isLevel: true);
    }

    /// <summary>
    /// Whether the stock fell during the last <paramref name="months"/> game months by at least half of what
    /// <paramref name="rate"/> (made − used a month, negative) says. True without the stock to check against.
    /// </summary>
    public static bool StockFell(IReadOnlyList<double>? storedMonths, int months, double rate)
    {
        if (storedMonths is null || months <= 0 || storedMonths.Count < months + 1 || rate >= 0)
        {
            return true;
        }

        double perMonth = (storedMonths[storedMonths.Count - 1] - storedMonths[storedMonths.Count - 1 - months]) / months;
        return perMonth <= rate / 2;
    }

    /// <summary>
    /// Food: the game's months of food assume nothing more is made, so they count down only by what is eaten beyond
    /// what is made (<paramref name="eaten"/> and <paramref name="made"/> a month, all foods): the stock, months × eaten,
    /// over eaten − made. Nothing made: the game's months as they are (<see cref="Estimate"/>). Made at least as fast
    /// as eaten: it holds.
    /// </summary>
    public static VitalsRunOut Food(string measure, double? gameMonths, double eaten, double made, double speed)
    {
        if (gameMonths is not double months)
        {
            return Estimate(measure, gameMonths, speed);
        }

        if (made < eaten)
        {
            if (made <= 0)
            {
                return Estimate(measure, months, speed);
            }

            var runOut = new VitalsRunOut
            {
                Measure = measure, Unit = "months", Now = months, Line = "empty", MaxLevel = VitalsLevel.Critical,
                State = "gap", ChangePerMonth = Round(made - eaten),
            };
            Finish(runOut, months * eaten / (eaten - made), speed, isLevel: false);
            if (runOut.State == "gap")
            {
                runOut.Text += $" ({Number(months)} game months stored, made {Number(made)} a game month on average, "
                    + $"eaten {Number(eaten)})";
            }

            return runOut;
        }

        return new VitalsRunOut
        {
            Measure = measure, Unit = "months", Now = gameMonths.Value, Line = "empty", MaxLevel = VitalsLevel.Critical,
            State = "holds", Level = VitalsLevel.Ok,
            Text = $"{measure}: made {Number(made)} a game month on average, eaten {Number(eaten)}; holds "
                + $"({Number(gameMonths.Value)} game months stored)",
        };
    }

    /// <summary>The game's own estimate in game months (months of food): no trend, the months as they are.</summary>
    public static VitalsRunOut Estimate(string measure, double? gameMonths, double speed, VitalsLevel max = VitalsLevel.Critical)
    {
        var runOut = new VitalsRunOut { Measure = measure, Unit = "months", Now = gameMonths ?? 0, Line = "empty", MaxLevel = max, State = "estimate" };
        return Finish(runOut, gameMonths, speed, isLevel: false);
    }

    /// <summary>The run-out to act on first: the highest level, then the fewest real minutes.</summary>
    public static VitalsRunOut? Worst(IEnumerable<VitalsRunOut?> runOuts) => runOuts
        .Where(runOut => runOut is not null)
        .OrderByDescending(runOut => runOut!.Level)
        .ThenBy(runOut => runOut!.RealMinutesLeft ?? double.MaxValue)
        .FirstOrDefault();

    /// <summary>Puts the run-out on the row: its level becomes the worse of what is happening now and the run-out.</summary>
    public static VitalsRow Apply(VitalsRow row, VitalsRunOut? runOut)
    {
        row.RunOut = runOut;
        row.Level = runOut is not null && runOut.Level > row.LevelNow ? runOut.Level : row.LevelNow;
        return row;
    }

    /// <summary>
    /// The run-out in a few words, for a list of many (the supplies row): "empty in ~13 min", "empty now", "holds",
    /// "too recent to tell". The full sentence stays in <see cref="VitalsRunOut.Text"/>.
    /// </summary>
    public static string ShortText(VitalsRunOut runOut)
    {
        if (runOut.RealMinutesLeft is double minutes)
        {
            return runOut.GameMonthsLeft <= 0 ? $"{runOut.Line} now" : $"{runOut.Line} in {FormatMinutes(minutes)}";
        }

        return runOut.State switch
        {
            "batches" => "waiting for more months",
            "checking" => "better lately, checking",
            "tooRecent" => "too recent to tell",
            "now" => $"{runOut.Line} now",
            _ => "holds",
        };
    }

    /// <summary>Real minutes for people: "under a minute", "~35 min", "~2.5 h".</summary>
    public static string FormatMinutes(double minutes) =>
        minutes < 1 ? "under a minute"
        : minutes < 120 ? $"~{Math.Round(minutes).ToString(CultureInfo.InvariantCulture)} min"
        : $"~{Math.Round(minutes / 60, 1).ToString("0.#", CultureInfo.InvariantCulture)} h";

    /// <summary>"1x", "2.6x".</summary>
    public static string FormatSpeed(double speed) => Math.Round(speed, 1).ToString("0.#", CultureInfo.InvariantCulture) + "x";

    /// <summary>Fills in what the trend says. False when there is no trend yet (under 8 months of history).</summary>
    private static bool Fitted(VitalsRunOut runOut, Trend? trend, bool isLevel)
    {
        if (trend is null)
        {
            runOut.State = "tooRecent";
            runOut.Text = $"{runOut.Measure}: under {Trend.MinPoints} months of history, too recent to tell";
            return false;
        }

        runOut.BasedOnMonths = trend.N;
        runOut.ChangedMonthsAgo = trend.ChangedMonthsAgo;
        runOut.Significant = trend.SlopeCounts;
        if (isLevel)
        {
            // A level changes by its slope each month (its fitted value is the level itself).
            runOut.ChangePerMonth = Round(trend.SlopeCounts ? trend.Slope : 0);
        }
        else
        {
            runOut.ChangePerMonth = Round(trend.Recent ? trend.Mean : trend.Rate);
            runOut.SlopePerMonth = Round(trend.SlopeCounts ? trend.Slope : 0);
        }

        return true;
    }

    private static VitalsRunOut Finish(VitalsRunOut runOut, double? gameMonths, double speed, bool isLevel)
    {
        if (gameMonths is not double months)
        {
            if (runOut.State != "estimate")
            {
                runOut.State = runOut.State == "average" ? "average" : "holds";
            }

            runOut.Level = VitalsLevel.Ok;
            runOut.Text = $"{runOut.Measure}: not heading for {runOut.Line} at this rate";
            return runOut;
        }

        double minutes = RealMinutes(months, speed);
        if (minutes >= HoldsMinutes && runOut.State is not "estimate" and not "now")
        {
            // A countdown many hours away helps nobody: it holds, as check_base says past 10 hours.
            runOut.State = runOut.State == "average" ? "average" : "holds";
            runOut.Level = VitalsLevel.Ok;
            runOut.Text = $"{runOut.Measure}: holds (not at {runOut.Line} for over {FormatMinutes(HoldsMinutes)} at this rate)";
            return runOut;
        }

        runOut.GameMonthsLeft = Round(months);
        runOut.RealMinutesLeft = Round(minutes);
        runOut.Level = LevelOf(minutes, runOut.MaxLevel);
        string when = months <= 0 ? $"at {runOut.Line} now" : $"{runOut.Line} in {FormatMinutes(minutes)}";
        string game = months <= 0 ? "" : $" ({Round(months).ToString("0.#", CultureInfo.InvariantCulture)} game months at {FormatSpeed(speed)})";
        string basis = runOut.State switch
        {
            "average" => $", at the average since a change {runOut.ChangedMonthsAgo} game months ago",
            "shift" => $", if the jump {runOut.ChangedMonthsAgo} game months ago holds (made − used {Number(runOut.ChangePerMonth)} a game month)",
            "estimate" => ", the game's own estimate",
            "gap" => $", eaten {Number(-runOut.ChangePerMonth)} a game month more than made",
            "now" => "",
            _ when isLevel => $", falling {Number(-runOut.ChangePerMonth)} {runOut.Unit} a game month",
            _ => $", made − used {Number(runOut.ChangePerMonth)} a game month"
                + (runOut.Significant && runOut.SlopePerMonth < 0 ? " and getting worse" : ""),
        };
        string capped = runOut.MaxLevel < VitalsLevel.Critical && LevelOf(minutes, VitalsLevel.Critical) > runOut.MaxLevel
            ? " (no more than watch for this one)"
            : "";
        runOut.Text = $"{runOut.Measure}: {when}{game}{basis}{capped}";
        return runOut;
    }

    private static double Round(double value) => Math.Round(value, 2);

    private static string Number(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);
}

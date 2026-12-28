using System;
using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>
/// Buildings live on their own maintenance points; the pool only refills them (agreed 2026-12-27, from the game code,
/// coi-src/notes/maintenance.md). Each one spends 1/30 of its monthly cost a day, a new one starts at its max plus a
/// 180 to 260% boost, and it can break down only under 75% of its max. So with nothing in the pool (a new game before
/// its first depot, or the depots stopped and the pool used up) the harm comes when the first building falls under 75%,
/// not at once. Seen in a new game: Critical "build a maintenance depot before they break down" from the first minute,
/// with a tree harvester at 280 of its 96 points.
/// </summary>
public static class MaintenanceWear
{
    /// <summary>Under this share of its max points a building can break down (the game's breakdown chance starts here).</summary>
    public const double WearsUnder = 0.75;

    /// <summary>
    /// Game months until a building with <paramref name="current"/> of <paramref name="max"/> points, spending
    /// <paramref name="perMonth"/> of them, falls under 75%; 0 when it already has; null when it spends none.
    /// </summary>
    public static double? MonthsToWear(double current, double max, double perMonth) =>
        perMonth <= 0 || max <= 0 ? null : Math.Max(0, (current - WearsUnder * max) / perMonth);

    /// <summary>
    /// A tier with nothing in its pool: its run-out is until the first building wears (<paramref name="monthsToWear"/>,
    /// the least over its buildings), in real minutes at the speed; null when none spends any.
    /// <paramref name="hasDepot"/> picks the fix: build the first depot, or get the depots making again.
    /// </summary>
    public static VitalsRunOut? NothingToGive(string name, bool hasDepot, double? monthsToWear, string? wearsFirst, RunOutClock clock)
    {
        if (monthsToWear is not double months)
        {
            return null;
        }

        string who = string.IsNullOrEmpty(wearsFirst) ? "the first building" : wearsFirst!;
        string fix = hasDepot ? "get the maintenance depots making it again" : "build a maintenance depot";
        string pool = hasDepot ? $"{name} is EMPTY" : $"no {name} yet";
        var runOut = new VitalsRunOut
        {
            Measure = $"{name}: buildings' own points",
            Unit = "game months",
            Now = Math.Round(months, 2),
            Line = "75% of their points",
            MaxLevel = VitalsLevel.Critical,
            State = "wear",
        };
        if (months <= 0)
        {
            runOut.Level = VitalsLevel.Critical;
            runOut.GameMonthsLeft = 0;
            runOut.RealMinutesLeft = 0;
            runOut.Text = $"{pool} and {who} is under 75% of its points: breakdowns are possible now; {fix}";
            return runOut;
        }

        double minutes = clock.RealMinutes(months);
        runOut.Level = clock.LevelOf(minutes, VitalsLevel.Critical);
        runOut.GameMonthsLeft = Math.Round(months, 2);
        runOut.RealMinutesLeft = Math.Round(minutes, 2);
        runOut.Text = $"{pool}: buildings run on their own points, and {who} falls under 75% (breakdowns possible) in "
            + $"{RunOutRules.FormatMinutes(minutes)} ({Math.Round(months, 1)} game months at {RunOutRules.FormatSpeed(clock.Speed)}); {fix}";
        return runOut;
    }
}

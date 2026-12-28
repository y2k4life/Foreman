using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// Replays a stock's records from the end of the warm-up to harm (or the end), asks the method for a level at each
/// reading, and scores the readings against what really happened. Synthetic cases are read every game day; a save's
/// older history only once a game month (the game keeps days for the last 120 only).
/// </summary>
public static class Scorer
{
    /// <summary>Real minutes a player needs to notice and act, before the lead time (the scorecard's 10).</summary>
    public const double ReactionMinutes = 10;

    /// <param name="label">The case name in the scorecard; the case's own name when null.</param>
    /// <param name="readDays">The days to read on, in order; every day after the warm-up when null. Days at or after
    /// harm are dropped.</param>
    public static CaseScore Score(StockRecords records, IStockMethod method, double speed, IReadOnlyList<int>? readDays = null, string? label = null)
    {
        StockCase stockCase = records.Case;
        RunOutClock clock = RunOutClock.At(speed);
        double minutesPerDay = 1.0 / (StockRecords.DaysPerMonth * speed);
        double leadMinutes = stockCase.LeadMonths / speed;
        int end = records.HarmDay ?? records.Days;
        int first = stockCase.WarmUpMonths * StockRecords.DaysPerMonth;
        List<int> days = (readDays ?? Enumerable.Range(first, Math.Max(0, end - first)).ToList())
            .Where(day => day < end)
            .ToList();

        method.Start();
        var levels = days.Select(day => method.Judge(StockView.At(records, day), clock)).ToList();

        double? MinutesToHarm(int index) => records.HarmDay is int harm ? (harm - days[index]) * minutesPerDay : null;

        int changes = levels.Skip(1).Where((level, i) => level != levels[i]).Count();
        double hours = days.Count == 0 ? 0 : (days[^1] - days[0] + 1) * minutesPerDay / 60;
        int criticals = levels.Count(level => level == VitalsLevel.Critical);
        // Harm within the red line (and lead) of a reading makes it right; so does the harm that would come if the
        // uncertain makers brought nothing from then on (the stock relies on them).
        double? SureMinutesToHarm(int index) => records.SureHarmDay?[days[index]] is int harm ? (harm - days[index]) * minutesPerDay : null;
        bool Justified(double? minutes) => minutes is double m && m <= clock.Settings.RedMinutes + leadMinutes;
        int falseCriticals = levels
            .Select((level, index) => (level, index))
            .Count(reading => reading.level == VitalsLevel.Critical
                && !Justified(MinutesToHarm(reading.index)) && !Justified(SureMinutesToHarm(reading.index)));

        int firstWarning = levels.FindIndex(level => level != VitalsLevel.Ok);
        int lastOk = levels.FindLastIndex(level => level == VitalsLevel.Ok);
        int steadyWarning = lastOk + 1 < levels.Count ? lastOk + 1 : -1;
        bool harm = records.HarmDay is not null && levels.Count > 0;
        double? required = harm ? ReactionMinutes + leadMinutes : null;
        double? steadyMinutes = !harm ? null : steadyWarning >= 0 ? MinutesToHarm(steadyWarning) : 0;

        int? cause = stockCase.CauseDay is int causeDay && causeDay < end && readDays is null ? causeDay : null;
        double? warnedAfterCause = cause is int from && steadyWarning >= 0 ? Math.Max(0, days[steadyWarning] - from) * minutesPerDay : null;

        return new CaseScore
        {
            Case = label ?? stockCase.Name,
            Method = method.Name,
            Speed = speed,
            Readings = levels.Count,
            HarmMinutes = levels.Count > 0 ? MinutesToHarm(0) : null,
            RequiredMinutes = required,
            FirstWarningMinutes = !harm || firstWarning < 0 ? null : MinutesToHarm(firstWarning),
            SteadyWarningMinutes = steadyMinutes,
            Missed = required is double need && (steadyMinutes ?? 0) < need,
            CauseToHarmMinutes = cause is int c && records.HarmDay is int h ? (h - c) * minutesPerDay : null,
            WarnedAfterCauseMinutes = warnedAfterCause,
            CriticalReadings = criticals,
            FalseCriticalReadings = falseCriticals,
            Changes = changes,
            FlickerPerHour = hours > 0 ? changes / hours : 0,
            Levels = $"{levels.Count(l => l == VitalsLevel.Ok)} / {levels.Count(l => l == VitalsLevel.Watch)} / {criticals}",
        };
    }
}

using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// Replays a simulated stock one game day at a time from the end of the warm-up to harm (or the end), asks the method
/// for a level at each reading, and scores the readings against what really happened.
/// </summary>
public static class Scorer
{
    /// <summary>Real minutes a player needs to notice and act, before the lead time (the scorecard's 10).</summary>
    public const double ReactionMinutes = 10;

    public static CaseScore Score(StockRecords records, IStockMethod method, double speed)
    {
        StockCase stockCase = records.Case;
        RunOutClock clock = RunOutClock.At(speed);
        double minutesPerDay = 1.0 / (StockRecords.DaysPerMonth * speed);
        double leadMinutes = stockCase.LeadMonths / speed;
        int first = stockCase.WarmUpMonths * StockRecords.DaysPerMonth;
        int end = records.HarmDay ?? records.Days;

        var levels = new List<VitalsLevel>();
        for (int day = first; day < end; day++)
        {
            levels.Add(method.Judge(StockView.At(records, day), clock));
        }

        double? MinutesToHarm(int index) => records.HarmDay is int harm ? (harm - (first + index)) * minutesPerDay : null;

        int changes = levels.Skip(1).Where((level, i) => level != levels[i]).Count();
        double hours = levels.Count * minutesPerDay / 60;
        int criticals = levels.Count(level => level == VitalsLevel.Critical);
        int falseCriticals = levels
            .Select((level, index) => (level, index))
            .Count(reading => reading.level == VitalsLevel.Critical
                && (MinutesToHarm(reading.index) is not double minutes || minutes > clock.Settings.RedMinutes + leadMinutes));

        int firstWarning = levels.FindIndex(level => level != VitalsLevel.Ok);
        int lastOk = levels.FindLastIndex(level => level == VitalsLevel.Ok);
        int steadyWarning = lastOk + 1 < levels.Count ? lastOk + 1 : -1;
        double? required = records.HarmDay is null ? null : ReactionMinutes + leadMinutes;
        double? steadyMinutes = records.HarmDay is null ? null : steadyWarning >= 0 ? MinutesToHarm(steadyWarning) : 0;

        return new CaseScore
        {
            Case = stockCase.Name,
            Method = method.Name,
            Speed = speed,
            Readings = levels.Count,
            HarmMinutes = MinutesToHarm(0),
            RequiredMinutes = required,
            FirstWarningMinutes = records.HarmDay is null || firstWarning < 0 ? null : MinutesToHarm(firstWarning),
            SteadyWarningMinutes = steadyMinutes,
            Missed = required is double need && (steadyMinutes ?? 0) < need,
            CriticalReadings = criticals,
            FalseCriticalReadings = falseCriticals,
            Changes = changes,
            FlickerPerHour = hours > 0 ? changes / hours : 0,
            Levels = $"{levels.Count(l => l == VitalsLevel.Ok)} / {levels.Count(l => l == VitalsLevel.Watch)} / {criticals}",
        };
    }
}

using System;

namespace Foreman.Application.Machines;

/// <summary>
/// How a machine's month splits between its states and being paused. Since game 0.8.9 a paused tick counts in no
/// state, so the game's four states are shares of the time not paused, and a month's ticks (600, a full month at any
/// speed) minus what was counted is the time paused. Rates for the whole month use <see cref="ShareOfPeriod"/>.
/// </summary>
public static class MachineTime
{
    /// <summary>Ticks in one game month: a full record of the game's productivity counter.</summary>
    public const int TicksPerMonth = 600;

    /// <summary>Time paused in % of the period: 100 when nothing was counted (paused throughout).</summary>
    public static double PausedPercent(int counted, int periodTicks) =>
        periodTicks <= 0 ? 0 : 100.0 * Math.Max(0, periodTicks - counted) / periodTicks;

    /// <summary>A state's share of the whole period, paused time included, from its % of the time not paused.</summary>
    public static double ShareOfPeriod(double percentOfUnpaused, double pausedPercent) =>
        percentOfUnpaused / 100 * (1 - Math.Min(100, Math.Max(0, pausedPercent)) / 100);

    /// <summary>True when the period was paused throughout, so its four states say nothing.</summary>
    public static bool PausedThroughout(double pausedPercent) => pausedPercent >= 99.95;
}

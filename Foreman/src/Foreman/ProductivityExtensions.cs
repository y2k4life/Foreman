using System;
using Foreman.Application.Domain;
using Foreman.Application.Machines;
using Mafi.Core.Factory;

namespace Foreman;

/// <summary>Turns the game's productivity records into the plain <see cref="Productivity"/> model.</summary>
internal static class ProductivityExtensions
{
    /// <summary>
    /// Share of the record's ticks in each machine state, in % of the time not paused (the game's labels: A working,
    /// B missing input, C full output, D cannot work), and the time paused in % of the period's ticks. Since 0.8.9 a
    /// paused tick counts in no state, so a record with nothing counted was paused throughout: all states 0, paused 100.
    /// </summary>
    public static Productivity ToProductivity(this ProductivityCounterHistory.Data data, int periodTicks = MachineTime.TicksPerMonth)
    {
        double total = data.Total;
        return new Productivity
        {
            Working = total > 0 ? Round(100 * data.CategoryA / total) : 0,
            MissingInput = total > 0 ? Round(100 * data.CategoryB / total) : 0,
            FullOutput = total > 0 ? Round(100 * data.CategoryC / total) : 0,
            CannotWork = total > 0 ? Round(100 * data.CategoryD / total) : 0,
            Paused = Round(MachineTime.PausedPercent(data.Total, periodTicks)),
        };
    }

    /// <summary>The last full month; null before the first (the first record is a shortened month).</summary>
    public static Productivity? LastMonth(this ProductivityCounterHistory history) => history.FullMonthlyRecordsCount > 0
        ? history.MonthlyRecordsBuffer[history.MonthlyRecordsBufferIndex].ToProductivity()
        : null;

    /// <summary>
    /// The full months of the last 12, summed: the game's yearly rolling sum can hold the shortened first month, which
    /// would read as time paused. Null before the first full month.
    /// </summary>
    public static Productivity? LastYear(this ProductivityCounterHistory history)
    {
        int months = Math.Min(history.FullMonthlyRecordsCount, history.MonthlyRecordsBuffer.Length);
        if (months == 0)
        {
            return null;
        }

        int a = 0, b = 0, c = 0, d = 0;
        for (int i = 0; i < months; i++)
        {
            int index = (history.MonthlyRecordsBufferIndex - i + history.MonthlyRecordsBuffer.Length) % history.MonthlyRecordsBuffer.Length;
            ProductivityCounterHistory.Data month = history.MonthlyRecordsBuffer[index];
            a += month.CategoryA;
            b += month.CategoryB;
            c += month.CategoryC;
            d += month.CategoryD;
        }

        double total = a + b + c + d;
        return new Productivity
        {
            Working = total > 0 ? Round(100 * a / total) : 0,
            MissingInput = total > 0 ? Round(100 * b / total) : 0,
            FullOutput = total > 0 ? Round(100 * c / total) : 0,
            CannotWork = total > 0 ? Round(100 * d / total) : 0,
            Paused = Round(MachineTime.PausedPercent(a + b + c + d, months * MachineTime.TicksPerMonth)),
        };
    }

    private static double Round(double value) => Math.Round(value, 1);
}

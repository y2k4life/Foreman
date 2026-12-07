using System;
using Foreman.Application.Domain;
using Mafi.Core.Factory;

namespace Foreman;

/// <summary>Turns the game's productivity records into the plain <see cref="Productivity"/> model.</summary>
internal static class ProductivityExtensions
{
    /// <summary>
    /// Share of the record's ticks in each machine state, in %. The game's labels: A working, B missing input,
    /// C full output, D cannot work (no power, workers...).
    /// </summary>
    public static Productivity ToProductivity(this ProductivityCounterHistory.Data data)
    {
        double total = data.Total;
        if (total <= 0)
        {
            return default;
        }

        return new Productivity
        {
            Working = Round(100 * data.CategoryA / total),
            MissingInput = Round(100 * data.CategoryB / total),
            FullOutput = Round(100 * data.CategoryC / total),
            CannotWork = Round(100 * data.CategoryD / total),
        };
    }

    private static double Round(double value) => Math.Round(value, 1);
}

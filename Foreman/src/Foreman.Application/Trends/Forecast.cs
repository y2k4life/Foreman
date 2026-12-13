using System;
using System.Collections.Generic;
using System.Linq;

namespace Foreman.Application.Trends;

/// <summary>
/// The dotted line on the charts: where a series goes in the next periods if its trend keeps going.
/// </summary>
public static class Forecast
{
    /// <summary>The most periods a chart asks for: past that, the line says more than the data.</summary>
    public const int MaxPeriods = 24;

    /// <summary>
    /// The next <paramref name="periods"/> values of <paramref name="values"/> (oldest first) from <see cref="Trend.Project"/>.
    /// Empty when the series is too short to fit, or has a single load far above the rest (one delivery is not a
    /// rate to go on). Never below 0: none of these series can go negative.
    /// </summary>
    public static IReadOnlyList<double> Of(IReadOnlyList<double> values, int periods)
    {
        if (periods <= 0)
        {
            return Array.Empty<double>();
        }

        Trend? trend = Trend.Of(values);
        if (trend is null || trend.Loads == 1 || (trend.Batches > 0 && trend.Loads < 2))
        {
            return Array.Empty<double>();
        }

        return trend.Project(Math.Min(periods, MaxPeriods)).Select(v => Math.Max(0, v)).ToList();
    }
}

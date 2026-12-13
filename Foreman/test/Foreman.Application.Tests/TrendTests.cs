using Foreman.Application.Trends;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>
/// The <see cref="Trend"/> methods the vitals run-out and the chart forecasts use, on made-up months with known
/// answers. The shared cases (<see cref="TrendCasesTests"/>) cover the fit itself on real game data.
/// </summary>
public sealed class TrendTests
{
    private const double Tolerance = 1e-6;

    private static double[] Months(int count, Func<int, double> value) =>
        Enumerable.Range(1, count).Select(value).ToArray();

    [Fact]
    public void FlatShortfallEmptiesTheStockAtStockOverDrop()
    {
        // 3,000 stored, made 100 and used 150 every month: 3,000 / 50 = 60 months.
        Trend? trend = Trend.OfFlows(Months(24, _ => 100), Months(24, _ => 150), null);

        Assert.NotNull(trend);
        Assert.False(trend.SlopeCounts);
        Assert.Equal(60, trend.MonthsToEmpty(3000)!.Value, Tolerance);
    }

    [Fact]
    public void UseClimbingOverFlatMakingIsCaught()
    {
        // Made stays at 100, use climbs by 5 a month: made − used is −5, −10, ... −120 now. Today's "last year's
        // average" rule misses the speed-up; the trend solves 3000 − 120·T − 2.5·T² = 0.
        Trend? trend = Trend.OfFlows(Months(24, _ => 100), Months(24, k => 100 + 5 * k), null);

        Assert.NotNull(trend);
        Assert.True(trend.SlopeCounts);
        Assert.Equal(-5, trend.Slope, Tolerance);
        Assert.Equal(-120, trend.Rate, Tolerance);
        // 2.5·T² + 120·T − 3000 = 0: about 18.1 months.
        double expected = (-120 + Math.Sqrt(120 * 120 + 4 * 2.5 * 3000)) / (2 * 2.5);
        Assert.Equal(expected, trend.MonthsToEmpty(3000)!.Value, 1e-3);
    }

    [Fact]
    public void MakingMoreThanUsedNeverEmpties()
    {
        Trend? trend = Trend.OfFlows(Months(24, _ => 150), Months(24, _ => 100), null);

        Assert.NotNull(trend);
        Assert.Null(trend.MonthsToEmpty(3000));
    }

    [Fact]
    public void ShipLoadsThatCoverUseOnAverageDoNotEmpty()
    {
        // A ship brings 600 every 6 months, 100 used every month: the stock falls between loads, but on average
        // made = used, so it does not run out.
        Trend? trend = Trend.OfFlows(Months(24, k => k % 6 == 1 ? 600 : 0), Months(24, _ => 100), null);

        Assert.NotNull(trend);
        Assert.True(trend.Batches >= 2);
        Assert.Equal(0, trend.Mean, Tolerance);
        Assert.Null(trend.MonthsToEmpty(1000));
    }

    [Fact]
    public void FallingLevelReachesTheLine()
    {
        // Power headroom falling 20 kW a month, 520 kW now: 26 months to 0.
        Trend? trend = Trend.Of(Months(24, k => 1000 - 20 * k));

        Assert.NotNull(trend);
        Assert.Equal(26, trend.MonthsToLine(520, 0)!.Value, Tolerance);
        Assert.Equal(16, trend.MonthsToLine(520, 200)!.Value, Tolerance);
    }

    [Fact]
    public void LevelAtOrBelowTheLineIsThereNow()
    {
        Trend? trend = Trend.Of(Months(24, k => 1000 - 20 * k));

        Assert.NotNull(trend);
        Assert.Equal(0, trend.MonthsToLine(0, 0)!.Value);
        Assert.Equal(0, trend.MonthsToLine(-5, 0)!.Value);
    }

    [Fact]
    public void RisingLevelNeverReachesTheLine()
    {
        Trend? trend = Trend.Of(Months(24, k => 100 + 20 * k));

        Assert.NotNull(trend);
        Assert.Null(trend.MonthsToLine(580, 0));
    }

    [Fact]
    public void NoisyFlatLevelHasNoSignificantSlope()
    {
        Trend? trend = Trend.Of(Months(24, k => k % 2 == 0 ? 510 : 490));

        Assert.NotNull(trend);
        Assert.False(trend.SlopeCounts);
        Assert.Null(trend.MonthsToLine(500, 0));
        Assert.All(trend.Project(3), value => Assert.Equal(500, value, Tolerance));
    }

    [Fact]
    public void TooRecentAfterAChangeGivesNoLineAndNoForecast()
    {
        // A step from 100 to 500 six months ago (a power plant built): six months since the change are too few.
        Trend? trend = Trend.Of(Months(26, k => k <= 20 ? 100 : 500));

        Assert.NotNull(trend);
        Assert.True(trend.Recent);
        Assert.Equal(6, trend.ChangedMonthsAgo);
        Assert.Null(trend.MonthsToLine(500, 0));
        Assert.Empty(trend.Project(6));
    }

    [Fact]
    public void ProjectFollowsTheSlopeFromNow()
    {
        Trend? trend = Trend.Of(Months(24, k => 1000 - 20 * k));

        Assert.NotNull(trend);
        Assert.Equal(new[] { 500.0, 480.0, 460.0 }, trend.Project(3).ToArray());
    }

    [Fact]
    public void ProjectGoesNoFurtherThanTheDataBehindIt()
    {
        // Ten months fitted: the slope runs for ten months ahead, then the forecast stays flat.
        Trend? trend = Trend.Of(Months(10, k => 1000 - 20 * k));

        Assert.NotNull(trend);
        Assert.Equal(10, trend.N);
        IReadOnlyList<double> values = trend.Project(12);
        Assert.Equal(12, values.Count);
        Assert.Equal(600, values[9], Tolerance);
        Assert.Equal(600, values[10], Tolerance);
        Assert.Equal(600, values[11], Tolerance);
    }

    [Fact]
    public void FewerThanMinPointsIsNoTrend()
    {
        Assert.Null(Trend.Of(Months(Trend.MinPoints - 1, k => k)));
        Assert.Null(Trend.OfFlows(Months(5, _ => 1), Months(5, _ => 2), null));
    }
}

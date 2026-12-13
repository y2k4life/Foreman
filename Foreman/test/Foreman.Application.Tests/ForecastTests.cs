using System;
using System.Linq;
using Foreman.Application.Trends;
using Xunit;

namespace Foreman.Application.Tests;

public sealed class ForecastTests
{
    private static double[] Months(int count, Func<int, double> value) => Enumerable.Range(0, count).Select(value).ToArray();

    [Fact]
    public void RisingSeriesKeepsRising()
    {
        // Up 10 a month for 24 months: the next 6 keep climbing about 10 a month.
        var next = Forecast.Of(Months(24, k => 100 + 10 * k), 6);

        Assert.Equal(6, next.Count);
        Assert.All(next.Zip(next.Skip(1), (a, b) => b - a), step => Assert.Equal(10, step, 1));
        Assert.True(next[0] > 330);
    }

    [Fact]
    public void FlatSeriesStaysAtItsMean()
    {
        var next = Forecast.Of(Months(24, k => k % 2 == 0 ? 90 : 110), 3);

        Assert.All(next, v => Assert.Equal(100, v, 0));
    }

    [Fact]
    public void TooShortOrOneDeliveryHasNoForecast()
    {
        Assert.Empty(Forecast.Of(Months(5, k => k), 6));
        Assert.Empty(Forecast.Of(Months(24, k => k == 20 ? 500 : 0), 6));
    }

    [Fact]
    public void FallingSeriesStopsAtZero()
    {
        var next = Forecast.Of(Months(24, k => 240 - 10 * k), 12);

        Assert.All(next, v => Assert.True(v >= 0));
        Assert.Equal(0, next[^1]);
    }

    [Fact]
    public void AtMostTwentyFourPeriods() => Assert.Equal(Forecast.MaxPeriods, Forecast.Of(Months(24, k => k), 100).Count);
}

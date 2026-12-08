using System.Globalization;
using Foreman.Application.Http;

namespace Foreman.Application.Tests;

/// <summary>
/// The game's web server silently drops a header whose name or value is not printable ASCII
/// (HttpProtocol.isValidHeaderName / isValidHeaderValue), so the Server-Timing header must always be plain ASCII.
/// </summary>
public class ServerTimingTests
{
    [Fact]
    public void FormatsMillisecondsWithTwoDecimals()
    {
        Assert.Equal("collect;dur=4.20, write;dur=0.80", ServerTiming.Format(4.2, 0.8));
        Assert.Equal("collect;dur=1234.57, write;dur=0.00", ServerTiming.Format(1234.5678, 0));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("ar-SA")]
    public void IgnoresTheCurrentCulture(string culture)
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            Assert.Equal("collect;dur=1234.50, write;dur=0.25", ServerTiming.Format(1234.5, 0.25));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void HeaderIsPrintableAscii()
    {
        string value = ServerTiming.Format(98765.4321, 0.001);

        Assert.All(value, c => Assert.InRange(c, ' ', '~'));
        Assert.All(ServerTiming.HeaderName, c => Assert.True(c > ' ' && c < '\u007f' && c != ':'));
    }

    [Fact]
    public void TimerCountsUp()
    {
        RouteTimer timer = RouteTimer.Start();
        double first = timer.ElapsedMilliseconds;
        Thread.Sleep(5);
        double second = timer.ElapsedMilliseconds;

        Assert.True(first >= 0);
        Assert.True(second >= first + 4, $"{first} then {second}");
    }
}

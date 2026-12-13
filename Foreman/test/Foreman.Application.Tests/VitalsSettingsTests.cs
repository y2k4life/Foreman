using Foreman.Application.Domain.Vitals;
using Foreman.Application.Trends;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>
/// The player's vitals settings (alerts plan, step 5): the yellow and red minutes from the mod's config.json, made to
/// agree, and the run-out levels that follow them.
/// </summary>
public sealed class VitalsSettingsTests
{
    private static double[] Months(int count, Func<int, double> value) =>
        Enumerable.Range(1, count).Select(value).ToArray();

    /// <summary>3,000 stored, made 100 and used 150 a month: 60 game months, 60 real minutes at 1x.</summary>
    private static VitalsRunOut SixtyMinutes(VitalsSettings settings) =>
        RunOutRules.Stock("Diesel stock", "units", 3000, Trend.OfFlows(Months(24, _ => 100), Months(24, _ => 150), null),
            new RunOutClock(1, settings));

    [Fact]
    public void DefaultsAreSixtyAndThirtyWithAlertsOn()
    {
        VitalsSettings settings = VitalsSettings.Default;

        Assert.Equal(60, settings.YellowMinutes);
        Assert.Equal(30, settings.RedMinutes);
        Assert.True(settings.AlertsEnabled);
        Assert.Null(settings.Note);
    }

    [Fact]
    public void ValuesThatAgreeAreKept()
    {
        VitalsSettings settings = VitalsSettings.Create(90, 45, alertsEnabled: false);

        Assert.Equal(90, settings.YellowMinutes);
        Assert.Equal(45, settings.RedMinutes);
        Assert.False(settings.AlertsEnabled);
        Assert.Null(settings.Note);
    }

    [Fact]
    public void RedAboveYellowIsSwappedAndSaid()
    {
        // The game checks each value alone, so red 90 with yellow 60 can be set: the smaller is red.
        VitalsSettings settings = VitalsSettings.Create(60, 90, alertsEnabled: true);

        Assert.Equal(90, settings.YellowMinutes);
        Assert.Equal(60, settings.RedMinutes);
        Assert.Contains("red is used at 60 and yellow at 90", settings.Note);
    }

    [Fact]
    public void EqualMinutesGoStraightToRed()
    {
        VitalsSettings settings = VitalsSettings.Create(30, 30, alertsEnabled: true);

        Assert.Equal(VitalsLevel.Critical, new RunOutClock(1, settings).LevelOf(29, VitalsLevel.Critical));
        Assert.Equal(VitalsLevel.Ok, new RunOutClock(1, settings).LevelOf(30, VitalsLevel.Critical));
        Assert.Contains("straight to red", settings.Note);
    }

    [Fact]
    public void LevelsFollowTheSettings()
    {
        // The same 60 real minutes: ok by default (not under 60), watch with yellow at 90, red with red at 61.
        Assert.Equal(VitalsLevel.Ok, SixtyMinutes(VitalsSettings.Default).Level);
        Assert.Equal(VitalsLevel.Watch, SixtyMinutes(VitalsSettings.Create(90, 45, true)).Level);
        Assert.Equal(VitalsLevel.Critical, SixtyMinutes(VitalsSettings.Create(90, 61, true)).Level);
    }

    [Fact]
    public void ShorterMinutesCalmTheSameRow()
    {
        // Yellow 45, red 20: 25 real minutes (60 game months at 2.4x) is watch, where the defaults make it red.
        var clock = new RunOutClock(2.4, VitalsSettings.Create(45, 20, true));

        Assert.Equal(25, clock.RealMinutes(60), 1e-6);
        Assert.Equal(VitalsLevel.Watch, clock.LevelOf(clock.RealMinutes(60), VitalsLevel.Critical));
        Assert.Equal(VitalsLevel.Critical, RunOutClock.At(2.4).LevelOf(25, VitalsLevel.Critical));
        Assert.Equal(VitalsLevel.Critical, clock.LevelOf(19, VitalsLevel.Critical));
        Assert.Equal(VitalsLevel.Ok, clock.LevelOf(50, VitalsLevel.Critical));
    }

    [Fact]
    public void CapStillHolds()
    {
        // Housing stops at watch whatever the minutes.
        var clock = new RunOutClock(1, VitalsSettings.Create(120, 90, true));

        Assert.Equal(VitalsLevel.Watch, clock.LevelOf(10, VitalsLevel.Watch));
    }
}

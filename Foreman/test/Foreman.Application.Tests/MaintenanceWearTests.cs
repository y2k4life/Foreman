using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

public class MaintenanceWearTests
{
    // A tree harvester in a new game (2026-12-27): 280 of its 96 points (the new-building boost), 4.0 a month working.
    private const double Harvester = (280 - 72) / 4.0;

    [Fact]
    public void ABuildingWearsWhenItFallsUnderThreeQuartersOfItsPoints()
    {
        Assert.Equal(52, MaintenanceWear.MonthsToWear(280, 96, 4.0));
        Assert.Equal(0, MaintenanceWear.MonthsToWear(60, 96, 4.0));
        Assert.Null(MaintenanceWear.MonthsToWear(96, 96, 0));
    }

    [Theory]
    // 52 minutes at 1x: under the yellow line, not the red one.
    [InlineData(1, VitalsLevel.Watch)]
    // 17 minutes at 3x: a fast start really has that long to get a depot running.
    [InlineData(3, VitalsLevel.Critical)]
    public void ANewGameWithoutADepotRunsOutWhenTheFirstBuildingWears(double speed, VitalsLevel level)
    {
        VitalsRunOut runOut = MaintenanceWear.NothingToGive("Maintenance I", hasDepot: false, Harvester, "Tree harvester", RunOutClock.At(speed))!;

        Assert.Equal(level, runOut.Level);
        Assert.Contains("no Maintenance I yet: buildings run on their own points, and Tree harvester falls under 75%", runOut.Text);
        Assert.EndsWith("build a maintenance depot", runOut.Text);
    }

    [Fact]
    public void AnEmptyPoolWithABuildingAlreadyWornIsCriticalNow()
    {
        VitalsRunOut runOut = MaintenanceWear.NothingToGive("Maintenance I", hasDepot: true, 0, "Tree harvester", RunOutClock.At(1))!;

        Assert.Equal(VitalsLevel.Critical, runOut.Level);
        Assert.Equal(0, runOut.RealMinutesLeft);
        Assert.Contains("Maintenance I is EMPTY and Tree harvester is under 75% of its points", runOut.Text);
        Assert.EndsWith("get the maintenance depots making it again", runOut.Text);
    }

    [Fact]
    public void NothingSpendingItHasNoRunOut()
    {
        Assert.Null(MaintenanceWear.NothingToGive("Maintenance I", hasDepot: false, null, null, RunOutClock.At(1)));
    }
}

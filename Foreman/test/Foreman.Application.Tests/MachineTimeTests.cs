using Foreman.Application.Machines;

namespace Foreman.Application.Tests;

public class MachineTimeTests
{
    [Fact]
    public void AMonthPausedHalfIsHalfPaused() => Assert.Equal(50, MachineTime.PausedPercent(300, MachineTime.TicksPerMonth));

    [Fact]
    public void NothingCountedIsPausedThroughout()
    {
        double paused = MachineTime.PausedPercent(0, MachineTime.TicksPerMonth);
        Assert.Equal(100, paused);
        Assert.True(MachineTime.PausedThroughout(paused));
    }

    [Fact]
    public void ANeverPausedMonthIsNotPaused() => Assert.Equal(0, MachineTime.PausedPercent(600, MachineTime.TicksPerMonth));

    // A pump working all the time it was not paused, paused half the month, drew for half the month.
    [Fact]
    public void WorkingAllUnpausedTimeOfAHalfPausedMonthIsHalfTheMonth() => Assert.Equal(0.5, MachineTime.ShareOfPeriod(100, 50));

    [Fact]
    public void ShareOfPeriodWithoutPausingIsTheShare() => Assert.Equal(0.8, MachineTime.ShareOfPeriod(80, 0), 9);
}

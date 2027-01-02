using Foreman.Application.Domain.Research;

namespace Foreman.Advisor.Tests;

/// <summary>Time to a research target: the labs running now, at the share of their unpaused time they worked (0.8.9).</summary>
public class ResearchSpeedTests
{
    private static LabInfo Lab(bool paused, double working, double pausedLastMonth) => new()
    {
        Constructed = true,
        Paused = paused,
        StepsPerMonth = 10,
        LastMonth = new LabTime { Working = working, Paused = pausedLastMonth },
    };

    [Fact]
    public void ALabPausedNowAddsNothing()
    {
        var research = new ResearchResponse { Labs = [Lab(paused: false, working: 100, pausedLastMonth: 0), Lab(paused: true, working: 100, pausedLastMonth: 0)] };
        Assert.Equal(10, ResearchTools.Speed(research));
    }

    [Fact]
    public void ALabPausedHalfLastMonthAndRunningNowRunsAtItsUnpausedShare()
    {
        var research = new ResearchResponse { Labs = [Lab(paused: false, working: 80, pausedLastMonth: 50)] };
        Assert.Equal(8, ResearchTools.Speed(research));
    }

    [Fact]
    public void ALabPausedAllLastMonthAndRunningNowRunsAtFullSpeed()
    {
        var research = new ResearchResponse { Labs = [Lab(paused: false, working: 0, pausedLastMonth: 100)] };
        Assert.Equal(10, ResearchTools.Speed(research));
    }
}

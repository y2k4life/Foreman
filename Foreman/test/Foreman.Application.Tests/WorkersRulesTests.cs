using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

public class WorkersRulesTests
{
    [Fact]
    public void StarvationHoldingWorkersBackIsCriticalAndPointsAtFood()
    {
        (VitalsLevel level, string why) = WorkersRules.Withheld(starving: 42, quarantine: 0)!.Value;

        Assert.Equal(VitalsLevel.Critical, level);
        Assert.Equal("42 workers held back by starvation: fix Food first (see the Food row)", why);
    }

    [Fact]
    public void TheQuarantineEdictIsWatchAndNotCalledStarvation()
    {
        (VitalsLevel level, string why) = WorkersRules.Withheld(starving: 0, quarantine: 30)!.Value;

        Assert.Equal(VitalsLevel.Watch, level);
        Assert.Equal("30 workers held back by the Quarantine edict", why);
        Assert.DoesNotContain("starv", why);
    }

    [Fact]
    public void BothAreNamedWithStarvationFirst()
    {
        (VitalsLevel level, string why) = WorkersRules.Withheld(starving: 42, quarantine: 30)!.Value;

        Assert.Equal(VitalsLevel.Critical, level);
        Assert.EndsWith("; 30 more held back by the Quarantine edict", why);
    }

    [Fact]
    public void NoneHeldBackHasNoReason()
    {
        Assert.Null(WorkersRules.Withheld(0, 0));
    }
}

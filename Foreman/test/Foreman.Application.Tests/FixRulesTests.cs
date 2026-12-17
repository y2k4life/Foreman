using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>The one fix for a supply running out, from the state of the buildings that make it.</summary>
public sealed class FixRulesTests
{
    private static MakerState Assembly(string state, bool paused = false, string? starvedOn = null) =>
        new MakerState("AssemblyElectrifiedT2", "Assembly III", state, paused, 6, starvedOn, starvedOn is null ? null : "Steel");

    [Fact]
    public void NothingMakesItBuildsOne()
    {
        VitalsSupplyFix? fix = FixRules.Choose(new List<MakerState>(), 4, ("DistillationTowerT2", "Distillation (stage II)"));

        Assert.NotNull(fix);
        Assert.Equal(VitalsFixAction.Build, fix!.Action);
        Assert.Equal("Distillation (stage II)", fix.BuildingName);
    }

    [Fact]
    public void NothingMakesItAndNothingCouldGivesNoFix()
    {
        Assert.Null(FixRules.Choose(new List<MakerState>(), 4, null));
    }

    [Fact]
    public void PausedComesFirst()
    {
        var makers = new List<MakerState> { Assembly("Working"), Assembly("Paused", paused: true), Assembly("NotEnoughInput") };

        VitalsSupplyFix fix = FixRules.Choose(makers, 4, null)!;

        Assert.Equal(VitalsFixAction.Unpause, fix.Action);
        Assert.Equal(1, fix.Count);
        Assert.Equal(3, fix.Of);
    }

    [Fact]
    public void StoppedSaysWhy()
    {
        var makers = new List<MakerState> { Assembly("Working"), Assembly("NotEnoughWorkers"), Assembly("NotEnoughWorkers") };

        VitalsSupplyFix fix = FixRules.Choose(makers, 4, null)!;

        Assert.Equal(VitalsFixAction.Restore, fix.Action);
        Assert.Equal(2, fix.Count);
        Assert.Equal("free up workers or build housing", fix.Reason);
    }

    [Fact]
    public void FarmLowFertilityIsRestore()
    {
        var farms = new List<MakerState> { new MakerState("FarmT1", "Farm", "LowFertility", false, 10), new MakerState("FarmT1", "Farm", "Growing", false, 10) };

        VitalsSupplyFix fix = FixRules.Choose(farms, 2, null)!;

        Assert.Equal(VitalsFixAction.Restore, fix.Action);
        Assert.Equal("feed it fertilizer", fix.Reason);
        Assert.Equal(1, fix.Count);
        Assert.Equal(2, fix.Of);
    }

    [Fact]
    public void StarvedNamesTheInput()
    {
        var makers = new List<MakerState> { Assembly("NotEnoughInput", starvedOn: "Product_Steel") };

        VitalsSupplyFix fix = FixRules.Choose(makers, 4, null)!;

        Assert.Equal(VitalsFixAction.FeedInput, fix.Action);
        Assert.Equal("Product_Steel", fix.Input);
        Assert.Equal("Steel", fix.InputName);
    }

    [Fact]
    public void AllWorkingAddsEnoughToCloseTheGap()
    {
        // Each makes 6 a month at full; 7 short needs 2 more.
        var makers = new List<MakerState> { Assembly("Working"), Assembly("Working") };

        VitalsSupplyFix fix = FixRules.Choose(makers, 7, null)!;

        Assert.Equal(VitalsFixAction.AddBuildings, fix.Action);
        Assert.Equal(2, fix.Count);
        Assert.Equal(2, fix.Of);
    }

    [Fact]
    public void AllWorkingAndNotShortStillAddsOne()
    {
        VitalsSupplyFix fix = FixRules.Choose(new List<MakerState> { Assembly("Working") }, 0, null)!;

        Assert.Equal(VitalsFixAction.AddBuildings, fix.Action);
        Assert.Equal(1, fix.Count);
    }

    [Fact]
    public void PausedSoleFarmIsAllStopped()
    {
        Assert.True(FixRules.AllStopped(new List<MakerState> { new MakerState("FarmT1", "Farm", "Paused", true, 9) }));
    }

    [Fact]
    public void OneWorkingMakerIsNotAllStopped()
    {
        var farms = new List<MakerState> { new MakerState("FarmT1", "Farm", "Paused", true, 9), new MakerState("FarmT1", "Farm", "Growing", false, 9) };

        Assert.False(FixRules.AllStopped(farms));
    }

    [Fact]
    public void NoMakersIsNotAStop()
    {
        Assert.False(FixRules.AllStopped(new List<MakerState>()));
    }

    [Fact]
    public void StarvedMakerStillCountsAsRunning()
    {
        // Starved on an input: the fix is to feed it, and it makes again as soon as the input comes.
        Assert.False(FixRules.AllStopped(new List<MakerState> { Assembly("NotEnoughInput", starvedOn: "Product_Steel") }));
    }

    [Fact]
    public void CauseNamesThePausedFarm()
    {
        var farms = new List<MakerState> { new MakerState("FarmT1", "Farm (Potato)", "Paused", true, 9) };

        Assert.Equal("Farm (Potato) paused", FixRules.CauseOf(farms, "eaten", 0, 8, 400));
    }

    [Fact]
    public void CauseSaysWhyItStoppedAndTheFixWhatToDo()
    {
        var farms = new List<MakerState> { new MakerState("FarmT1", "Farm (Potato)", "NotEnoughWater", false, 9) };

        Assert.Equal("Farm (Potato) out of water", FixRules.CauseOf(farms, "eaten", 0, 8, 400));
        Assert.Equal("irrigate it or wait for rain", FixRules.Choose(farms, 8, null)!.Reason);
    }

    [Fact]
    public void CauseCountsTheStoppedOnes()
    {
        var farms = new List<MakerState> { new MakerState("FarmT1", "Farm (Corn)", "LowFertility", false, 9), new MakerState("FarmT1", "Farm (Corn)", "Growing", false, 9) };

        Assert.Equal("Farm (Corn) (1 of 2) fertility too low", FixRules.CauseOf(farms, "eaten", 9, 12, 100));
    }

    [Fact]
    public void CauseNamesTheStarvedInput()
    {
        Assert.Equal("Assembly III starved on Steel", FixRules.CauseOf(new List<MakerState> { Assembly("NotEnoughInput", starvedOn: "Product_Steel") }, "used", 4, 6, 50));
    }

    [Fact]
    public void AllWorkingButShortIsUsedFasterThanMade()
    {
        Assert.Equal("Eaten faster than it is made", FixRules.CauseOf(new List<MakerState> { Assembly("Working") }, "eaten", 5, 8, 400));
    }

    [Fact]
    public void NothingMakesItSaysSo()
    {
        Assert.Equal("Used, and nothing makes it", FixRules.CauseOf(new List<MakerState>(), "used", 0, 3, 50));
        Assert.Equal("Out of stock", FixRules.CauseOf(new List<MakerState>(), "used", 0, 0, 0));
        Assert.Null(FixRules.CauseOf(new List<MakerState> { Assembly("Working") }, "used", 6, 5, 50));
    }
}

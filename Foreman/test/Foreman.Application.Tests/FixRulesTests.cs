using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>The one fix for a supply running out, from the state of the buildings that make it.</summary>
public sealed class FixRulesTests
{
    private static MakerState Assembly(string state, bool paused = false, string? starvedOn = null) =>
        new MakerState("AssemblyElectrifiedT2", "Assembly III", state, paused, 6, starvedOn, starvedOn is null ? null : "Steel");

    private static MakerState Placed(int id, string state, bool paused = false, string? starvedOn = null, double? worked = null) =>
        new MakerState("AssemblyElectrifiedT2", "Assembly III", state, paused, 6, starvedOn, starvedOn is null ? null : "Steel",
            workedShare: worked, entityId: id);

    [Fact]
    public void FixNamesTheBuildingsItIsAbout()
    {
        var makers = new List<MakerState>
        {
            Placed(11, "Working"),
            Placed(12, "NotEnoughInput", starvedOn: "Product_Steel", worked: 0.3),
            Placed(13, "NotEnoughInput", starvedOn: "Product_Steel"),
        };

        VitalsSupplyFix fix = FixRules.Choose(makers, 4, null)!;

        Assert.Equal(VitalsFixAction.FeedInput, fix.Action);
        Assert.Equal(new[] { 12, 13 }, fix.Entities!.Select(e => e.Id));
        Assert.Equal("Starved on Steel, worked 30% of last month", fix.Entities![0].State);
        Assert.Equal("Starved on Steel", fix.Entities![1].State);
    }

    [Fact]
    public void PausedFixNamesOnlyThePausedOnes()
    {
        var makers = new List<MakerState> { Placed(21, "Working"), Placed(22, "Working", paused: true) };

        VitalsSupplyFix fix = FixRules.Choose(makers, 0, null)!;

        Assert.Equal(new[] { 22 }, fix.Entities!.Select(e => e.Id));
        Assert.Equal("Paused", fix.Entities![0].State);
    }

    [Fact]
    public void FixWithoutEntityIdsHasNoList()
    {
        VitalsSupplyFix fix = FixRules.Choose(new List<MakerState> { Assembly("Paused", paused: true) }, 0, null)!;

        Assert.Null(fix.Entities);
    }

    [Fact]
    public void FinishNamesThePlacedOnes()
    {
        var placed = new PlacedMakers("DistillationTowerT2", "Distillation (stage II)", 1, 24, new[] { 822 });

        VitalsSupplyFix fix = FixRules.Choose(new List<MakerState>(), 4, null, placed: placed)!;

        Assert.Equal(VitalsFixAction.FinishBuilding, fix.Action);
        VitalsEntity entity = Assert.Single(fix.Entities!);
        Assert.Equal(822, entity.Id);
        Assert.Equal("Placed, not built", entity.State);
    }

    [Fact]
    public void AddBuildingsNamesNone()
    {
        VitalsSupplyFix fix = FixRules.Choose(new List<MakerState> { Placed(31, "Working") }, 4, null)!;

        Assert.Equal(VitalsFixAction.AddBuildings, fix.Action);
        Assert.Null(fix.Entities);
    }

    [Theory]
    [InlineData("Working", false, null, null, 0.82, "Working 82% of last month")]
    [InlineData("Working", false, null, null, null, "Working")]
    [InlineData("Broken", false, null, null, null, "Broken")]
    [InlineData("NotEnoughWorkers", false, null, null, null, "Short of workers")]
    [InlineData("OutputFull", false, "Exhaust", null, null, "Blocked: Exhaust has nowhere to go")]
    [InlineData(MakerState.MainOutputFull, false, "Diesel", null, null, "Full of Diesel: not taken away")]
    [InlineData("Working", true, null, null, null, "Paused")]
    [InlineData("WaitingForTruck", false, null, null, null, "Waiting for truck")]
    public void StateTextReadsLikeTheCard(string state, bool paused, string? full, string? starved, double? worked, string expected)
    {
        var maker = new MakerState("X", "X", state, paused, 1, starved, starved, full, workedShare: worked);

        Assert.Equal(expected, FixRules.StateText(maker));
    }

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

    [Fact]
    public void MainProductFullIsATransportProblem()
    {
        var distiller = new List<MakerState> { new MakerState("BasicDieselDistiller", "Basic distiller", MakerState.MainOutputFull, false, 81, fullOutputName: "Diesel") };

        Assert.Equal("Diesel made but not reaching storage: Basic distiller is full of it", FixRules.CauseOf(distiller, "used", 0, 8, 554));
        Assert.Equal(VitalsFixAction.AddStorage, FixRules.Choose(distiller, 8, null)!.Action);
        Assert.False(FixRules.AllStopped(distiller));
    }

    [Fact]
    public void MainProductFullWithNobodyStarvedIsABacklogNotACause()
    {
        // Seen in game 2026-12-26: Distillation II full of Diesel, its tanks and the fuel station full, nothing short of
        // Diesel; used 50 a month against 36 it can make. The cause is the use, the fix one more distiller.
        var distillers = new List<MakerState> { new MakerState("DistillationT2", "Distillation (stage II)", MakerState.MainOutputFull, false, 36, fullOutputName: "Diesel") };

        Assert.Equal("Used faster than it is made", FixRules.CauseOf(distillers, "used", 36, 50, 829, consumersStarved: false));
        VitalsSupplyFix fix = FixRules.Choose(distillers, 50 - 36, null, consumersStarved: false)!;
        Assert.Equal(VitalsFixAction.AddBuildings, fix.Action);
        Assert.Equal(1, fix.Count);
    }

    [Fact]
    public void PlacedMakersAreFinishedBeforeMoreAreBuilt()
    {
        // Seen 2026-12-26: Distillation II 1 of 2 built, working flat out, 36 made, 50 used; the card said "build 1 more".
        var distillers = new List<MakerState> { new MakerState("DistillationT2", "Distillation (stage II)", "Working", false, 36) };
        var placed = new PlacedMakers("DistillationT2", "Distillation (stage II)", 1, 36);

        VitalsSupplyFix fix = FixRules.Choose(distillers, 50 - 36, null, placed: placed)!;

        Assert.Equal(VitalsFixAction.FinishBuilding, fix.Action);
        Assert.Equal(1, fix.Count);
        Assert.Equal(2, fix.Of);
        Assert.Null(fix.Reason);
    }

    [Fact]
    public void PlacedMakersShortOfTheGapSayHowManyMore()
    {
        var distillers = new List<MakerState> { new MakerState("DistillationT2", "Distillation (stage II)", "Working", false, 36) };
        var placed = new PlacedMakers("DistillationT2", "Distillation (stage II)", 1, 36);

        VitalsSupplyFix fix = FixRules.Choose(distillers, 100 - 36, null, placed: placed)!;

        Assert.Equal(VitalsFixAction.FinishBuilding, fix.Action);
        Assert.Equal("then build 1 more", fix.Reason);
    }

    [Fact]
    public void APausedMakerIsFixedBeforeAPlacedOneIsFinished()
    {
        var distillers = new List<MakerState> { new MakerState("DistillationT2", "Distillation (stage II)", "Paused", true, 36) };
        var placed = new PlacedMakers("DistillationT2", "Distillation (stage II)", 1, 36);

        Assert.Equal(VitalsFixAction.Unpause, FixRules.Choose(distillers, 36, null, placed: placed)!.Action);
    }

    [Fact]
    public void OnlyPlacedMakersAreFinished()
    {
        var placed = new PlacedMakers("AssemblyManual", "Assembly (manual)", 1, 12);

        VitalsSupplyFix fix = FixRules.Choose([], 12, ("AssemblyManual", "Assembly (manual)"), placed: placed)!;

        Assert.Equal(VitalsFixAction.FinishBuilding, fix.Action);
        Assert.Equal(1, fix.Of);
    }

    [Fact]
    public void EveryFoodMarketPausedIsUnpaused()
    {
        // The Food row is Critical with every market paused (the food is in storage, nobody can get it): the market
        // card gets the same fix as paused makers.
        var markets = new List<MakerState>
        {
            new MakerState("SettlementFoodModule", "Food market", "Paused", true, 0),
            new MakerState("SettlementFoodModule", "Food market", "Paused", true, 0),
        };

        VitalsSupplyFix fix = FixRules.Choose(markets, 0, null)!;

        Assert.Equal(VitalsFixAction.Unpause, fix.Action);
        Assert.Equal("Food market", fix.BuildingName);
        Assert.Equal(2, fix.Count);
        Assert.Equal(2, fix.Of);
    }

    [Fact]
    public void ARainFedFarmOutOfWaterNeedsAnIrrigatedFarm()
    {
        // Seen 2026-12-22, save two-farms: the rain-fed farm lost 4-5 crops in dry spells; "irrigate it" cannot be done.
        var farms = new List<MakerState> { new MakerState("FarmT1", "Farm (Potato)", "NotEnoughWater", false, 9, rainFed: true) };

        Assert.Equal("Farm (Potato) has no irrigation: crops die in dry weather", FixRules.CauseOf(farms, "eaten", 0, 3.8, 80));
        VitalsSupplyFix fix = FixRules.Choose(farms, 3.8, null, irrigatedFarm: ("FarmT2", "Irrigated farm"))!;
        Assert.Equal(VitalsFixAction.Restore, fix.Action);
        Assert.Equal("no irrigation, so build a new Irrigated farm and grow the same crop there", fix.Reason);
        Assert.Equal("no irrigation, so wait for rain, or research an irrigated farm", FixRules.Choose(farms, 3.8, null)!.Reason);
    }

    [Fact]
    public void AnIrrigatedFarmOutOfWaterIsIrrigated()
    {
        var farms = new List<MakerState> { new MakerState("FarmT2", "Irrigated farm (Potato)", "NotEnoughWater", false, 9) };

        Assert.Equal("Irrigated farm (Potato) out of water", FixRules.CauseOf(farms, "eaten", 0, 3.8, 80));
        Assert.Equal("irrigate it or wait for rain", FixRules.Choose(farms, 3.8, null, irrigatedFarm: ("FarmT2", "Irrigated farm"))!.Reason);
    }

    [Fact]
    public void ByProductFullStopsTheRecipe()
    {
        var distiller = new List<MakerState> { new MakerState("BasicDieselDistiller", "Basic distiller", "OutputFull", false, 81, fullOutputName: "Waste water") };

        Assert.Equal("Basic distiller blocked: Waste water has nowhere to go", FixRules.CauseOf(distiller, "used", 0, 8, 554));
        VitalsSupplyFix fix = FixRules.Choose(distiller, 8, null)!;
        Assert.Equal(VitalsFixAction.Restore, fix.Action);
        Assert.Equal("move Waste water away: pipe it to a dump, a treatment plant or a tank", fix.Reason);
        Assert.True(FixRules.AllStopped(distiller));
    }

    [Fact]
    public void ExcavatorOutOfFuelSaysSoAndPointsToFuel()
    {
        var excavators = new List<MakerState>
        {
            new MakerState("ExcavatorT1", "Excavator", "NoFuel", false, 25),
            new MakerState("ExcavatorT1", "Excavator", "Working", false, 25),
        };

        Assert.Equal("Excavator (1 of 2) out of fuel", FixRules.CauseOf(excavators, "used", 25, 40, 300));
        VitalsSupplyFix fix = FixRules.Choose(excavators, 15, null)!;
        Assert.Equal(VitalsFixAction.Restore, fix.Action);
        Assert.Equal("get fuel to it: see Fuel", fix.Reason);
    }

    [Fact]
    public void GeneratorsPausedSayUnpause()
    {
        var generators = new List<MakerState>
        {
            new MakerState("DieselGenerator", "Diesel generator", "Paused", true, 0),
            new MakerState("DieselGenerator", "Diesel generator", "Paused", true, 0),
            new MakerState("DieselGenerator", "Diesel generator", "Working", false, 0),
        };

        Assert.Equal("Diesel generator (2 of 3) paused", FixRules.CauseOf(generators, "used", 0, 0, 1));
        VitalsSupplyFix fix = FixRules.Choose(generators, 0, null)!;
        Assert.Equal(VitalsFixAction.Unpause, fix.Action);
        Assert.Equal(2, fix.Count);
    }

    [Fact]
    public void GeneratorOffNotPausedSendsToWorkersAndMaintenance()
    {
        var generators = new List<MakerState> { new MakerState("DieselGenerator", "Diesel generator", "NotRunning", false, 0) };

        Assert.Equal("Diesel generator not running (short of workers or maintenance)", FixRules.CauseOf(generators, "used", 0, 0, 1));
        Assert.Equal("check Workers and Maintenance", FixRules.Choose(generators, 0, null)!.Reason);
    }

    [Fact]
    public void ReactorInMeltdownSaysCoolIt()
    {
        var reactors = new List<MakerState> { new MakerState("NuclearReactor", "Nuclear reactor", "Meltdown", false, 600) };

        Assert.Equal("Nuclear reactor overheated, cooling down", FixRules.CauseOf(reactors, "used", 0, 600, 0));
        VitalsSupplyFix fix = FixRules.Choose(reactors, 600, null)!;
        Assert.Equal(VitalsFixAction.Restore, fix.Action);
        Assert.Equal("keep its water coming and set a lower power level", fix.Reason);
        Assert.True(FixRules.AllStopped(reactors));
    }

    [Fact]
    public void ReactorShortOfMaintenanceSendsToMaintenance()
    {
        var reactors = new List<MakerState> { new MakerState("NuclearReactor", "Nuclear reactor", "NotEnoughMaintenance", false, 600) };

        Assert.Equal("Nuclear reactor short of maintenance", FixRules.CauseOf(reactors, "used", 0, 600, 0));
        Assert.Equal("get maintenance to it: see Maintenance", FixRules.Choose(reactors, 600, null)!.Reason);
    }

    [Fact]
    public void ReactorOutOfFuelFeedsTheFuel()
    {
        var reactors = new List<MakerState>
        {
            new MakerState("NuclearReactor", "Nuclear reactor", "NotEnoughInput", false, 600, "Product_UraniumRod", "Uranium rod"),
        };

        Assert.Equal("Nuclear reactor starved on Uranium rod", FixRules.CauseOf(reactors, "used", 0, 600, 0));
        VitalsSupplyFix fix = FixRules.Choose(reactors, 600, null)!;
        Assert.Equal(VitalsFixAction.FeedInput, fix.Action);
        Assert.Equal("Product_UraniumRod", fix.Input);
    }

    [Fact]
    public void DistillerFullOfDieselWaitsForRoom()
    {
        var distillers = new List<MakerState> { new MakerState("BasicDieselDistiller", "Basic distiller", MakerState.MainOutputFull, false, 30) };

        Assert.True(FixRules.AllWaitingForRoom(distillers));
    }

    [Fact]
    public void OneWorkingMakerIsNotWaiting()
    {
        var distillers = new List<MakerState>
        {
            new MakerState("BasicDieselDistiller", "Basic distiller", MakerState.MainOutputFull, false, 30),
            new MakerState("BasicDieselDistiller", "Basic distiller", "Working", false, 30),
        };

        Assert.False(FixRules.AllWaitingForRoom(distillers));
    }

    [Fact]
    public void FullOfByProductOrPausedIsNotWaiting()
    {
        var byProduct = new List<MakerState> { new MakerState("BasicDieselDistiller", "Basic distiller", "OutputFull", false, 30, fullOutputName: "Sour water") };
        var paused = new List<MakerState> { new MakerState("BasicDieselDistiller", "Basic distiller", MakerState.MainOutputFull, true, 30) };

        Assert.False(FixRules.AllWaitingForRoom(byProduct));
        Assert.False(FixRules.AllWaitingForRoom(paused));
        Assert.False(FixRules.AllWaitingForRoom(new List<MakerState>()));
    }

    [Fact]
    public void WorkingExcavatorsShortGetMore()
    {
        var excavators = new List<MakerState> { new MakerState("ExcavatorT1", "Excavator", "Working", false, 25), new MakerState("ExcavatorT1", "Excavator", "Working", false, 25) };

        VitalsSupplyFix fix = FixRules.Choose(excavators, 30, null)!;

        Assert.Equal(VitalsFixAction.AddBuildings, fix.Action);
        Assert.Equal(2, fix.Count);
        Assert.Equal("Used faster than it is made", FixRules.CauseOf(excavators, "used", 50, 80, 300));
    }
}

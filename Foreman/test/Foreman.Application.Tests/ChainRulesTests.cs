using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>
/// The chain run-out ("can make now", agreed 2026-12-22) and the vitals' hysteresis: supply judged by the makers'
/// state now, the weakest input setting the pace; worse at once, better after the lead time.
/// </summary>
public sealed class ChainRulesTests
{
    private static readonly RunOutClock s_oneX = RunOutClock.At(1);

    private static double[] Used(double perMonth) => Enumerable.Repeat(perMonth, 24).ToArray();

    private static VitalsRunOut Parts(ChainMaker maker, double stored = 600) =>
        ChainRules.Stock("Mechanical parts stock", "units", stored, 600, Used(60), [maker], leadMonths: 1, harmAfterMonths: 0, s_oneX);

    // Sandbox 2026-12-27, Heavy oil: 14 distillations at 12 a month, at that second 2 working, 4 starved of steam, 8
    // blocked by Medium oil; 36.1% working last month; the stock rose 7 to 109 over the last 14 months.
    private static readonly double[] s_heavyOilUsed =
        [60, 42, 42, 48, 54, 42, 48, 42, 54, 54, 54, 42, 66, 54, 48, 48, 60, 48, 48, 48, 60, 48, 54, 42];

    private static readonly double[] s_heavyOilStored =
        [153, 171, 187, 193, 24, 34, 55, 65, 75, 7, 10, 12, 18, 22, 34, 45, 50, 54, 69, 80, 82, 95, 99, 109];

    private static List<ChainMaker> Distillations(double? workedShare) =>
        Enumerable.Repeat(ChainMakerState.Making, 2)
            .Concat(Enumerable.Repeat(ChainMakerState.Starved, 4))
            .Concat(Enumerable.Repeat(ChainMakerState.Stopped, 8))
            .Select(state => new ChainMaker("Distillation (stage I)", state, 12, workedShare: workedShare))
            .ToList();

    private static VitalsRunOut HeavyOil(double? workedShare, double[] stored) =>
        ChainRules.Stock("Heavy oil stock", "units", stored[^1], double.MaxValue, s_heavyOilUsed, Distillations(workedShare), 1, 0, s_oneX,
            storedMonths: stored);

    [Fact]
    public void MakersThatSwitchOnAndOffCountAtTheShareTheyWorked()
    {
        // 14 x 12 x 0.361 = 61 a month against about 50 used: it holds.
        VitalsRunOut runOut = HeavyOil(0.361, s_heavyOilStored);

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
    }

    [Fact]
    public void WithoutTheShareTheMakersCountAsTheyAreNow()
    {
        // 2 x 12 = 24 a month against about 50: Critical, as before (old recordings, paused makers).
        VitalsRunOut runOut = HeavyOil(null, s_heavyOilStored);

        Assert.Equal(VitalsLevel.Critical, runOut.Level);
    }

    [Fact]
    public void AStockThatFellKeepsTheMakersAsTheyAreNow()
    {
        // The same makers with the stock falling 300 to 109: what they made did not keep up, so the share is not trusted.
        double[] falling = Enumerable.Range(0, 24).Select(month => 300 - month * (300 - 109) / 23.0).ToArray();
        VitalsRunOut runOut = HeavyOil(0.361, falling);

        Assert.Equal(VitalsLevel.Critical, runOut.Level);
    }

    [Fact]
    public void ABacklogHolds()
    {
        // Full output, Iron plentiful: the assemblies make 90 when there is room; 60 is used.
        var iron = new ChainInput("Iron", 5000, 150);
        VitalsRunOut runOut = Parts(new ChainMaker("Assembly", ChainMakerState.Making, 90, inputs: [new ChainUse(iron, 1)]));

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Null(runOut.GameMonthsLeft);
        Assert.Equal("chain", runOut.State);
    }

    [Fact]
    public void AHugeStockWithNothingMadeLastsStockOverUse()
    {
        VitalsRunOut runOut = ChainRules.Stock("Parts", "units", 200000, double.MaxValue, Used(60),
            [new ChainMaker("Assembly", ChainMakerState.Stopped, 90)], 1, 0, s_oneX);

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
    }

    [Fact]
    public void StoppedMakersCountNothing()
    {
        // 600 at 60 a month: 10 game months, Critical at 1x.
        VitalsRunOut runOut = Parts(new ChainMaker("Assembly", ChainMakerState.Stopped, 90));

        Assert.Equal(10, runOut.GameMonthsLeft!.Value, 1);
        Assert.Equal(VitalsLevel.Critical, runOut.Level);
    }

    [Fact]
    public void StarvedWithTheInputInStockIsADeliveryProblem()
    {
        var iron = new ChainInput("Iron", 5000, 150);
        VitalsRunOut runOut = Parts(new ChainMaker("Assembly", ChainMakerState.Starved, 90, inputs: [new ChainUse(iron, 1)]));

        Assert.Equal(10, runOut.GameMonthsLeft!.Value, 1);
    }

    [Fact]
    public void TheBacklogLastsAsLongAsTheInputLeft()
    {
        // Iron's makers stopped with 300 left: 300 more parts, then the 600 held: (600 + 300) / 60 = 15 game months.
        var iron = new ChainInput("Iron", 300, 0);
        VitalsRunOut runOut = Parts(new ChainMaker("Assembly", ChainMakerState.Making, 90, inputs: [new ChainUse(iron, 1)]));

        Assert.Equal(15, runOut.GameMonthsLeft!.Value, 0);
    }

    [Fact]
    public void ANearFullPoolWithItsDepotsPausedIsCritical()
    {
        // Seen in game 2026-12-23: Maintenance I 2434 of 2640 (92%), both depots paused, 207 used a month:
        // empty in ~12 game months, harm 6 later, lead 1: ~17 real minutes at 1x.
        VitalsRunOut runOut = ChainRules.Stock("Maintenance I stock", "units", 2434, 2640, Used(207),
            [new ChainMaker("Maintenance depot", ChainMakerState.Stopped, 440)], 1, 6, s_oneX);

        Assert.Equal(VitalsLevel.Critical, runOut.Level);
    }

    [Fact]
    public void ANearFullPoolWithItsDepotsWaitingForRoomHolds()
    {
        VitalsRunOut runOut = ChainRules.Stock("Maintenance I stock", "units", 2603, 2640, Used(215),
            [new ChainMaker("Maintenance depot", ChainMakerState.Making, 440)], 1, 6, s_oneX);

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
    }

    [Fact]
    public void GrowthIsNotStretchedPastTheHistoryItWasSeenOver()
    {
        // Seen in game 2026-12-25 at 3x: Electronics 413, can make 12, used 5.8 growing 0.2 a month; 180 game months ahead.
        ChainMaker[] assembly = [new ChainMaker("Assembly", ChainMakerState.Making, 12)];

        // Stretched 180 months, use passes 12 after 31: empty within the horizon.
        Assert.NotNull(ChainRules.MonthsToEmpty(413, 450, 5.8, 0.2, assembly, 180, countUncertain: true));
        // Grown for the 24 months seen, it stays at 10.6: under 12, so it holds.
        Assert.Null(ChainRules.MonthsToEmpty(413, 450, 5.8, 0.2, assembly, 180, countUncertain: true, growthMonths: 24));
    }

    // Seen in game 2026-12-26: Coal mined by excavators on demand, the stock flat at about 2400 for 24 months, used 30 to
    // 90 a month (the last 24 months from the game's history).
    private static readonly double[] s_coalUsed = [50, 36, 49, 59, 44, 53, 31, 45, 43, 50, 36, 52, 49, 53, 55, 46, 77, 42, 76, 64, 80, 52, 77, 54];

    private static readonly double[] s_coalStored = [2421, 2414, 2413, 2398, 2407, 2412, 2407, 2406, 2411, 2416, 2406, 2402, 2415, 2400, 2403, 2405, 2408, 2387, 2382, 2401, 2401, 2400, 2394, 2378];

    [Fact]
    public void ExcavatorsOnDemandKeepUpWhileTheStockHeld()
    {
        // Counted at what they dug lately (49.5), under the use (about 64 and growing): read as a shortage before.
        ChainMaker[] excavators = [new ChainMaker("Small excavator", ChainMakerState.Making, 49.5, observed: true)];

        VitalsRunOut runOut = ChainRules.Stock("Coal stock", "units", 2378, 2400, s_coalUsed, excavators, 1, 0, RunOutClock.At(3),
            storedMonths: s_coalStored);

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Contains("the stock held", runOut.Text);
    }

    // Diesel in normal-play (2026-12-27): crude by cargo ship, two refuels of the ship (137, 131) in the last months,
    // the stock flat at about 1,215 for 24 months; one distillation making 36.
    private static readonly double[] s_dieselUsed = [9, 26, 15, 25, 30, 26, 11, 19, 11, 25, 5, 10, 16, 6, 23, 37, 5, 30, 20, 29, 27, 16, 137, 131];
    private static readonly double[] s_dieselStored = [1222, 1239, 1229, 1216, 1221, 1221, 1216, 1212, 1208, 1221, 1235, 1230, 1220, 1215, 1217, 1217, 1219, 1229, 1214, 1217, 1204, 1220, 1223, 1214];

    [Fact]
    public void AStockThatHeldWithEveryMakerMakingIsNotShortFromABatchOfUse()
    {
        ChainMaker[] distillation = [new ChainMaker("Distillation (stage II)", ChainMakerState.Making, 36)];

        VitalsRunOut runOut = ChainRules.Stock("Diesel stock", "units", 1195, double.MaxValue, s_dieselUsed, distillation, 1, 0,
            RunOutClock.At(3), storedMonths: s_dieselStored);

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Contains("used 28.7; the stock held over 24 game months", runOut.Text);
    }

    [Fact]
    public void WithoutItsStockByMonthABatchOfUseStillLooksShort()
    {
        // What the rule said before (empty in ~19 min at 3x): kept so the held case above is the only change.
        ChainMaker[] distillation = [new ChainMaker("Distillation (stage II)", ChainMakerState.Making, 36)];

        VitalsRunOut runOut = ChainRules.Stock("Diesel stock", "units", 1195, double.MaxValue, s_dieselUsed, distillation, 1, 0,
            RunOutClock.At(3));

        Assert.Equal(VitalsLevel.Critical, runOut.Level);
    }

    [Theory]
    [InlineData(ChainMakerState.Starved)]
    [InlineData(ChainMakerState.Stopped)]
    public void AStockThatHeldIsJudgedInFullOnceAMakerStops(ChainMakerState state)
    {
        ChainMaker[] distillation = [new ChainMaker("Distillation (stage II)", state, 36)];

        VitalsRunOut runOut = ChainRules.Stock("Diesel stock", "units", 1195, double.MaxValue, s_dieselUsed, distillation, 1, 0,
            RunOutClock.At(3), storedMonths: s_dieselStored);

        Assert.Equal(VitalsLevel.Critical, runOut.Level);
        Assert.DoesNotContain("held", runOut.Text);
    }

    [Fact]
    public void AStockUnderItsLowestHasNotHeld()
    {
        Assert.False(ChainRules.Held(1100, s_dieselStored, [new ChainMaker("Distillation (stage II)", ChainMakerState.Making, 36)]));
        Assert.True(ChainRules.Held(1195, s_dieselStored, [new ChainMaker("Distillation (stage II)", ChainMakerState.Making, 36)]));
    }

    [Fact]
    public void ABatchTakenAtOnceIsNotAFall()
    {
        // Seen in game 2026-12-27, normal-play save at 3x: the cargo ship refuelled, Diesel fell to 1,063 under the
        // months' highest (lowest of them 1,189), and Fuel read "empty in ~15 min" again.
        double[] used = [26, 11, 19, 11, 25, 5, 10, 16, 6, 23, 37, 5, 30, 20, 29, 27, 16, 137, 131, 11, 23, 39, 21, 20];
        double[] stored = [1216, 1212, 1208, 1221, 1235, 1230, 1220, 1215, 1217, 1217, 1219, 1229, 1214, 1217, 1204, 1220, 1223, 1214, 1206, 1219, 1221, 1189, 1210, 1189];
        ChainMaker[] distillation = [new ChainMaker("Distillation (stage II)", ChainMakerState.Making, 36)];

        VitalsRunOut runOut = ChainRules.Stock("Diesel stock", "units", 1063, double.MaxValue, used, distillation, 1, 0,
            RunOutClock.At(3), storedMonths: stored);

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Contains("the stock held", runOut.Text);
        // A fall deeper than the largest month of use is not a batch.
        Assert.False(ChainRules.Held(1189 - 61 - 137 - 1, stored, distillation, used.Max()));
    }

    [Fact]
    public void ExcavatorsCountWhatTheyDugWhenTheStockFell()
    {
        // The same use, but the stock fell 20 a month: what they dug is all they can; the decline shows.
        double[] falling = Enumerable.Range(0, 24).Select(month => 2400.0 - 20 * month).ToArray();
        ChainMaker[] excavators = [new ChainMaker("Small excavator", ChainMakerState.Making, 49.5, observed: true)];

        VitalsRunOut runOut = ChainRules.Stock("Coal stock", "units", falling[^1], 2400, s_coalUsed, excavators, 1, 0, RunOutClock.At(3),
            storedMonths: falling);

        Assert.NotEqual(VitalsLevel.Ok, runOut.Level);
        Assert.DoesNotContain("on demand", runOut.Text);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void MaintenanceFollowsMechanicalPartsUpToIron(double speed)
    {
        // Seen in game 2026-12-26: the pool said "holds" while Mechanical Parts said "empty in ~74 min". Iron is used
        // faster than made (40.7 made, 31.8 to others); the Parts makers starve once it is gone, then the depots.
        var iron = new ChainInput("Iron", 503, 40.7, othersPerMonth: 31.8);
        var parts = new ChainInput("Mechanical Parts", 419, 36, othersPerMonth: 5.7, inputs: [new ChainUse(iron, 1)]);
        ChainMaker[] depots = [new ChainMaker("Maintenance depot", ChainMakerState.Making, 440, inputs: [new ChainUse(parts, 15.0 / 263)])];
        double[] used = Enumerable.Repeat(263.0, 24).ToArray();

        VitalsRunOut runOut = ChainRules.Stock("Maintenance I", "points", 2514, 2640, used, depots, 1, 6, RunOutClock.At(speed));

        Assert.NotNull(runOut.GameMonthsLeft);
        Assert.Contains("it starts at Iron", runOut.Text);
        Assert.Equal(speed == 1 ? VitalsLevel.Ok : VitalsLevel.Watch, runOut.Level);
    }

    [Fact]
    public void AStarvedMakerWhoseInputIsNotFollowedMakesNothing()
    {
        // Seen 2026-12-27: the depot's input turned off, nothing makes Mechanical Parts; it read "can make 220".
        ChainMaker[] depot = [new ChainMaker("Maintenance depot", ChainMakerState.Starved, 220)];

        VitalsRunOut runOut = ChainRules.Stock("Maintenance I stock", "units", 880, 1320, Enumerable.Repeat(0.0, 24).ToArray(), depot, 1, 6, RunOutClock.At(1));

        Assert.Contains("can make 0 a game month now", runOut.Text);
        Assert.Equal(VitalsLevel.Ok, runOut.Level);
    }

    [Fact]
    public void AStockNobodyUsesNowHolds()
    {
        Assert.True(ChainRules.NotUsedNow([12, 12, 12, 12, 0, 0, 0, 0, 0, 0]));
        Assert.False(ChainRules.NotUsedNow([0, 0, 0, 0, 0, 1]));
        Assert.False(ChainRules.NotUsedNow([0, 0, 0]));
    }

    [Theory]
    [InlineData(10, 10, 2, true)] // at capacity
    [InlineData(10, 9, 2, true)] // the next batch of 2 does not fit: the game stops it here
    [InlineData(10, 8, 2, false)] // room for one more batch
    [InlineData(0, 0, 2, false)] // no buffer
    public void AnOutputIsFullWhenTheNextBatchDoesNotFit(int capacity, int quantity, int perBatch, bool full)
    {
        Assert.Equal(full, OutputRules.IsFull(capacity, quantity, perBatch));
    }

    [Fact]
    public void TheWeakestInputSetsThePace()
    {
        // Electronics: Rubber 2 + Copper 12 → 12. 40 used, 800 held; Rubber 12 left, none coming: 72 more Electronics.
        var rubber = new ChainInput("Rubber", 12, 0);
        var copper = new ChainInput("Copper", 5000, 100);
        var maker = new ChainMaker("Assembly", ChainMakerState.Making, 60, inputs: [new ChainUse(rubber, 2.0 / 12), new ChainUse(copper, 1)]);

        VitalsRunOut runOut = ChainRules.Stock("Electronics", "units", 800, 800, Used(40), [maker], 1, 0, s_oneX);

        Assert.Equal((800 + 72) / 40.0, runOut.GameMonthsLeft!.Value, 0);
    }

    [Fact]
    public void MakersSharingAnInputShareItsStock()
    {
        var iron = new ChainInput("Iron", 300, 0);
        ChainMaker One() => new ChainMaker("Assembly", ChainMakerState.Making, 45, inputs: [new ChainUse(iron, 1)]);

        // Two assemblies on the same 300 Iron: 300 more parts in all, not 600.
        VitalsRunOut runOut = ChainRules.Stock("Parts", "units", 600, 600, Used(60), [One(), One()], 1, 0, s_oneX);

        Assert.Equal(15, runOut.GameMonthsLeft!.Value, 0);
    }

    [Fact]
    public void ARainFedFarmIsWatchAtMost()
    {
        // Irrigated 9 a month, rain-fed 9, eaten 12: rising with both, 300 / 3 = 100 game months without the rain-fed one.
        ChainMaker[] farms =
        [
            new ChainMaker("Irrigated farm", ChainMakerState.Making, 9),
            new ChainMaker("Rain-fed farm", ChainMakerState.Making, 9, uncertain: true),
        ];

        VitalsRunOut runOut = ChainRules.Stock("food", "months of food", 300, double.MaxValue, Used(12), farms, 6, 0, RunOutClock.At(3));

        Assert.Equal(VitalsLevel.Watch, runOut.Level);
        Assert.Contains("rain-fed", runOut.Text);
    }

    [Fact]
    public void HarmDelayAndLeadTimeMoveTheLevel()
    {
        // Empty in 25 game months at 1x: Critical (under 30); 6 months of harm delay makes it 31: Watch.
        ChainMaker stopped = new ChainMaker("Depot", ChainMakerState.Stopped, 100);

        VitalsRunOut empty = ChainRules.Stock("Maintenance", "units", 25 * 60, 2000, Used(60), [stopped], 0, 0, s_oneX);
        VitalsRunOut held = ChainRules.Stock("Maintenance", "units", 25 * 60, 2000, Used(60), [stopped], 0, 6, s_oneX);

        Assert.Equal(VitalsLevel.Critical, empty.Level);
        Assert.Equal(VitalsLevel.Watch, held.Level);
        Assert.Equal(empty.RealMinutesLeft, held.RealMinutesLeft);
    }

    [Fact]
    public void UseGrowsOnlyWhenTheGrowthIsClear()
    {
        double[] steps = Enumerable.Range(0, 24).Select(month => month % 3 == 0 ? 45.0 : 0).ToArray();
        double[] growing = Enumerable.Range(0, 24).Select(month => 80.0 + month).ToArray();

        Assert.Equal(0, ChainRules.Use(steps).Growth);
        Assert.Equal(1, ChainRules.Use(growing).Growth, 6);
        Assert.Equal(Enumerable.Range(18, 6).Average(month => 80.0 + month), ChainRules.Use(growing).Used, 6);
    }

    [Fact]
    public void MemoryShowsWorseAtOnceAndBetterAfterTheHold()
    {
        var memory = new LevelMemory();

        Assert.Equal(VitalsLevel.Critical, memory.Hold("food", VitalsLevel.Critical, 100, 6));
        Assert.Equal(VitalsLevel.Critical, memory.Hold("food", VitalsLevel.Ok, 101, 6));
        Assert.Equal(VitalsLevel.Critical, memory.Hold("food", VitalsLevel.Watch, 200, 6));
        Assert.Equal(VitalsLevel.Watch, memory.Hold("food", VitalsLevel.Ok, 281, 6));
        Assert.Equal(VitalsLevel.Critical, memory.Hold("food", VitalsLevel.Critical, 282, 6));
    }

    [Fact]
    public void MemoryGivesTheSameAnswerTwiceAndForgetsOnALoad()
    {
        var memory = new LevelMemory();
        memory.Hold("fuel", VitalsLevel.Critical, 100, 1);

        Assert.Equal(VitalsLevel.Critical, memory.Hold("fuel", VitalsLevel.Ok, 110, 1));
        Assert.Equal(VitalsLevel.Critical, memory.Hold("fuel", VitalsLevel.Ok, 110, 1));
        Assert.Equal(VitalsLevel.Ok, memory.Hold("fuel", VitalsLevel.Ok, 50, 1));
    }
}

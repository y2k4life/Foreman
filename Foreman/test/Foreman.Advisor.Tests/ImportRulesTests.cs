namespace Foreman.Advisor.Tests;

/// <summary>check_imports: what holds a cargo ship's deliveries back, and whether island storage lasts.</summary>
public class ImportRulesTests
{
    // Crude oil (2026-12-30): Oil rig II with 8,500 / 10,000 in stock, island storage 800. It printed "limited by the
    // mines / oil rigs" and "STORAGE TOO SMALL ... add about 800".
    private static ImportSupply Crude(double mineStock) => new()
    {
        Used = 40,
        Stored = 600,
        IslandCapacity = 800,
        MineRate = 30,
        MineStock = mineStock,
        Hold = 1200,
        RoundTrip = 10,
    };

    [Fact]
    public void ARigHoldingALoadDoesNotSetThePace()
    {
        ImportPlan plan = ImportRules.Plan(Crude(mineStock: 8500), ships: 1);

        Assert.Equal(ImportLimit.Use, plan.Limit);
        Assert.Equal(40, plan.Average);
        Assert.Equal(30, plan.Gap); // a load of 1,200 at 40/min
        Assert.Equal(400, plan.Needed); // 40/min over the 10 min round trip
        Assert.False(plan.StorageTooSmall);
    }

    [Fact]
    public void ARigMakingLessThanUseWarnsWhenItWillSetThePace()
    {
        ImportPlan plan = ImportRules.Plan(Crude(mineStock: 8500), ships: 1);

        Assert.Equal(10, plan.MineStockFalls); // ships take 40/min, the rig makes 30
        Assert.Equal(730, plan.MinesLimitIn); // (8,500 - 1,200) / 10
    }

    [Fact]
    public void ARigUnderALoadSetsThePace()
    {
        ImportPlan plan = ImportRules.Plan(Crude(mineStock: 500), ships: 1);

        Assert.Equal(ImportLimit.Mines, plan.Limit);
        Assert.Equal(30, plan.Average);
        Assert.Equal(40, plan.Gap); // 1,200 / 30
        Assert.Equal(1600, plan.Needed);
        Assert.True(plan.StorageTooSmall);
    }

    [Fact]
    public void TooFewShipsAreTheLimitWithAFullRig()
    {
        ImportSupply supply = new() { Used = 200, Stored = 600, IslandCapacity = 5000, MineRate = 300, MineStock = 9000, Hold = 1200, RoundTrip = 10 };

        ImportPlan plan = ImportRules.Plan(supply, ships: 1);

        Assert.Equal(ImportLimit.Ships, plan.Limit);
        Assert.Equal(120, plan.Average);
        Assert.Null(plan.MinesLimitIn);
    }

    [Fact]
    public void NothingUsedMeansNoTrips()
    {
        // Crude oil (2027-01-01): 0/min used last month, Oil rig II 5,360 / 10,000, hold 1,600; it said "no ship hold".
        ImportSupply supply = new() { Used = 0, Stored = 874, IslandCapacity = 800, MineRate = 60, MineStock = 5360, Hold = 1600, RoundTrip = 6.66 };

        Assert.Equal(ImportLimit.NothingUsed, ImportRules.Plan(supply, ships: 1).Limit);
    }

    [Fact]
    public void StorageTooSmallWhenTheRoundTripOutlastsIt()
    {
        ImportSupply supply = new() { Used = 100, Stored = 600, IslandCapacity = 800, MineRate = 300, MineStock = 9000, Hold = 1200, RoundTrip = 10 };

        ImportPlan plan = ImportRules.Plan(supply, ships: 1);

        Assert.Equal(1000, plan.Needed);
        Assert.True(plan.StorageTooSmall);
    }
}

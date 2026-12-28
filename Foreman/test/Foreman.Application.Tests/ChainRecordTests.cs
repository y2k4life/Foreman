using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

public class ChainRecordTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ARecordGivesTheRuleTheSameAgain(double speed)
    {
        // The Maintenance I chain seen in game 2026-12-26: depots <- Mechanical Parts <- Iron, Electronics beside.
        var iron = new ChainInput("Iron", 503, 40.7, othersPerMonth: 31.8);
        var parts = new ChainInput("Mechanical Parts", 419, 36, othersPerMonth: 5.7, inputs: [new ChainUse(iron, 1)]);
        var electronics = new ChainInput("Electronics", 466, 36);
        ChainMaker[] depots =
        [
            new ChainMaker("Maintenance depot", ChainMakerState.Making, 440, inputs: [new ChainUse(parts, 15.0 / 263), new ChainUse(electronics, 6.0 / 220)]),
            new ChainMaker("Maintenance depot", ChainMakerState.Stopped, 440, inputs: [new ChainUse(parts, 15.0 / 263)]),
        ];
        double[] used = Enumerable.Repeat(263.0, 24).ToArray();
        RunOutClock clock = RunOutClock.At(speed);
        VitalsRunOut direct = ChainRules.Stock("Maintenance I stock", "units", 2514, 2640, used, depots, 1, 6, clock);

        VitalsStockInputs record = ChainRecord.Of("maintenance.T1", "Maintenance I stock", "units", 2514, 2640, used, depots, 1, 6,
            VitalsLevel.Critical, null, direct);
        VitalsRunOut again = ChainRecord.Judge(record, clock);

        Assert.Equal(3, record.Inputs.Count);
        Assert.Equal(direct.Level, again.Level);
        Assert.Equal(direct.GameMonthsLeft, again.GameMonthsLeft);
        Assert.Equal(direct.Text, again.Text);
        Assert.Equal(direct.Level, record.Level);
    }

    [Fact]
    public void UnlimitedCapacityIsLeftOutAndComesBack()
    {
        ChainMaker[] excavators = [new ChainMaker("Small excavator", ChainMakerState.Starved, 49.5, observed: true)];
        double[] used = [50, 36, 49, 59, 44, 53];
        VitalsRunOut direct = ChainRules.Stock("Coal stock", "units", 2378, double.MaxValue, used, excavators, 1, 0, RunOutClock.At(1), storedMonths: [2421, 2414, 2413, 2398, 2407, 2412]);

        VitalsStockInputs record = ChainRecord.Of("supply.Coal", "Coal stock", "units", 2378, double.MaxValue, used, excavators, 1, 0,
            VitalsLevel.Critical, [2421, 2414, 2413, 2398, 2407, 2412], direct);

        Assert.Null(record.Capacity);
        Assert.Equal("starved", record.Makers[0].State);
        Assert.True(record.Makers[0].Observed);
        Assert.Equal(direct.Text, ChainRecord.Judge(record, RunOutClock.At(1)).Text);
    }

    [Fact]
    public void AnInputIdTheRecordLacksIsLeftOut()
    {
        var record = new VitalsStockInputs
        {
            Measure = "stock", Unit = "units", Stored = 100, UsedMonths = [10],
            Makers = [new VitalsMakerInputs { Name = "Maker", State = "making", PerMonth = 5, Uses = [new VitalsInputUse { Input = 7, PerUnit = 1 }] }],
        };

        Assert.Empty(ChainRecord.Makers(record)[0].Inputs);
    }
}

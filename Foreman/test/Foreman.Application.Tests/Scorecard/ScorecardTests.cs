using Xunit.Abstractions;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// The vitals scorecard (step 1 of the private <c>vitals-design.md</c>): the simulator records like the game, the
/// synthetic cases have the answers they were built for, and every method is scored on every case at 1x and 3x.
/// The scores are written to <c>artifacts/scorecard.md</c>; they are measured here, not asserted, until a method is
/// chosen.
/// </summary>
public sealed class ScorecardTests
{
    private static readonly IReadOnlyList<IStockMethod> s_methods = [new TodayMethod()];

    private readonly ITestOutputHelper _output;

    public ScorecardTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static StockCase Case(string name) => SyntheticCases.All.Single(c => c.Name == name);

    [Fact]
    public void MonthsAreRecordedAsTheGameDoes()
    {
        // Made summed, used summed, the stock as the month's highest.
        StockRecords records = StockSimulator.Run(Case("Fuel: steady decline"));

        Assert.Equal(20, records.MonthMade[0], 6);
        Assert.Equal(25, records.MonthUsed[0], 6);
        Assert.Equal(420 - 5.0 / 30, records.MonthStored[0], 6);
        Assert.Equal(420 - 31 * 5.0 / 30, records.MonthStored[1], 6);
    }

    [Fact]
    public void SteadyDeclineRunsOutAtEightyFourMonths()
    {
        // 420 stored, 5 a month short: empty in the 84th month.
        StockRecords records = StockSimulator.Run(Case("Fuel: steady decline"));

        Assert.InRange(records.HarmDay!.Value, 84 * 30 - 2, 84 * 30 + 1);
    }

    [Fact]
    public void MaintenanceHarmComesSixMonthsAfterThePoolIsEmpty()
    {
        StockRecords records = StockSimulator.Run(Case("Maintenance: use growing"));

        Assert.Equal(records.EmptyDay!.Value + 6 * 30, records.HarmDay);
    }

    [Theory]
    [InlineData("Food: harvests keep up")]
    [InlineData("Food: two farms, near balance")]
    [InlineData("Fuel: refuel steps, keeps up")]
    [InlineData("Maintenance: depots wait on a full pool")]
    public void KeepUpCasesNeverRunOut(string name)
    {
        Assert.Null(StockSimulator.Run(Case(name)).HarmDay);
    }

    [Theory]
    [InlineData("Food: harvests slowly losing")]
    [InlineData("Fuel: distiller stops at month 40")]
    public void LosingCasesRunOutAfterTheWarmUp(string name)
    {
        StockRecords records = StockSimulator.Run(Case(name));

        Assert.True(records.HarmDay > 24 * 30, $"harm on day {records.HarmDay}");
    }

    [Fact]
    public void ViewSeesOnlyFinishedPeriods()
    {
        StockRecords records = StockSimulator.Run(Case("Fuel: steady decline"));

        StockView midMonth = StockView.At(records, 30 * 30 + 14);
        StockView monthEnd = StockView.At(records, 30 * 30 + 29);

        Assert.Equal(24, midMonth.MonthMade.Count);
        Assert.Equal(records.MonthMade[29], midMonth.MonthMade[^1]);
        Assert.Equal(records.MonthMade[30], monthEnd.MonthMade[^1]);
        Assert.Equal(120, midMonth.DayStock.Count);
        Assert.Equal(records.DayStock[30 * 30 + 13], midMonth.DayStock[^1]);
    }

    [Fact]
    public void WritesTheScorecard()
    {
        var scores = new List<CaseScore>();
        foreach (StockCase stockCase in SyntheticCases.All)
        {
            StockRecords records = StockSimulator.Run(stockCase);
            foreach (double speed in SyntheticCases.Speeds)
            {
                scores.AddRange(s_methods.Select(method => Scorer.Score(records, method, speed)));
            }
        }

        string markdown = ScorecardReport.ToMarkdown(scores);
        string path = ScorecardReport.Write(markdown);
        _output.WriteLine(path);
        _output.WriteLine(markdown);

        Assert.Equal(SyntheticCases.All.Count * SyntheticCases.Speeds.Count * s_methods.Count, scores.Count);
        Assert.All(scores, score => Assert.True(score.Readings > 0, score.Case));
    }
}

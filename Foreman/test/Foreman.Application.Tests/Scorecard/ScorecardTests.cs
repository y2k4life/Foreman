using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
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
    private static readonly IReadOnlyList<IStockMethod> s_methods =
    [
        new TodayMethod(),
        new HysteresisMethod(new TodayMethod()),
        new ChainMethod(),
        new HysteresisMethod(new ChainMethod()),
    ];

    /// <summary>The methods that work from the history alone: the saves hold no maker states.</summary>
    private static readonly IReadOnlyList<IStockMethod> s_historyMethods = [new TodayMethod(), new HysteresisMethod(new TodayMethod())];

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
    [InlineData("Parts: backlog, Iron in stock")]
    [InlineData("Food: rain-fed farm beside an irrigated one")]
    [InlineData("Electronics: use grows slowly, makers ahead")]
    public void KeepUpCasesNeverRunOut(string name)
    {
        Assert.Null(StockSimulator.Run(Case(name)).HarmDay);
    }

    [Fact]
    public void BacklogMakersWaitForRoom()
    {
        StockRecords records = StockSimulator.Run(Case("Parts: backlog, Iron in stock"));

        Assert.Contains(records.DayChain!, day => day[0].State == MakerState.WaitingForRoom);
        Assert.DoesNotContain(records.DayChain!, day => day[0].State == MakerState.Starved);
    }

    [Fact]
    public void IronNotDeliveredStarvesTheMakersWithIronInStock()
    {
        StockRecords records = StockSimulator.Run(Case("Parts: starved, Iron in stock"));
        MakerNow after = records.DayChain![60 * 30 + 1][0];

        Assert.Equal(MakerState.Starved, after.State);
        Assert.True(after.Inputs[0].Stock > 1000);
        Assert.NotNull(records.HarmDay);
    }

    [Fact]
    public void RubberRunsOutBeforeCopper()
    {
        StockRecords records = StockSimulator.Run(Case("Electronics: two inputs, Rubber runs out"));
        MakerNow atHarm = records.DayChain![records.HarmDay!.Value - 1][0];

        Assert.True(atHarm.Inputs.Single(input => input.Name == "Rubber").Stock < 1);
        Assert.True(atHarm.Inputs.Single(input => input.Name == "Copper").Stock > 100);
    }

    [Fact]
    public void PausedMarketsHarmAMonthLaterWithTheStockFull()
    {
        StockRecords records = StockSimulator.Run(Case("Food: stocked, markets paused"));

        Assert.Equal(60 * 30 + 30, records.HarmDay);
        Assert.True(records.DayStock[60 * 30] > 3000);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ChainKeepsABacklogOk(double speed)
    {
        CaseScore score = Scorer.Score(StockSimulator.Run(Case("Parts: backlog, Iron in stock")), new ChainMethod(), speed);

        Assert.Equal(0, score.CriticalReadings);
        Assert.Equal(0, score.Changes);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ChainDoesNotStretchGrowthPastWhatItSaw(double speed)
    {
        // The makers stay ahead of a use that grew for a while: never Watch or Critical, at any speed.
        StockRecords records = StockSimulator.Run(Case("Electronics: use grows slowly, makers ahead"));
        var method = new ChainMethod();

        List<int> warned = Enumerable.Range(24 * 30, records.DayStock.Length - 24 * 30)
            .Where(day => method.Judge(StockView.At(records, day), RunOutClock.At(speed)) != VitalsLevel.Ok)
            .ToList();

        Assert.True(warned.Count == 0, $"warned on {warned.Count} days, first at month {(warned.Count > 0 ? warned[0] / 30 : 0)}");
    }

    [Fact]
    public void ChainSeesStarvedMakersAtOnce()
    {
        // 600 parts at 60 a month: 10 game months, 10 minutes at 1x, so Critical the day the Iron stops arriving.
        StockRecords records = StockSimulator.Run(Case("Parts: starved, Iron in stock"));

        Assert.Equal(VitalsLevel.Critical, new ChainMethod().Judge(StockView.At(records, 60 * 30 + 1), RunOutClock.At(1)));
        Assert.Equal(VitalsLevel.Ok, new ChainMethod().Judge(StockView.At(records, 60 * 30 - 1), RunOutClock.At(1)));
    }

    [Fact]
    public void ChainWarnsInFullWhenTheFoodReliesOnARainFedFarm()
    {
        // Agreed 2026-12-26: uncertain is not ignored. The irrigated farm alone (9.2 a month) does not feed the 12.4
        // eaten: without the rain, the food runs out, so at 3x the level is what it would be without the rain-fed farm
        // (Critical while that is under the red line), and every such Critical is right, not a false alarm.
        CaseScore score = Scorer.Score(StockSimulator.Run(Case("Food: rain-fed farm beside an irrigated one")), new ChainMethod(), 3);

        Assert.True(score.CriticalReadings > 0);
        Assert.Equal(0, score.FalseCriticalReadings);
    }

    [Fact]
    public void ChainFollowsTheShortageUpToIron()
    {
        // One judgment per chain (2026-12-26): the pool's run-out follows Mechanical Parts up to Iron. Before, it saw
        // the Parts makers at full rate (OK for 15 minutes), then nothing once they starved (202 false Criticals).
        CaseScore score = Scorer.Score(StockSimulator.Run(Case("Maintenance: Iron short upstream")), new ChainMethod(), 1);

        Assert.Equal(0, score.FalseCriticalReadings);
        Assert.True(score.SteadyWarningMinutes >= 60, $"steady warning {score.SteadyWarningMinutes} min before harm");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void ChainHoldsWhileALargePartsStockCoversTheIron(double speed)
    {
        CaseScore score = Scorer.Score(StockSimulator.Run(Case("Maintenance: Iron short, large Parts stock")), new ChainMethod(), speed);

        Assert.Equal(0, score.CriticalReadings);
        Assert.Equal(0, score.Changes);
    }

    [Fact]
    public void ChainIsCriticalWhenThePeopleCannotReachTheFood()
    {
        StockRecords records = StockSimulator.Run(Case("Food: stocked, markets paused"));

        Assert.Equal(VitalsLevel.Critical, new ChainMethod().Judge(StockView.At(records, 60 * 30), RunOutClock.At(1)));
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

    /// <summary>A capture of <paramref name="months"/> months: stored 100 a month, 10 made and used, until
    /// <paramref name="emptyFrom"/>, then empty; days kept for the last <paramref name="days"/> days.</summary>
    private static SavedStock Stock(string kind, int months, int? emptyFrom = null, int days = 0, double peopleDays = 0)
    {
        double Stored(int month) => emptyFrom is int empty && month >= empty ? 0 : 100;
        return new SavedStock
        {
            Product = "Product_Test",
            Kind = kind,
            PeopleDaysPerUnit = peopleDays,
            Capacity = kind == "maintenance" ? 200 : 0,
            Months = new SavedSeries
            {
                Made = Enumerable.Repeat(10.0, months).ToList(),
                Used = Enumerable.Repeat(10.0, months).ToList(),
                Stored = Enumerable.Range(0, months).Select(Stored).ToList(),
            },
            Days = new SavedSeries
            {
                Made = Enumerable.Repeat(0.5, days).ToList(),
                Used = Enumerable.Repeat(0.25, days).ToList(),
                Stored = Enumerable.Range(0, days).Select(day => 50.0 + day).ToList(),
            },
        };
    }

    private static SavedCapture Capture(int day, params SavedStock[] stocks) =>
        new() { Name = "test", Now = new SavedDate { Year = 1, Month = 1, Day = day }, Stocks = [.. stocks] };

    [Fact]
    public void SavedDaysEndTheDayBeforeNow()
    {
        // 30 finished months and 10 days of the month in progress; the game kept the last 120 days.
        SavedCase saved = SavedCases.Build(Capture(11), Stock("fuel", 30, days: 120));
        StockRecords records = saved.Records;

        Assert.Equal(30 * 30 + 10, records.Days);
        Assert.Equal(50 + 119, records.DayStock[^1]);
        Assert.Equal(50, records.DayStock[records.Days - 120]);
        // Before the kept days: a 30th of the month, the stock as the month's highest.
        Assert.Equal(100, records.DayStock[records.Days - 121]);
        Assert.Equal(10.0 / 30, records.DayMade[0], 6);
        Assert.Equal(0.5, records.DayMade[^1]);
        Assert.Equal(10, records.MonthMade[^1]);
        Assert.Equal(120, saved.DailyReads.Count);
        Assert.Equal(records.Days - 1, saved.DailyReads[^1]);
    }

    [Fact]
    public void SavedDaysWithOnlyTheStockKeepTheMonthsMadeAndUsed()
    {
        // Products keep made and used month by month only: their days stay a 30th of the month.
        SavedStock stock = Stock("fuel", 30, days: 120);
        stock.Days.Made.Clear();
        stock.Days.Used.Clear();

        StockRecords records = SavedCases.Build(Capture(1), stock).Records;

        Assert.Equal(10.0 / 30, records.DayMade[^1], 6);
        Assert.Equal(10.0 / 30, records.DayUsed[^1], 6);
        Assert.Equal(50 + 119, records.DayStock[^1]);
    }

    [Fact]
    public void SavedMonthsAreReadAtEachMonthEndAfterTheWarmUp()
    {
        SavedCase saved = SavedCases.Build(Capture(1), Stock("fuel", 40));

        Assert.Equal(40 - 24, saved.MonthlyReads.Count);
        Assert.Equal(24 * 30 + 29, saved.MonthlyReads[0]);
        Assert.Equal(39 * 30 + 29, saved.MonthlyReads[^1]);
        Assert.Empty(saved.DailyReads);
    }

    [Fact]
    public void SavedHarmIsTheFirstEmptyMonthPlusTheKindsDelay()
    {
        StockRecords food = SavedCases.Build(Capture(1), Stock("food", 40, emptyFrom: 27)).Records;
        StockRecords maintenance = SavedCases.Build(Capture(1), Stock("maintenance", 40, emptyFrom: 27)).Records;
        StockRecords fine = SavedCases.Build(Capture(1), Stock("fuel", 40)).Records;

        Assert.Equal(27 * 30, food.HarmDay);
        Assert.Equal(27 * 30 + 6 * 30, maintenance.HarmDay);
        Assert.Null(fine.HarmDay);
    }

    [Fact]
    public void SavedFoodNotEatenWithFoodInStorageIsHarm()
    {
        // Found 2026-12-22 in late-paused: the markets paused, nothing eaten for months while food sat in storage.
        SavedStock food = Stock("food", 40, peopleDays: 1);
        var used = food.Months.Used.ToList();
        for (int month = 30; month < 40; month++)
        {
            used[month] = 0;
        }

        var unfed = new SavedStock
        {
            Product = food.Product, Kind = food.Kind, PeopleDaysPerUnit = 1, Capacity = 0, Days = food.Days,
            Months = new SavedSeries { Made = food.Months.Made, Used = used, Stored = food.Months.Stored },
        };

        Assert.Equal(30 * 30, SavedCases.Build(Capture(1), unfed, feedsEveryone: true).Records.HarmDay);
        // One food among others not eaten: people may eat the others; not harm.
        Assert.Null(SavedCases.Build(Capture(1), unfed).Records.HarmDay);
    }

    [Fact]
    public void SavedEmptinessBeforeTheWarmUpIsNotHarm()
    {
        // Empty in month 10, refilled after: only empties after 24 months of history count.
        SavedStock stock = Stock("fuel", 40);
        stock.Months.Stored[10] = 0;

        Assert.Null(SavedCases.Build(Capture(1), stock).Records.HarmDay);
    }

    [Fact]
    public void AllFoodIsSummedInPeopleDaysFromTheNewestEnd()
    {
        SavedStock longer = Stock("food", 40, peopleDays: 2);
        SavedStock shorter = Stock("food", 30, peopleDays: 3);

        SavedStock all = SavedCases.AllFood([longer, shorter]);

        Assert.Equal(40, all.Months.Made.Count);
        Assert.Equal(10 * 2, all.Months.Made[0]);
        Assert.Equal(10 * 2 + 10 * 3, all.Months.Made[^1]);
        Assert.Equal(100 * 2 + 100 * 3, all.Months.Stored[^1]);
        Assert.Equal(3, SavedCases.From(Capture(1, longer, shorter)).Count);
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

        var saves = new List<CaseScore>();
        foreach (SavedCapture capture in SavedCapture.All())
        {
            foreach (SavedCase saved in SavedCases.From(capture))
            {
                string name = $"{capture.Name}: {saved.Records.Case.Name}";
                foreach (double speed in SyntheticCases.Speeds)
                {
                    foreach (IStockMethod method in s_historyMethods)
                    {
                        saves.Add(Scorer.Score(saved.Records, method, speed, saved.MonthlyReads, $"{name} (months)"));
                        if (saved.DailyReads.Count > 0)
                        {
                            saves.Add(Scorer.Score(saved.Records, method, speed, saved.DailyReads, $"{name} (days)"));
                        }
                    }
                }
            }
        }

        var recorded = new List<CaseScore>();
        var flows = new List<string>();
        foreach (SavedRecording recording in SavedRecording.All())
        {
            flows.AddRange(recording.Flows().Select(flow => $"{recording.Name}: {flow.Key} (shown Critical on {flow.CriticalDays} days)"));
            foreach (RecordedStock stock in recording.Stocks())
            {
                foreach (IStockMethod method in RecordedMethods(stock))
                {
                    recorded.Add(Scorer.Score(stock.Records, method, recording.Speed));
                }
            }
        }

        string markdown = ScorecardReport.ToMarkdown(scores, saves, recorded, flows);
        string path = ScorecardReport.Write(markdown);
        _output.WriteLine(path);
        _output.WriteLine(markdown);

        Assert.Equal(SyntheticCases.All.Count * SyntheticCases.Speeds.Count * s_methods.Count, scores.Count);
        Assert.All(scores, score => Assert.True(score.Readings > 0, score.Case));
    }

    /// <summary>The methods a recording is scored with: the rule again, with its hold, and what the game showed.</summary>
    private static IReadOnlyList<IStockMethod> RecordedMethods(RecordedStock stock) =>
        [new RecordedChainMethod(stock), new HysteresisMethod(new RecordedChainMethod(stock)), new ShownInGameMethod(stock)];

    [Fact]
    public void ARecordingIsScoredByTheRuleAgainAndAsShown()
    {
        // Three game days: Maintenance I falls to empty with both depots stopped; the game showed Critical throughout.
        static VitalsInputsResponse Day(int day, double stored) => new()
        {
            GameDay = day,
            Speed = 3,
            Stocks =
            [
                new VitalsStockInputs
                {
                    Key = "maintenance.T1", Measure = "Maintenance I stock", Unit = "units", Stored = stored, Capacity = 2640,
                    UsedMonths = day == 0 ? Enumerable.Repeat(263.0, 24).ToList() : [], LeadMonths = 1, HarmAfterMonths = 0,
                    MaxLevel = VitalsLevel.Critical, Shown = VitalsLevel.Critical,
                    Makers = [new VitalsMakerInputs { Name = "Maintenance depot", State = "stopped", PerMonth = 440 }],
                },
            ],
        };

        var recording = new SavedRecording { Name = "test", Days = [Day(0, 400), Day(1, 200), Day(2, 0)] };
        using var file = new MemoryStream();
        using (var zip = new System.IO.Compression.GZipStream(file, System.IO.Compression.CompressionMode.Compress, leaveOpen: true))
        {
            System.Text.Json.JsonSerializer.Serialize(zip, recording, new System.Text.Json.JsonSerializerOptions
            {
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase) },
            });
        }

        file.Position = 0;
        SavedRecording read = SavedRecording.Parse("test", file);
        RecordedStock stock = Assert.Single(read.Stocks());
        (StockRecords records, IReadOnlyList<VitalsStockInputs?> inputs) = (stock.Records, stock.Inputs);

        // The months left out on later days are carried forward.
        Assert.Equal(24, inputs[2]!.UsedMonths.Count);
        Assert.Equal(3, read.Speed);
        Assert.Equal(2, records.HarmDay);
        Assert.Equal(VitalsLevel.Critical, new RecordedChainMethod(stock).Judge(StockView.At(records, 1), RunOutClock.At(3)));
        CaseScore shown = Scorer.Score(records, new ShownInGameMethod(stock), read.Speed);
        Assert.Equal(2, shown.Readings);
        Assert.Equal(2, shown.CriticalReadings);
    }

    [Fact]
    public void HysteresisShowsWorseAtOnceAndBetterAfterTheLeadTime()
    {
        // Food: a lead of 6 game months (180 days). Critical on day 1, OK from day 2.
        var method = new HysteresisMethod(new ScriptedMethod(day => day == 1 ? VitalsLevel.Critical : VitalsLevel.Ok));
        StockRecords records = StockSimulator.Run(Case("Food: harvests keep up"));
        VitalsLevel At(int day) => method.Judge(StockView.At(records, day), RunOutClock.At(1));


        Assert.Equal(VitalsLevel.Ok, At(0));
        Assert.Equal(VitalsLevel.Critical, At(1));
        Assert.Equal(VitalsLevel.Critical, At(2));
        Assert.Equal(VitalsLevel.Critical, At(181));
        Assert.Equal(VitalsLevel.Ok, At(182));
    }

    private sealed class ScriptedMethod(Func<int, VitalsLevel> levels) : IStockMethod
    {
        public string Name => "Scripted";

        public VitalsLevel Judge(StockView view, RunOutClock clock) => levels(view.Day);
    }
}

using Foreman.Application.Domain.Vitals;
using Foreman.Application.Trends;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>
/// The vitals run-out rule (alerts plan, step 2): trend → game months left → ÷ speed = real minutes; watch under 60,
/// critical under 30, no worse than the row's cap; checking after a change, batches, too recent.
/// </summary>
public sealed class RunOutRulesTests
{
    private const double Tolerance = 1e-6;

    private static double[] Months(int count, Func<int, double> value) =>
        Enumerable.Range(1, count).Select(value).ToArray();

    /// <summary>3,000 stored, made 100 and used 150 a month: 60 game months, at any speed.</summary>
    private static VitalsRunOut SixtyMonths(double speed) =>
        RunOutRules.Stock("Diesel stock", "units", 3000, Trend.OfFlows(Months(24, _ => 100), Months(24, _ => 150), null), RunOutClock.At(speed));

    [Fact]
    public void SameStockFollowsTheSpeed()
    {
        // 60 game months: 60 real minutes at 1x (not under 60: ok), 30 at 2x (watch), 20 at 3x (critical).
        VitalsRunOut at1 = SixtyMonths(1);
        VitalsRunOut at2 = SixtyMonths(2);
        VitalsRunOut at3 = SixtyMonths(3);

        Assert.Equal(60, at1.GameMonthsLeft!.Value, Tolerance);
        Assert.Equal(60, at1.RealMinutesLeft!.Value, Tolerance);
        Assert.Equal(VitalsLevel.Ok, at1.Level);
        Assert.Equal(30, at2.RealMinutesLeft!.Value, Tolerance);
        Assert.Equal(VitalsLevel.Watch, at2.Level);
        Assert.Equal(20, at3.RealMinutesLeft!.Value, Tolerance);
        Assert.Equal(VitalsLevel.Critical, at3.Level);
        Assert.Equal("trend", at3.State);
    }

    [Fact]
    public void MeasuredSpeedBelowTheChosenOneGivesMoreMinutes()
    {
        // Chosen 3x, but the game only manages 2x: 60 game months are 30 real minutes, not 20.
        Assert.Equal(20, RunOutClock.At(3).RealMinutes(60), Tolerance);
        Assert.Equal(30, RunOutClock.At(2).RealMinutes(60), Tolerance);
        Assert.Equal(VitalsLevel.Watch, SixtyMonths(2).Level);
    }

    [Fact]
    public void UseClimbingOverFlatMakingTurnsRed()
    {
        // Made 100, use climbing 5 a month: about 18 game months for 3,000. At 1x that is red.
        Trend? trend = Trend.OfFlows(Months(24, _ => 100), Months(24, k => 100 + 5 * k), null);
        VitalsRunOut runOut = RunOutRules.Stock("Maintenance I stock", "units", 3000, trend, RunOutClock.At(1));

        Assert.Equal(VitalsLevel.Critical, runOut.Level);
        Assert.Equal(18.14, runOut.GameMonthsLeft!.Value, 0.01);
        Assert.True(runOut.Significant);
        Assert.Contains("getting worse", runOut.Text);
    }

    [Fact]
    public void StockThatKeepsUpHolds()
    {
        Trend? trend = Trend.OfFlows(Months(24, _ => 150), Months(24, _ => 100), null);
        VitalsRunOut runOut = RunOutRules.Stock("Diesel stock", "units", 3000, trend, RunOutClock.At(3));

        Assert.Equal("holds", runOut.State);
        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Null(runOut.RealMinutesLeft);
    }

    [Fact]
    public void CapStopsAtWatch()
    {
        // Housing room falling 20 a month with 100 left: 5 game months, red at 1x, but housing stops at watch.
        Trend? trend = Trend.Of(Months(24, k => 580 - 20 * k));
        VitalsRunOut runOut = RunOutRules.Level("housing room", "people", 100, 0, "0 free", trend, RunOutClock.At(1), VitalsLevel.Watch);

        Assert.Equal(5, runOut.GameMonthsLeft!.Value, Tolerance);
        Assert.Equal(VitalsLevel.Watch, runOut.Level);
        Assert.Contains("no more than watch", runOut.Text);
    }

    [Fact]
    public void NewGameBuildOutStopsAtWatch()
    {
        // A new game (0.9.4): population flat at 90, workers needed 12 → 34 in 9 months while building, 56 spare now.
        // The trend reaches 0 spare in under 30 real minutes at 1x, but it falls only because the player builds:
        // spare workers stop at watch; missing or withheld workers now still make the row critical.
        double[] spare = { 78, 77, 71, 68, 68, 61, 56, 56, 56 };
        Trend? trend = Trend.Of(spare);
        VitalsRunOut uncapped = RunOutRules.Level("spare workers", "people", 56, 0, "0 spare", trend, RunOutClock.At(1));
        VitalsRunOut runOut = RunOutRules.Level("spare workers", "people", 56, 0, "0 spare", trend, RunOutClock.At(1), VitalsLevel.Watch);

        Assert.Equal(VitalsLevel.Critical, uncapped.Level);
        Assert.Equal(VitalsLevel.Watch, runOut.Level);
        Assert.Equal(uncapped.RealMinutesLeft, runOut.RealMinutesLeft);
        Assert.Contains("no more than watch", runOut.Text);
    }

    [Fact]
    public void FallingLevelReachesItsLine()
    {
        // Power headroom 900 kW falling 20 kW a month: 45 game months, 45 real minutes at 1x: watch.
        Trend? trend = Trend.Of(Months(24, k => 1380 - 20 * k));
        VitalsRunOut runOut = RunOutRules.Level("power headroom on paper", "kW", 900, 0, "0 kW", trend, RunOutClock.At(1));

        Assert.Equal(45, runOut.RealMinutesLeft!.Value, Tolerance);
        Assert.Equal(VitalsLevel.Watch, runOut.Level);
        Assert.Equal(-20, runOut.ChangePerMonth, Tolerance);
        Assert.Contains("falling 20 kW a game month", runOut.Text);
    }

    [Fact]
    public void LevelAtTheLineIsThereNow()
    {
        VitalsRunOut runOut = RunOutRules.Level("spare workers", "people", 0, 0, "0 spare", null, RunOutClock.At(1));

        Assert.Equal("now", runOut.State);
        Assert.Equal(VitalsLevel.Critical, runOut.Level);
        Assert.Contains("at 0 spare now", runOut.Text);
    }

    [Fact]
    public void FixThreeMonthsAgoIsCheckedNotShouted()
    {
        // Made went from 100 to 300 three months ago (a new depot), used 200: the trend cannot confirm a change that
        // young (it needs 5 months after it) and still averages a shortfall, but the jump is for the better: checking.
        Trend? trend = Trend.OfFlows(Months(24, k => k <= 21 ? 100 : 300), Months(24, _ => 200), null);
        VitalsRunOut runOut = RunOutRules.Stock("Maintenance I stock", "units", 500, trend, RunOutClock.At(1));

        Assert.NotNull(trend);
        Assert.NotNull(trend.Warning);
        Assert.Equal("checking", runOut.State);
        Assert.Equal(3, runOut.ChangedMonthsAgo);
        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Contains("for the better", runOut.Text);
    }

    [Fact]
    public void WorseningThreeMonthsAgoCountsAtOnce()
    {
        // Made 200, use jumped from 100 to 400 three months ago: the average still says it holds, the jump says
        // 1,000 / 200 = 5 game months. The sooner counts.
        Trend? trend = Trend.OfFlows(Months(24, _ => 200), Months(24, k => k <= 21 ? 100 : 400), null);
        VitalsRunOut runOut = RunOutRules.Stock("Diesel stock", "units", 1000, trend, RunOutClock.At(1));

        Assert.NotNull(trend);
        Assert.Null(trend.MonthsToEmpty(1000));
        Assert.Equal("shift", runOut.State);
        Assert.Equal(5, runOut.GameMonthsLeft!.Value, Tolerance);
        Assert.Equal(VitalsLevel.Critical, runOut.Level);
    }

    [Fact]
    public void ChangeFiveMonthsAgoUsesTheAverageSinceThen()
    {
        // Use went from 100 to 300 five months ago, made 200: the trend places the change, but five months are too few
        // for a slope, so the average since then: made 200, used 300, 1,000 / 100 = 10 game months.
        Trend? trend = Trend.OfFlows(Months(25, _ => 200), Months(25, k => k <= 20 ? 100 : 300), null);
        VitalsRunOut runOut = RunOutRules.Stock("Diesel stock", "units", 1000, trend, RunOutClock.At(1));

        Assert.NotNull(trend);
        Assert.True(trend.Recent);
        Assert.Equal(5, trend.ChangedMonthsAgo);
        Assert.Equal("average", runOut.State);
        Assert.Equal(10, runOut.GameMonthsLeft!.Value, Tolerance);
        Assert.Equal(VitalsLevel.Critical, runOut.Level);
    }

    [Fact]
    public void OneLoadWaitsForTheNext()
    {
        // A ship brought 2,400 once in the 24 months fitted, 100 used every month: between loads the stock only falls,
        // so one load cannot tell the average.
        Trend? trend = Trend.OfFlows(Months(24, k => k == 6 ? 2400 : 0), Months(24, _ => 100), null);
        VitalsRunOut runOut = RunOutRules.Stock("Crude oil stock", "units", 800, trend, RunOutClock.At(1));

        Assert.NotNull(trend);
        Assert.Equal(1, trend.Loads);
        Assert.Equal("batches", runOut.State);
        Assert.Equal(VitalsLevel.Ok, runOut.Level);
    }

    [Fact]
    public void OneOffUseIsNotALoad()
    {
        // Diesel never made, 400 stored, used once (2 units) in 13 months: not a delivery, and it holds.
        Trend? trend = Trend.OfFlows(Months(13, _ => 0), Months(13, k => k == 10 ? 2 : 0), null);
        VitalsRunOut runOut = RunOutRules.Stock("Diesel stock", "units", 400, trend, RunOutClock.At(1));

        Assert.NotNull(trend);
        Assert.Equal(0, trend.Loads);
        Assert.NotEqual("batches", runOut.State);
        Assert.Equal(VitalsLevel.Ok, runOut.Level);
    }

    [Fact]
    public void HoursAwayHolds()
    {
        // 400 stored, falling 0.12 a month: 3,333 game months, 18.5 hours at 3x. No countdown: it holds.
        Trend? trend = Trend.OfFlows(Months(16, _ => 0), Months(16, _ => 0.12), null);
        VitalsRunOut runOut = RunOutRules.Stock("Diesel stock", "units", 400, trend, RunOutClock.At(3));

        Assert.Equal("holds", runOut.State);
        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Null(runOut.RealMinutesLeft);
        Assert.Contains("over ~10 h", runOut.Text);
    }

    [Fact]
    public void YoungSaveIsTooRecent()
    {
        VitalsRunOut runOut = RunOutRules.Stock("Diesel stock", "units", 500, Trend.OfFlows(Months(3, _ => 0), Months(3, _ => 50), null), RunOutClock.At(1));

        Assert.Equal("tooRecent", runOut.State);
        Assert.Equal(VitalsLevel.Ok, runOut.Level);
    }

    [Fact]
    public void GameEstimateIsUsedAsItIs()
    {
        // 25 months of food at 1x: 25 real minutes, red. 80 months at 3x: about 27 minutes, red.
        Assert.Equal(VitalsLevel.Critical, RunOutRules.Estimate("food", 25, RunOutClock.At(1)).Level);
        Assert.Equal(VitalsLevel.Watch, RunOutRules.Estimate("food", 50, RunOutClock.At(1)).Level);
        Assert.Equal(VitalsLevel.Ok, RunOutRules.Estimate("food", 90, RunOutClock.At(1)).Level);
        Assert.Equal(VitalsLevel.Critical, RunOutRules.Estimate("food", 80, RunOutClock.At(3)).Level);
    }

    [Fact]
    public void WorstIsHighestLevelThenFewestMinutes()
    {
        VitalsRunOut a = RunOutRules.Estimate("a", 50, RunOutClock.At(1));
        VitalsRunOut b = RunOutRules.Estimate("b", 40, RunOutClock.At(1));
        VitalsRunOut c = RunOutRules.Estimate("c", 90, RunOutClock.At(1));

        Assert.Same(b, RunOutRules.Worst(new[] { a, null, b, c }));
        Assert.Null(RunOutRules.Worst(new VitalsRunOut?[] { null }));
    }

    [Fact]
    public void RowTakesTheWorseOfNowAndRunOut()
    {
        var row = RunOutRules.Apply(new VitalsRow("FOOD", VitalsLevel.Watch, "", ""), RunOutRules.Estimate("food", 20, RunOutClock.At(1)));
        Assert.Equal(VitalsLevel.Watch, row.LevelNow);
        Assert.Equal(VitalsLevel.Critical, row.Level);

        var calm = RunOutRules.Apply(new VitalsRow("POWER", VitalsLevel.Critical, "", ""), RunOutRules.Estimate("x", 500, RunOutClock.At(1)));
        Assert.Equal(VitalsLevel.Critical, calm.Level);
    }

    [Theory]
    [InlineData(0.5, "under a minute")]
    [InlineData(35.4, "~35 min")]
    [InlineData(150, "~2.5 h")]
    public void MinutesReadForPeople(double minutes, string text) => Assert.Equal(text, RunOutRules.FormatMinutes(minutes));

    [Fact]
    public void ShortTextIsTheRunOutInAFewWords()
    {
        // 60 game months at 3x is 20 real minutes; flat use holds; a short history is too recent.
        Assert.Equal("empty in ~20 min", RunOutRules.ShortText(SixtyMonths(3)));
        Trend? flat = Trend.OfFlows(Months(24, _ => 100), Months(24, _ => 100), null);
        Assert.Equal("holds", RunOutRules.ShortText(RunOutRules.Stock("Diesel stock", "units", 400, flat, RunOutClock.At(1))));
        Trend? young = Trend.OfFlows(Months(3, _ => 100), Months(3, _ => 120), null);
        Assert.Equal("too recent to tell", RunOutRules.ShortText(RunOutRules.Stock("Diesel stock", "units", 400, young, RunOutClock.At(1))));
    }

    // Diesel in the user's game on 2026-12-08, ending with the two months a refill used about 290 a month.
    private static readonly double[] DieselMade = { 96, 96, 108, 108, 108, 72, 84, 72, 72, 60, 72, 60, 72, 48, 84, 72, 72, 60, 72, 72, 48, 72, 48, 72 };
    private static readonly double[] DieselUsed = { 79, 7, 24, 80, 15, 43, 74, 110, 170, 165, 4, 31, 53, 0, 170, 9, 8, 85, 60, 72, 60, 72, 278, 296 };
    private static readonly double[] DieselStored = { 3545, 3477, 3502, 3503, 3518, 3562, 3556, 3496, 3484, 3519, 3571, 3601, 3640, 3675, 3665, 3555, 3628, 3640, 3589, 3600, 3610, 3605, 3554, 3536 };

    [Fact]
    public void JumpForTheWorseCountsOnlyWhenTheStockFell()
    {
        Trend? trend = Trend.OfFlows(DieselMade, DieselUsed, null);
        VitalsRunOut flowsOnly = RunOutRules.Stock("Diesel stock", "units", 3536, trend, RunOutClock.At(1));
        VitalsRunOut withStock = RunOutRules.Stock("Diesel stock", "units", 3536, trend, RunOutClock.At(1), storedMonths: DieselStored);

        // The flows alone take the jump at once; the stock barely moved (3605 to 3536), so it is not a new rate.
        Assert.Equal("shift", flowsOnly.State);
        Assert.NotEqual("shift", withStock.State);
        Assert.True((withStock.RealMinutesLeft ?? double.MaxValue) > (flowsOnly.RealMinutesLeft ?? 0));
    }

    [Fact]
    public void StockThatFellConfirmsTheJump()
    {
        // Two months of -200 that the stock shows: -180 and -220.
        Assert.True(RunOutRules.StockFell(new double[] { 1000, 1000, 820, 600 }, 2, -200));
        Assert.False(RunOutRules.StockFell(new double[] { 1000, 1000, 990, 985 }, 2, -200));
        Assert.True(RunOutRules.StockFell(null, 2, -200));
    }

    [Fact]
    public void FoodHoldsWhileMadeKeepsUpWithEaten()
    {
        // The user's foods: 69.3 eaten a month, 72.7 made on average; the game says 23 months of food.
        VitalsRunOut holds = RunOutRules.Food("food", 23, 69.25, 72.67, RunOutClock.At(1));

        Assert.Equal(VitalsLevel.Ok, holds.Level);
        Assert.Equal("holds", holds.State);
        Assert.Null(holds.RealMinutesLeft);
    }

    [Fact]
    public void FoodCountsDownOnlyTheGapBetweenEatenAndMade()
    {
        // 23 months at 69.25 eaten is 1592.75 stored; made 50, so it falls 19.25 a month: 82.74 months.
        VitalsRunOut falls = RunOutRules.Food("food", 23, 69.25, 50, RunOutClock.At(1));

        Assert.Equal("gap", falls.State);
        Assert.Equal(23 * 69.25 / 19.25, falls.GameMonthsLeft!.Value, 0.01);
        Assert.Equal(VitalsLevel.Ok, falls.Level);
        Assert.Equal(-19.25, falls.ChangePerMonth, Tolerance);
        Assert.Contains("eaten 19.25 a game month more than made", falls.Text);

        // At 2x the same stock lasts half the real minutes: under 60 is watch.
        Assert.Equal(VitalsLevel.Watch, RunOutRules.Food("food", 23, 69.25, 50, RunOutClock.At(2)).Level);
    }

    [Fact]
    public void FoodSlightlyShortIsHoursAwayNotMinutes()
    {
        // The false alarm: made 65 against 69.25 eaten took the game's 23 months as 23 minutes, critical.
        VitalsRunOut runOut = RunOutRules.Food("food", 23, 69.25, 65, RunOutClock.At(1));

        Assert.Equal(VitalsLevel.Ok, runOut.Level);
        Assert.Equal("gap", runOut.State);
        Assert.Equal(23 * 69.25 / 4.25, runOut.RealMinutesLeft!.Value, 0.01);
        Assert.Contains("empty in ~6.2 h", runOut.Text);

        // Closer still (made 68): past 10 hours it holds.
        VitalsRunOut holds = RunOutRules.Food("food", 23, 69.25, 68, RunOutClock.At(1));
        Assert.Equal("holds", holds.State);
        Assert.Null(holds.RealMinutesLeft);
    }

    [Fact]
    public void FoodWithNothingMadeIsTheGamesOwnMonths()
    {
        VitalsRunOut runOut = RunOutRules.Food("food", 23, 69.25, 0, RunOutClock.At(1));

        Assert.Equal("estimate", runOut.State);
        Assert.Equal(VitalsLevel.Critical, runOut.Level);
        Assert.Equal(23, runOut.RealMinutesLeft!.Value, Tolerance);
    }
}

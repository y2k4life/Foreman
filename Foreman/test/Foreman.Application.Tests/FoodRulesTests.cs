using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

public class FoodRulesTests
{
    [Fact]
    public void MonthsPerUnitIsPeopleDaysOverWhatIsEatenAMonth()
    {
        // 256 people eating one people-day each a day: 7680 people-days a month. A unit feeding 768 people-days
        // is a tenth of a month.
        Assert.Equal(0.1, FoodRules.MonthsPerUnit(768, 256), 6);
        Assert.Equal(0, FoodRules.MonthsPerUnit(768, 0));
    }

    [Fact]
    public void FoodsAddUpInMonthsNotUnits()
    {
        // Potato feeds twice what Corn does per unit: 10 Potato and 10 Corn are not 20 of anything.
        var sum = FoodRules.SumInMonths(new[]
        {
            ((IReadOnlyList<double>)new double[] { 10, 10 }, 0.2),
            ((IReadOnlyList<double>)new double[] { 10, 10 }, 0.1),
        });

        Assert.Equal(new[] { 3.0, 3.0 }, sum.Select(v => Math.Round(v, 6)));
    }

    [Fact]
    public void ShorterSeriesLineUpAtTheNewestMonth()
    {
        var sum = FoodRules.SumInMonths(new[]
        {
            ((IReadOnlyList<double>)new double[] { 1, 1, 1 }, 1.0),
            ((IReadOnlyList<double>)new double[] { 5 }, 1.0),
        });

        Assert.Equal(new[] { 1.0, 1.0, 6.0 }, sum);
    }

    [Fact]
    public void HarvestsAverageOverTheMonthsKept()
    {
        // One harvest of 38 every 7 months, as in the save: 5.4 a month, not the 0 of most months nor the 38 of one.
        double[] made = { 0, 0, 0, 0, 0, 0, 38, 0, 0, 0, 0, 0, 0, 38 };

        Assert.Equal(76.0 / 14, FoodRules.AverageMade(made), 6);
        Assert.Equal(0, FoodRules.AverageMade(Array.Empty<double>()));
    }

    [Fact]
    public void APlantedFarmIsANoteNotMade()
    {
        // Two farms should give 10.67 a month; only one has harvested (4.8 made).
        Assert.Equal(5.9, FoodRules.NotHarvestedYet(10.67, 4.8));
        Assert.Null(FoodRules.NotHarvestedYet(5, 4.8));
    }
}

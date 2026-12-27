using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>
/// The Power rule (agreed 2026-12-26): the total of what the plants can really give now against the peak, every
/// shaft counted at what its turbines can drive; a sporadic plant is uncertain, never relied on, and relying on it is
/// the problem the row reports. Numbers from the save of 2026-12-26.
/// </summary>
public sealed class PowerRulesTests
{
    private const double Peak = 4700;

    private static readonly PowerPlant s_main = new("main shaft 1643", 8000);

    private static readonly PowerPlant s_byProduct = new("shaft 2389", 8000, uncertain: true, why: "its turbines were short of Steam (high) 67% of last month");

    private static readonly PowerPlant s_dieselPaused = new("9 Diesel generators", 0);

    [Fact]
    public void TodayTheMainShaftCoversThePeakAndTheByProductShaftIsANote()
    {
        // 4.7 MW of 8 MW: 59%, under 80%.
        PowerJudgement judgement = PowerRules.Judge([s_main, s_byProduct, s_dieselPaused], Peak);

        Assert.Equal(VitalsLevel.Ok, judgement.Level);
        Assert.Empty(judgement.Why);
        Assert.Contains(judgement.Notes, note => note.Contains("shaft 2389") && note.Contains("not needed"));
        Assert.Equal(8000, judgement.SteadyKw);
    }

    [Fact]
    public void TheMainShaftLosingItsCoalIsCriticalAtOnce()
    {
        // The coal boilers stop, so the main shaft's turbines starve: 0 kW steady; only the by-product shaft is left.
        PowerJudgement judgement = PowerRules.Judge([new PowerPlant("main shaft 1643", 0), s_byProduct, s_dieselPaused], Peak);

        Assert.Equal(VitalsLevel.Critical, judgement.Level);
        Assert.Contains(judgement.Why, why => why.Contains("depends on shaft 2389") && why.Contains("steady"));
    }

    [Fact]
    public void RelyingOnTheUncertainShaftForHeadroomIsWatch()
    {
        // The main shaft down to 5 MW: 4.7 of 5 is 94%: covered, but only the by-product shaft gives the headroom.
        PowerJudgement judgement = PowerRules.Judge([new PowerPlant("main shaft 1643", 5000), s_byProduct], Peak);

        Assert.Equal(VitalsLevel.Watch, judgement.Level);
        Assert.Contains(judgement.Why, why => why.Contains("headroom") && why.Contains("shaft 2389"));
    }

    [Fact]
    public void AnUncertainPlantThatIsTheOnlyOneIsCritical()
    {
        PowerJudgement judgement = PowerRules.Judge([s_byProduct], Peak);

        Assert.Equal(VitalsLevel.Critical, judgement.Level);
    }

    [Fact]
    public void APeakOverEverythingIsCritical()
    {
        PowerJudgement judgement = PowerRules.Judge([new PowerPlant("main shaft 1643", 4000)], Peak);

        Assert.Equal(VitalsLevel.Critical, judgement.Level);
        Assert.Contains(judgement.Why, why => why.Contains("over what the generators can give"));
    }

    [Fact]
    public void LittleToSpareWithSteadyPlantsIsWatch()
    {
        // 4.7 of 5.5 MW: 85%, over 80%.
        PowerJudgement judgement = PowerRules.Judge([new PowerPlant("main shaft 1643", 5500)], Peak);

        Assert.Equal(VitalsLevel.Watch, judgement.Level);
        Assert.Contains(judgement.Why, why => why.Contains("over 80%"));
    }

    [Fact]
    public void NoDemandIsOk()
    {
        Assert.Equal(VitalsLevel.Ok, PowerRules.Judge([], 0).Level);
    }

    [Theory]
    // Coal boilers paused in game (2026-12-27): turbines short of steam 100% of last month, Power Critical.
    [InlineData(100, VitalsLevel.Critical, VitalsLevel.Critical)]
    // Short, but the other plants cover the peak: the Power row's note, the card stays OK.
    [InlineData(44.5, VitalsLevel.Ok, VitalsLevel.Ok)]
    // Power is short for another reason; turbines barely short: not this card's cause.
    [InlineData(5, VitalsLevel.Critical, VitalsLevel.Ok)]
    public void WhatTheTurbinesRunOnIsJudgedAtTheTurbines(double missingPct, VitalsLevel power, VitalsLevel expected)
    {
        Assert.Equal(expected, PowerRules.FeedLevel(missingPct, power, 10));
    }
}

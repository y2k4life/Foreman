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

    // Sandbox 2026-12-27: three steady shafts, each fed by a light-oil Boiler (gas) and a "Both Boiler" (heavy or light
    // oil), 16 MW together; five by-product shafts never relied on; peak 435 kW.
    private static readonly string[] s_lightOnly = ["Light oil"];

    private static readonly string[] s_both = ["Heavy oil", "Light oil"];

    private static readonly PowerPlant[] s_oilPlants =
    [
        new("shaft 128", 5520, fuels: [s_lightOnly, s_both]),
        new("shaft 766", 8000, fuels: [s_lightOnly, s_both]),
        new("shaft 4285", 2480, fuels: [s_lightOnly, s_lightOnly, s_both, s_both]),
        new("shaft 1269", 8000, uncertain: true, why: "its turbines were short of Steam (high) 100% of last month", fuels: [s_lightOnly, s_both]),
    ];

    private static readonly Dictionary<string, IReadOnlyCollection<string>> s_oilUpstream = new()
    {
        ["Light oil"] = ["Medium oil", "Crude oil"],
        ["Heavy oil"] = ["Crude oil"],
    };

    [Fact]
    public void LightOilRunningOutLeavesTheHeavyOilBoilers()
    {
        // Light oil short at its own makers (distillation stage II): the Both Boilers keep every steady shaft going.
        HashSet<string> lost = PowerRules.LostTogether("Light oil", "Medium oil", s_oilUpstream);

        Assert.Equal(["Light oil"], lost);
        Assert.Equal(16000, PowerRules.KeepsGoingKw(s_oilPlants, lost));
        Assert.Equal(VitalsLevel.Watch, PowerRules.FuelMax(s_oilPlants, lost, 435));
    }

    [Fact]
    public void HeavyOilRunningOutLeavesTheLightOilBoilers()
    {
        HashSet<string> lost = PowerRules.LostTogether("Heavy oil", null, s_oilUpstream);

        Assert.Equal(VitalsLevel.Watch, PowerRules.FuelMax(s_oilPlants, lost, 435));
    }

    [Fact]
    public void CrudeOilRunningOutTakesBothOils()
    {
        // Both oils come from Crude oil: every steady shaft stops, 0 kW against 435 kW.
        HashSet<string> lost = PowerRules.LostTogether("Light oil", "Crude oil", s_oilUpstream);

        Assert.Equal(["Heavy oil", "Light oil"], lost.OrderBy(name => name));
        Assert.Equal(0, PowerRules.KeepsGoingKw(s_oilPlants, lost));
        Assert.Equal(VitalsLevel.Critical, PowerRules.FuelMax(s_oilPlants, lost, 435));
    }

    [Fact]
    public void CoalRunningOutOnACoalOnlyBaseIsCritical()
    {
        string[] coal = ["Coal"];
        PowerPlant[] plants = [new("main shaft 1643", 8000, fuels: [coal, coal]), new("2 Solar panels", 200)];
        HashSet<string> lost = PowerRules.LostTogether("Coal", null, new Dictionary<string, IReadOnlyCollection<string>> { ["Coal"] = [] });

        // Only the solar panels keep going: 200 kW against 4.7 MW.
        Assert.Equal(200, PowerRules.KeepsGoingKw(plants, lost));
        Assert.Equal(VitalsLevel.Critical, PowerRules.FuelMax(plants, lost, Peak));
    }

    [Fact]
    public void ASecondFuelTooSmallForThePeakIsCritical()
    {
        // The diesel generators keep going without coal, but 1 MW does not meet a 4.7 MW peak.
        string[] coal = ["Coal"];
        PowerPlant[] plants = [new("main shaft 1643", 8000, fuels: [coal]), new("2 Diesel generators", 1000, fuels: [["Diesel"]])];
        HashSet<string> lost = PowerRules.LostTogether("Coal", null, new Dictionary<string, IReadOnlyCollection<string>> { ["Coal"] = [], ["Diesel"] = ["Crude oil"] });

        Assert.Equal(VitalsLevel.Critical, PowerRules.FuelMax(plants, lost, Peak));
    }

    [Fact]
    public void ASteamShaftWithNoBoilerFoundIsNotCountedOn()
    {
        PowerPlant[] plants = [new("shaft 9", 8000, fuels: [])];

        Assert.Equal(VitalsLevel.Critical, PowerRules.FuelMax(plants, ["Coal"], Peak));
    }
}

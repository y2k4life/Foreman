using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Advisor.Tests;

/// <summary>The VITALS table: the mod settings of a save that differ from their default, and each supply in trouble with its fix.</summary>
public class VitalsCheckTests
{
    [Fact]
    public void MapLinkIsTheVitalsCardsShowOnMap()
    {
        var entities = new List<VitalsEntity> { new VitalsEntity { Id = 811 }, new VitalsEntity { Id = 812 } };

        Assert.Equal("; MAP: http://127.0.0.1:3073/foreman/map?ids=811,812&vital=MAINTENANCE&product=Product_MechanicalParts",
            VitalsCheck.MapSuffix("http://127.0.0.1:3073", entities, "MAINTENANCE", product: "Product_MechanicalParts"));
        Assert.Equal("; MAP: http://127.0.0.1:3073/foreman/map?ids=5&vital=POWER&building=DieselGenerator",
            VitalsCheck.MapSuffix("http://127.0.0.1:3073", new List<VitalsEntity> { new VitalsEntity { Id = 5 } }, "POWER", building: "DieselGenerator"));
    }

    [Fact]
    public void NoBuildingsNoMapLink()
    {
        Assert.Equal("", VitalsCheck.MapSuffix("http://127.0.0.1:3073", null, "FOOD", product: "Product_Potato"));
        Assert.Equal("", VitalsCheck.MapSuffix("http://127.0.0.1:3073", new List<VitalsEntity>(), "FOOD"));
    }

    [Fact]
    public void DefaultsSayNothing()
    {
        Assert.Null(VitalsCheck.SettingsText(VitalsSettings.Default));
        Assert.Null(VitalsCheck.SettingsText(null));
    }

    [Fact]
    public void ChangedSettingsAreNamedWithTheirDefault()
    {
        string? text = VitalsCheck.SettingsText(VitalsSettings.Create(60, 45, alertsEnabled: false));

        Assert.NotNull(text);
        Assert.Contains("red at 45 real minutes, default 30", text);
        Assert.DoesNotContain("yellow", text);
        Assert.Contains("dashboard alerts off for this save", text);
    }

    [Fact]
    public void SwappedValuesSaySo()
    {
        string? text = VitalsCheck.SettingsText(VitalsSettings.Create(40, 90, alertsEnabled: true));

        Assert.NotNull(text);
        Assert.Contains("yellow at 90 real minutes", text);
        Assert.Contains("red at 40 real minutes", text);
        Assert.Contains("red is used at 40 and yellow at 90", text);
    }

    [Fact]
    public void SteamIsFedByPipeNotAStock()
    {
        var supply = new VitalsSupply
        {
            Name = "Steam (high)",
            UsedBy = "turbines",
            Level = VitalsLevel.Critical,
            MadePerMonth = 16,
            UsedPerMonth = 39,
            Stored = 24,
            FedStraight = true,
            Cause = "turbines short of Steam (high) 100% of last month, and power depends on them",
        };

        string text = VitalsCheck.SupplyText(supply);

        Assert.Contains("made 16/month, used 39/month, fed by pipe, 24 in pipes", text);
        Assert.DoesNotContain("stock", text);
        Assert.DoesNotContain("EMPTY", text);
        Assert.DoesNotContain("empty in", text);
    }

    [Fact]
    public void SupplyInTroubleGivesNumbersImpactAndFix()
    {
        var supply = new VitalsSupply
        {
            Name = "Mechanical parts",
            UsedBy = "Maintenance depots",
            Level = VitalsLevel.Critical,
            MadePerMonth = 14,
            UsedPerMonth = 18,
            Stored = 40,
            RealMinutesLeft = 13.2,
            Cause = "Assembly III (1 of 2) starved on Steel",
            Impact = new List<string> { "Maintenance depot slows down", "Buildings break down" },
            From = new List<VitalsChainStep> { new VitalsChainStep { Name = "Steel" }, new VitalsChainStep { Name = "Assembly III" } },
            Fix = new VitalsSupplyFix { Action = VitalsFixAction.FeedInput, BuildingName = "Assembly III", Count = 1, Of = 2, InputName = "Steel" },
        };

        string text = VitalsCheck.SupplyText(supply);

        Assert.Contains("Mechanical parts (for Maintenance depots) CRITICAL because Assembly III (1 of 2) starved on Steel: made 14/month, used 18/month, stock 40, empty in ~13.2 min", text);
        Assert.Contains("comes from Steel > Assembly III", text);
        Assert.Contains("if it runs out: Maintenance depot slows down > Buildings break down", text);
        Assert.Contains("FIX: get more Steel to Assembly III (1 of 2)", text);
    }

    [Fact]
    public void StoppedFarmFixSaysWhatToDo()
    {
        var fix = new VitalsSupplyFix { Action = VitalsFixAction.Restore, BuildingName = "Farm (Corn)", Count = 1, Of = 2, Reason = "irrigate it or wait for rain", ProductName = "Corn" };

        Assert.Equal("Farm (Corn) (1 of 2): irrigate it or wait for rain", VitalsCheck.FixText(fix));
    }

    [Fact]
    public void KeepFullFixNamesTheStorageAndItsSlider()
    {
        var fix = new VitalsSupplyFix
        {
            Action = VitalsFixAction.RaiseKeepFull, BuildingName = "Basic distiller", ProductName = "Diesel", StorageName = "Diesel tank #123", KeepFullPercent = 20,
        };

        Assert.Equal("raise the keep-full slider on Diesel tank #123 (now 20%) so trucks bring Diesel from the Basic distiller", VitalsCheck.FixText(fix));
    }

    [Fact]
    public void PausedGeneratorsSayWhyAndWhatToDo()
    {
        var provider = new VitalsProvider
        {
            Name = "Diesel generator", Count = 3, Working = 0, Level = VitalsLevel.Critical, Cause = "Diesel generator (3 of 3) paused",
            Impact = new List<string> { "Power 1.04 MW short", "Machines slow down" },
            Fix = new VitalsSupplyFix { Action = VitalsFixAction.Unpause, BuildingName = "Diesel generator", Count = 3, Of = 3 },
        };

        string text = VitalsCheck.ProviderText(provider);

        Assert.StartsWith("Diesel generator CRITICAL because Diesel generator (3 of 3) paused: 0 of 3 working", text);
        Assert.Contains("meanwhile: Power 1.04 MW short > Machines slow down", text);
        Assert.Contains("FIX: ", text);
    }
}

using Foreman.Application.Vitals;

namespace Foreman.Advisor.Tests;

/// <summary>The VITALS table names the mod settings of a save that differ from their default.</summary>
public class VitalsCheckTests
{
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
}

using System;
using System.Globalization;

namespace Foreman.Application.Vitals;

/// <summary>
/// The player's vitals settings in use, from the mod's <c>config.json</c> (saved in each save): the real minutes that
/// make a run-out yellow or red, and whether the dashboard delivers alerts. Returned in <c>/vitals</c> as
/// <c>settings</c>.
/// </summary>
public sealed class VitalsSettings
{
    /// <summary>The default for <see cref="YellowMinutes"/>.</summary>
    public const double DefaultYellowMinutes = 60;

    /// <summary>The default for <see cref="RedMinutes"/>.</summary>
    public const double DefaultRedMinutes = 30;

    /// <summary>Runs out within this many real minutes: watch (yellow).</summary>
    public double YellowMinutes { get; set; } = DefaultYellowMinutes;

    /// <summary>Runs out within this many real minutes: critical (red). Always below <see cref="YellowMinutes"/>.</summary>
    public double RedMinutes { get; set; } = DefaultRedMinutes;

    /// <summary>Whether the dashboard gives pop-ups, sound and browser notifications. The levels are the same either way.</summary>
    public bool AlertsEnabled { get; set; } = true;

    /// <summary>What was changed to make the values agree (red at or above yellow), else null.</summary>
    public string? Note { get; set; }

    /// <summary>The defaults: yellow under 60 real minutes, red under 30, alerts on.</summary>
    public static VitalsSettings Default => new VitalsSettings();

    /// <summary>
    /// The settings from the values set, made to agree: the game checks each value alone, so red can be set at or above
    /// yellow. Then the smaller is red and the larger yellow, and <see cref="Note"/> says so; equal values give red only.
    /// </summary>
    public static VitalsSettings Create(double yellowMinutes, double redMinutes, bool alertsEnabled)
    {
        var settings = new VitalsSettings { YellowMinutes = yellowMinutes, RedMinutes = redMinutes, AlertsEnabled = alertsEnabled };
        if (redMinutes > yellowMinutes)
        {
            settings.YellowMinutes = redMinutes;
            settings.RedMinutes = yellowMinutes;
            settings.Note = $"red ({Number(redMinutes)} min) was set above yellow ({Number(yellowMinutes)} min): "
                + $"red is used at {Number(yellowMinutes)} and yellow at {Number(redMinutes)}";
        }
        else if (redMinutes == yellowMinutes)
        {
            settings.Note = $"red and yellow are both {Number(redMinutes)} min: a row goes from ok straight to red";
        }

        return settings;
    }

    private static string Number(double value) => Math.Round(value, 1).ToString("0.#", CultureInfo.InvariantCulture);
}

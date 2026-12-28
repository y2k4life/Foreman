using System.Collections.Generic;
using Foreman.Application.Domain.Population;
using Foreman.Application.Domain.Unity;
using Foreman.Application.Vitals;

namespace Foreman.Application.Domain.Vitals;

/// <summary>The answer of <c>/api/v1/mod/foreman/vitals</c>.</summary>
public sealed class VitalsResponse
{
    public string Note { get; } =
        "Rates per game month (1 month = 1 minute at 1x). Each row's run-out is in real minutes at the speed the game "
        + "runs: watch under thresholds.yellowMinutes, critical under thresholds.redMinutes. Levels: critical = act now, "
        + "watch = going the wrong way, ok.";

    public List<VitalsRow> Rows { get; set; } = new List<VitalsRow>();

    public string Verdict { get; set; } = "";

    public List<FoodBalance> Foods { get; set; } = new List<FoodBalance>();

    /// <summary>Power, maintenance (one per tier), fuel and food as demand ← providers ← supplies ← chain.</summary>
    public List<VitalsDemand> Demands { get; set; } = new List<VitalsDemand>();

    public HealthInfo? Health { get; set; }

    public UnityResponse? Unity { get; set; }

    public VitalsThresholds Thresholds { get; set; } = new VitalsThresholds();

    /// <summary>The player's settings in use (the mod's config.json, saved in each save): the minutes and alerts on or off.</summary>
    public VitalsSettings Settings { get; set; } = VitalsSettings.Default;

    /// <summary>The speed chosen in the game (1x to 20x; pausing does not change it).</summary>
    public int Speed { get; set; }

    /// <summary>
    /// The speed the game really ran at over the last minute of unpaused play (game ticks against the clock); null
    /// until there is a minute of it since the last load, pause or speed change.
    /// </summary>
    public double? MeasuredSpeed { get; set; }

    /// <summary>What the real minutes are counted at: <see cref="MeasuredSpeed"/>, else <see cref="Speed"/>.</summary>
    public double SpeedUsed { get; set; }

    public bool Paused { get; set; }
}

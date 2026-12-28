using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>What the Power rule found: the level, why, and notes that do not change the level.</summary>
public sealed class PowerJudgement
{
    public VitalsLevel Level { get; set; }

    public List<string> Why { get; } = new List<string>();

    public List<string> Notes { get; } = new List<string>();

    /// <summary>What the plants that can be relied on give now, in kW.</summary>
    public double SteadyKw { get; set; }

    /// <summary>With the uncertain plants as well, when they get their input.</summary>
    public double AllKw { get; set; }
}

/// <summary>
/// Power by the total the plants can really give now (agreed 2026-12-26), not by shaft and not on paper: each shaft
/// counts what its generators can give with the turbines that are not starved. A sporadic plant is uncertain: the
/// level is worked out without it, and relying on it is what the row says to fix ("stabilize it, or add a steady
/// plant"). Not needed now, it is a note. A fuel running out is the chain's run-out, not this rule.
/// </summary>
public static class PowerRules
{
    /// <summary>Peak demand over this share of what the plants give: little to spare.</summary>
    public const double SpareShare = 0.8;

    public static PowerJudgement Judge(IReadOnlyList<PowerPlant> plants, double peakKw)
    {
        List<PowerPlant> uncertain = plants.Where(plant => plant.Uncertain && plant.Kw > 0).ToList();
        var judgement = new PowerJudgement
        {
            SteadyKw = plants.Where(plant => !plant.Uncertain).Sum(plant => plant.Kw),
            AllKw = plants.Sum(plant => plant.Kw),
        };
        if (peakKw <= 0)
        {
            return judgement;
        }

        double steady = judgement.SteadyKw;
        string names = string.Join(" and ", uncertain.Select(plant => plant.Name));
        string whys = string.Join("; ", uncertain.Where(plant => plant.Why is not null).Select(plant => $"{plant.Name}: {plant.Why}"));
        string fix = "stabilize it, or add a steady plant";
        if (peakKw > judgement.AllKw)
        {
            judgement.Level = VitalsLevel.Critical;
            judgement.Why.Add($"peak demand {Kw(peakKw)} is over what the generators can give now ({Kw(judgement.AllKw)}): power will dip");
        }
        else if (peakKw > steady)
        {
            judgement.Level = VitalsLevel.Critical;
            judgement.Why.Add($"power depends on {names}, which is not steady ({whys}): the steady plants give {Kw(steady)} "
                + $"against a peak of {Kw(peakKw)}; {fix}");
        }
        else if (peakKw > steady * SpareShare)
        {
            judgement.Level = VitalsLevel.Watch;
            judgement.Why.Add(uncertain.Count > 0 && peakKw <= judgement.AllKw * SpareShare
                ? $"you rely on {names} for headroom ({whys}): peak {Kw(peakKw)} is {Percent(peakKw, steady)} of the steady {Kw(steady)}; {fix}"
                : $"peak demand {Kw(peakKw)} is over 80% of what the generators can give ({Kw(steady)})");
        }
        else if (uncertain.Count > 0)
        {
            judgement.Notes.Add($"note: {names} is not steady ({whys}), and not needed now: the steady plants give {Kw(steady)} against a peak of {Kw(peakKw)}");
        }

        return judgement;
    }

    /// <summary>
    /// The level of what a plant runs on (steam to its turbines), judged at the turbines: the Power level when they were
    /// short of it for <paramref name="sporadicPct"/>% or more of last month, so power depending on them is at risk from
    /// it; OK otherwise (short but not needed is the Power row's note). Seen 2026-12-27: coal boilers paused, Power
    /// Critical, and the Steam card still read "fed by pipe".
    /// </summary>
    public static VitalsLevel FeedLevel(double turbinesMissingPct, VitalsLevel powerLevel, double sporadicPct) =>
        turbinesMissingPct >= sporadicPct ? powerLevel : VitalsLevel.Ok;

    /// <summary>
    /// The fuels lost when <paramref name="fuel"/> runs short with its shortage starting at <paramref name="startsAt"/>
    /// (the fuel itself when null): the fuel, and every other fuel whose chain runs through that place (agreed
    /// 2026-12-27: Light oil and Heavy oil both come from Crude oil, so Crude oil running out takes both).
    /// </summary>
    /// <param name="upstream">Each fuel with the products up its chain (inputs of its makers, and theirs).</param>
    public static HashSet<string> LostTogether(string fuel, string? startsAt, IReadOnlyDictionary<string, IReadOnlyCollection<string>> upstream)
    {
        string start = startsAt ?? fuel;
        var lost = new HashSet<string> { fuel };
        foreach (KeyValuePair<string, IReadOnlyCollection<string>> other in upstream)
        {
            if (other.Key == start || other.Value.Contains(start))
            {
                lost.Add(other.Key);
            }
        }

        return lost;
    }

    /// <summary>What the steady plants that keep going without <paramref name="lost"/> give, in kW.</summary>
    public static double KeepsGoingKw(IReadOnlyList<PowerPlant> plants, IReadOnlyCollection<string> lost) => plants
        .Where(plant => !plant.Uncertain && (plant.Fuels is null || plant.Fuels.Any(boiler => boiler.Count == 0 || boiler.Any(f => !lost.Contains(f)))))
        .Sum(plant => plant.Kw);

    /// <summary>
    /// The most a fuel running out can make the power supply (agreed 2026-12-27): Watch when the steady plants that
    /// keep going without the fuels lost cover the peak (a plant keeps going while one of its boilers has another
    /// fuel), Critical when they do not. The whole grid now stays <see cref="Judge"/>'s.
    /// </summary>
    public static VitalsLevel FuelMax(IReadOnlyList<PowerPlant> plants, IReadOnlyCollection<string> lost, double peakKw) =>
        KeepsGoingKw(plants, lost) >= peakKw ? VitalsLevel.Watch : VitalsLevel.Critical;

    private static string Percent(double part, double whole) =>
        whole <= 0 ? "all" : (part / whole * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

    private static string Kw(double kw) => kw >= 1000
        ? (kw / 1000).ToString(kw >= 10000 ? "0.#" : "0.##", CultureInfo.InvariantCulture) + " MW"
        : Math.Round(kw).ToString(CultureInfo.InvariantCulture) + " kW";
}

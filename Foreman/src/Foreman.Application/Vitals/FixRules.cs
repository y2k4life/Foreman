using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>One building that makes a supply, as the fix rules see it.</summary>
public sealed class MakerState
{
    /// <summary>The state Foreman gives a maker that is full of the very product being traced: idle, not stopped.</summary>
    public const string MainOutputFull = "MainOutputFull";

    public MakerState(string building, string name, string state, bool paused, double perMonthAtFull, string? starvedOn = null,
        string? starvedOnName = null, string? fullOutputName = null, bool rainFed = false, double? workedShare = null, int? entityId = null)
    {
        EntityId = entityId;
        WorkedShare = workedShare;
        RainFed = rainFed;
        FullOutputName = fullOutputName;
        Building = building;
        Name = name;
        State = state;
        Paused = paused;
        PerMonthAtFull = perMonthAtFull;
        StarvedOn = starvedOn;
        StarvedOnName = starvedOnName;
    }

    public string Building { get; }

    public string Name { get; }

    /// <summary>The game's state name: Working, NotEnoughInput, NotEnoughWorkers, Broken, LowFertility, Growing, ...</summary>
    public string State { get; }

    public bool Paused { get; }

    /// <summary>What one of it makes a game month when it works without a break.</summary>
    public double PerMonthAtFull { get; }

    /// <summary>For a starved one: the input it is short of.</summary>
    public string? StarvedOn { get; }

    public string? StarvedOnName { get; }

    /// <summary>For one with its output full: the product with no room left.</summary>
    public string? FullOutputName { get; }

    /// <summary>A farm with no irrigation: out of water, it can only wait for rain.</summary>
    public bool RainFed { get; }

    /// <summary>The share of last month it worked (0 to 1), for a machine not paused; null otherwise.</summary>
    public double? WorkedShare { get; }

    /// <summary>The game's entity id, for Show on map; null when not known.</summary>
    public int? EntityId { get; }
}

/// <summary>
/// The one fix for a supply running out, from the state of the buildings that make it, in the order a player would
/// check: nothing makes it (build one), some are paused (unpause), some stopped (restore, with why), some are starved
/// (feed the input), and when all of them work, how many more close the gap.
/// </summary>
public static class FixRules
{
    /// <summary>Stopped states: what is wrong (the cause) and what to do about it (the fix).</summary>
    private static readonly Dictionary<string, (string Cause, string ToDo)> s_stopped = new Dictionary<string, (string, string)>
    {
        ["Broken"] = ("broken", "get maintenance to it"),
        ["NotEnoughWorkers"] = ("short of workers", "free up workers or build housing"),
        ["NotEnoughPower"] = ("without power", "fix the power first: see Power"),
        ["NotEnoughComputing"] = ("without computing", "build more computing"),
        ["NoRecipes"] = ("has no recipe set", "set its recipe"),
        ["NoCropSelected"] = ("has no crop set", "set a crop"),
        ["NotEnoughWater"] = ("out of water", "irrigate it or wait for rain"),
        ["LowFertility"] = ("fertility too low", "feed it fertilizer"),
        // A by-product with no room (waste water, exhaust) stops the whole recipe; the main product full is MainOutputFull.
        ["OutputFull"] = ("output full", "take its output away"),
        // Vehicles that make it (excavators mining, tree harvesters): Foreman's names for their states.
        ["NoFuel"] = ("out of fuel", "get fuel to it: see Fuel"),
        ["VehicleStopped"] = ("not running (no driver, or broken)", "check Workers and Maintenance"),
        // A building switched off by the game, not by the player (generators have no state of their own).
        ["NotRunning"] = ("not running (short of workers or maintenance)", "check Workers and Maintenance"),
        // Nuclear reactors' own states.
        ["NotEnoughMaintenance"] = ("short of maintenance", "get maintenance to it: see Maintenance"),
        ["Meltdown"] = ("overheated, cooling down", "keep its water coming and set a lower power level"),
    };

    /// <summary>States in which a building makes what it should.</summary>
    private static readonly HashSet<string> s_working = new HashSet<string> { "Working", "Growing" };

    /// <param name="makers">The buildings that make it, paused ones too.</param>
    /// <param name="shortPerMonth">Used − made per game month; at least one more is built when it is not positive.</param>
    /// <param name="buildWith">For nothing making it: a building that could (id, name); null leaves no fix.</param>
    /// <param name="consumersStarved">
    /// Something that needs it is starved of it. When nothing is, a maker full of it is a backlog (on demand), not a
    /// transport problem: it counts as working (agreed 2026-12-26: blocked is fine, starved is the problem).
    /// </param>
    /// <param name="irrigatedFarm">An irrigated farm the player can build now, for rain-fed farms out of water; null when none is unlocked.</param>
    public static VitalsSupplyFix? Choose(IReadOnlyList<MakerState> makers, double shortPerMonth, (string Id, string Name)? buildWith,
        bool consumersStarved = true, PlacedMakers? placed = null, (string Id, string Name)? irrigatedFarm = null)
    {
        if (makers.Count == 0)
        {
            if (placed is { Count: > 0 })
            {
                return Finish(placed, shortPerMonth, 0);
            }

            return buildWith is (string id, string name)
                ? new VitalsSupplyFix { Action = VitalsFixAction.Build, Building = id, BuildingName = name, Count = 1 }
                : null;
        }

        int all = makers.Count;

        List<MakerState> paused = makers.Where(m => m.Paused).ToList();
        if (paused.Count > 0)
        {
            return Fix(VitalsFixAction.Unpause, paused[0], paused.Count, all, paused);
        }

        IGrouping<string, MakerState>? stopped = makers
            .Where(m => s_stopped.ContainsKey(m.State))
            .GroupBy(m => m.State)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        if (stopped is not null)
        {
            MakerState first = stopped.First();
            VitalsSupplyFix fix = Fix(VitalsFixAction.Restore, first, stopped.Count(), all, stopped);
            fix.Reason = stopped.Key == "OutputFull" && first.FullOutputName is string by
                ? $"move {by} away: pipe it to a dump, a treatment plant or a tank"
                : RainFedOutOfWater(stopped)
                    ? irrigatedFarm is (string _, string farm)
                        ? $"no irrigation, so build a new {farm} and grow the same crop there"
                        : "no irrigation, so wait for rain, or research an irrigated farm"
                    : s_stopped[stopped.Key].ToDo;
            return fix;
        }

        List<MakerState> starved = makers.Where(m => m.State == "NotEnoughInput").ToList();
        if (starved.Count > 0)
        {
            MakerState one = starved.FirstOrDefault(m => m.StarvedOn is not null) ?? starved[0];
            VitalsSupplyFix fix = Fix(VitalsFixAction.FeedInput, one, starved.Count, all, starved);
            fix.Input = one.StarvedOn;
            fix.InputName = one.StarvedOnName;
            return fix;
        }

        // Made, but it stays in the maker: a transport problem. The caller works out which storage fix it is.
        List<MakerState> full = makers.Where(m => m.State == MakerState.MainOutputFull).ToList();
        if (full.Count > 0 && consumersStarved)
        {
            return Fix(VitalsFixAction.AddStorage, full[0], full.Count, all, full);
        }

        // All of them work. Placed but not built: finish those first (seen 2026-12-26: a second Distillation II placed,
        // the card said "build 1 more").
        if (placed is { Count: > 0 })
        {
            return Finish(placed, shortPerMonth, makers.Count(m => m.Building == placed.Building));
        }

        // How many more of the kind there is most of close the gap.
        MakerState main = makers.GroupBy(m => m.Building).OrderByDescending(g => g.Count()).First().First();
        double each = makers.Where(m => m.Building == main.Building).Select(m => m.PerMonthAtFull).DefaultIfEmpty(0).Max();
        int more = each > 0 && shortPerMonth > 0 ? (int)Math.Ceiling(shortPerMonth / each - 1e-9) : 1;
        return Fix(VitalsFixAction.AddBuildings, main, Math.Max(1, more), makers.Count(m => m.Building == main.Building));
    }

    /// <summary>A state the fix rules count as making what it should.</summary>
    public static bool IsWorking(string state) => s_working.Contains(state);

    /// <summary>
    /// One building's state in a few words, for the map's list: "Paused", "Starved on Steel", "Broken",
    /// "Working, 82% of last month". The same words the cause uses, so the map reads like the card.
    /// </summary>
    public static string StateText(MakerState maker)
    {
        if (maker.Paused)
        {
            return "Paused";
        }

        string? share = maker.WorkedShare is double worked ? $"{Math.Round(worked * 100)}% of last month" : null;
        if (maker.State == "NotEnoughInput")
        {
            return $"Starved on {maker.StarvedOnName ?? "an input"}{(share is null ? "" : $", worked {share}")}";
        }

        if (maker.State == MakerState.MainOutputFull)
        {
            return maker.FullOutputName is string product ? $"Full of {product}: not taken away" : "Output full: not taken away";
        }

        if (maker.State == "OutputFull" && maker.FullOutputName is string by)
        {
            return $"Blocked: {by} has nowhere to go";
        }

        if (maker.State == "NotEnoughWater" && maker.RainFed)
        {
            return "Out of water, no irrigation";
        }

        if (s_stopped.TryGetValue(maker.State, out var stopped))
        {
            return Capital(stopped.Cause);
        }

        return IsWorking(maker.State) ? (share is null ? maker.State : $"{maker.State} {share}") : Words(maker.State);
    }

    /// <summary>Each maker that has an entity id, with its state; null when none has one.</summary>
    public static List<VitalsEntity>? EntitiesOf(IEnumerable<MakerState> makers)
    {
        List<VitalsEntity> list = makers
            .Where(m => m.EntityId.HasValue)
            .Select(m => new VitalsEntity { Id = m.EntityId!.Value, State = StateText(m) })
            .ToList();
        return list.Count > 0 ? list : null;
    }

    /// <summary>A game state name as words: "NotEnoughComputing" → "Not enough computing".</summary>
    private static string Words(string state)
    {
        var text = new System.Text.StringBuilder();
        foreach (char c in state)
        {
            if (char.IsUpper(c) && text.Length > 0)
            {
                text.Append(' ').Append(char.ToLowerInvariant(c));
            }
            else
            {
                text.Append(c);
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Every building that makes it is paused or stopped: nothing comes in now, whatever was made before. False when
    /// nothing makes it (bought, or not built yet): that is not a stop.
    /// </summary>
    public static bool AllStopped(IReadOnlyList<MakerState> makers) =>
        makers.Count > 0 && makers.All(maker => IsStopped(maker.State, maker.Paused));

    /// <summary>
    /// Every maker that is not paused waits for room for the very product being traced (its stock is full): low
    /// output is not a shortage then. False when none of them runs.
    /// </summary>
    public static bool AllWaitingForRoom(IReadOnlyList<MakerState> makers)
    {
        List<MakerState> running = makers.Where(maker => !maker.Paused).ToList();
        return running.Count > 0 && running.All(maker => maker.State == MakerState.MainOutputFull);
    }

    /// <summary>Paused, or in a state where it makes nothing (broken, no workers, out of water, ...); not starved.</summary>
    public static bool IsStopped(string state, bool paused) => paused || s_stopped.ContainsKey(state);

    /// <summary>
    /// Why a supply is in trouble, in the order a player would look: its makers paused, stopped (with why), starved
    /// on an input; then used faster than made; then out of stock. Null when none of these holds.
    /// </summary>
    /// <param name="used">The verb for what uses it: "eaten" for food, "used" for the rest.</param>
    /// <param name="consumersStarved">As in <see cref="Choose"/>: without it, a maker full of it is a backlog, not a cause.</param>
    public static string? CauseOf(IReadOnlyList<MakerState> makers, string used, double madePerMonth, double usedPerMonth, double stored,
        bool consumersStarved = true)
    {
        int all = makers.Count;
        List<MakerState> paused = makers.Where(m => m.Paused).ToList();
        if (paused.Count > 0)
        {
            return $"{paused[0].Name}{Of(paused.Count, all)} paused";
        }

        IGrouping<string, MakerState>? stopped = makers
            .Where(m => s_stopped.ContainsKey(m.State))
            .GroupBy(m => m.State)
            .OrderByDescending(g => g.Count())
            .FirstOrDefault();
        if (stopped is not null)
        {
            MakerState first = stopped.First();
            return stopped.Key == "OutputFull" && first.FullOutputName is string by
                ? $"{first.Name}{Of(stopped.Count(), all)} blocked: {by} has nowhere to go"
                : RainFedOutOfWater(stopped)
                    ? $"{first.Name}{Of(stopped.Count(), all)} has no irrigation: crops die in dry weather"
                    : $"{first.Name}{Of(stopped.Count(), all)} {s_stopped[stopped.Key].Cause}";
        }

        List<MakerState> starved = makers.Where(m => m.State == "NotEnoughInput").ToList();
        if (starved.Count > 0)
        {
            MakerState one = starved.FirstOrDefault(m => m.StarvedOn is not null) ?? starved[0];
            return $"{one.Name}{Of(starved.Count, all)} starved on {one.StarvedOnName ?? "an input"}";
        }

        List<MakerState> full = makers.Where(m => m.State == MakerState.MainOutputFull).ToList();
        if (full.Count > 0 && consumersStarved)
        {
            string product = full[0].FullOutputName ?? "It";
            return $"{product} made but not reaching storage: {full[0].Name}{Of(full.Count, all)} is full of it";
        }

        if (usedPerMonth > madePerMonth + 0.01)
        {
            return all == 0 && madePerMonth <= 0 ? $"{Capital(used)}, and nothing makes it" : $"{Capital(used)} faster than it is made";
        }

        return stored <= 0 ? "Out of stock" : null;
    }

    private static string Of(int count, int all) => all > 1 ? $" ({count} of {all})" : "";

    /// <summary>
    /// Farms out of water that have no irrigation: "irrigate it" cannot be done (seen 2026-12-22, save two-farms: the
    /// rain-fed farm lost 4-5 crops in dry spells, the irrigated one beside it none).
    /// </summary>
    private static bool RainFedOutOfWater(IGrouping<string, MakerState> stopped) =>
        stopped.Key == "NotEnoughWater" && stopped.All(m => m.RainFed);

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);

    /// <summary>Finish the placed ones; when they do not close the gap, the reason says how many more to build.</summary>
    private static VitalsSupplyFix Finish(PlacedMakers placed, double shortPerMonth, int built)
    {
        var fix = new VitalsSupplyFix
        {
            Action = VitalsFixAction.FinishBuilding,
            Building = placed.Building,
            BuildingName = placed.Name,
            Count = placed.Count,
            Of = built + placed.Count,
            Entities = placed.EntityIds is { Count: > 0 } ids
                ? ids.Select(id => new VitalsEntity { Id = id, State = "Placed, not built" }).ToList()
                : null,
        };
        if (placed.PerMonthEach > 0 && shortPerMonth > 0)
        {
            int more = (int)Math.Ceiling(shortPerMonth / placed.PerMonthEach - 1e-9) - placed.Count;
            if (more > 0)
            {
                fix.Reason = $"then build {more} more";
            }
        }

        return fix;
    }

    private static VitalsSupplyFix Fix(VitalsFixAction action, MakerState maker, int count, int of, IEnumerable<MakerState>? about = null) => new VitalsSupplyFix
    {
        Action = action,
        Building = maker.Building,
        BuildingName = maker.Name,
        Count = count,
        Of = of,
        Entities = about is null ? null : EntitiesOf(about),
    };
}

using System.ComponentModel;
using System.Text;
using Foreman.Advisor.Extensions;
using Foreman.Application.Domain.Network;
using Foreman.Application.Domain.Power;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Electricity and steam power plants from the Foreman power route: the grid now and last month, the steps in
/// the last game seconds where demand was not met, and per shaft (one power plant) its turbines with auto-balance,
/// spin-up and restarts, its generators, flywheels and the boilers that feed it, with a verdict on why power drops.
/// <see cref="SummaryLine"/> is the short version for check_base.
/// </summary>
[McpServerToolType]
public static class PowerTools
{
    // Auto-balance (Shaft.cs, MechPowerGeneratorFromProduct.cs): turbines stop at 80% shaft charge, start at 35%,
    // and need about 27 s to spin up to full power; generators cut output below 25% charge.
    private const double AutoBalanceStopPct = 80;
    private const double AutoBalanceStartPct = 35;
    private const double GeneratorCutPct = 25;

    private static readonly LiveClient s_client = new LiveClient();

    [McpServerTool(Name = "live_power"), Description(
        "Electricity and power plants of the running game. Grid now and last month (capacity, demand, use, wasted); " +
        "from per-step samples over the last 'seconds' game seconds: how often demand was not met, the longest spell, " +
        "the lowest margin and the peak demand. Per power plant (shaft): turbines with auto-balance on/off, state, " +
        "spin-up, % running, % stopped by auto-balance and restarts; shaft charge range; generators; flywheels; the " +
        "boilers feeding it and how busy they were; generator priorities. Ends with a verdict: too little capacity at peaks, " +
        "auto-balance set on every turbine, or turbines short of steam. A plant that runs on whatever fuel reaches it " +
        "(a by-product burner, e.g. light oil) is judged on whether its turbines keep taking steam: auto-balance, generator " +
        "priority, boilers blocked by steam. Use it for power drops, red power arrows and power plant " +
        "setup. Needs the Foreman mod with the power route; samples start empty after the game loads.")]
    public static async Task<string> LivePower(
        [Description("Game seconds of samples to judge (1-600, default 60 = one game month at normal speed)")] int seconds = 60,
        [Description("Also list each electricity producer and consumer type (default false)")] bool byType = false)
    {
        PowerResponse power;
        try
        {
            power = await s_client.GetAsync<PowerResponse>($"/api/v1/mod/foreman/power?seconds={Math.Clamp(seconds, 1, 600)}");
        }
        catch (LiveException ex)
        {
            return "The power route is not available: rebuild and enable the Foreman mod (it needs /api/v1/mod/foreman/power), "
                + $"then restart the game. ({ex.Message})";
        }

        // Without the network the boilers are listed without the turbines they feed.
        NetworkResponse? network = await s_client.TryGetAsync<NetworkResponse>("/api/v1/mod/foreman/network");

        var text = new StringBuilder();
        text.AppendLine(SummaryLine(power));
        GridNow? grid = power.Grid;
        if (grid?.LastMonth is { } month)
        {
            text.AppendLine($"LAST MONTH (average of daily readings): capacity {Mw(month.CapacityKw)}, "
                + $"generated {Mw(month.GeneratedKw)}, used {Mw(month.ConsumedKw)}");
        }

        if (grid?.WastedKw > 0)
        {
            text.AppendLine($"Wasted now: {Mw(grid.WastedKw)} (made but not used)");
        }

        RecentGrid? recent = power.Recent;
        var verdicts = new List<string>();
        if (recent is { Seconds: > 0 })
        {
            text.AppendLine($"LAST {recent.Seconds} GAME SECONDS ({recent.Ticks} steps): "
                + $"demand avg {Mw(recent.DemandAvgKw)}, peak {Mw(recent.DemandMaxKw)}; "
                + $"capacity avg {Mw(recent.CapacityAvgKw)}, lowest {Mw(recent.CapacityMinKw)}; "
                + $"lowest margin {Mw(recent.MarginMinKw)}");
            if (recent.ShortTicks > 0)
            {
                text.AppendLine($"  SHORT OF POWER in {Fmt(recent.ShortPct)}% of steps: {recent.ShortSpells} spells, longest "
                    + $"{recent.LongestSpellSeconds} s, missing up to {Mw(recent.MissingMaxKw)} "
                    + $"(avg {Mw(recent.MissingAvgKw)} when short)");
            }
            else
            {
                text.AppendLine("  Demand was met in every step.");
            }
        }
        else
        {
            text.AppendLine("No samples yet: the mod samples every step from when the game loads. Let it run a minute and ask again.");
        }

        Dictionary<int, List<BoilerInfo>> boilersByTurbine = BoilersByTurbine(power.Boilers, network);
        bool spinKnown = power.SpinUpKnown;
        // Every shaft with turbines, also those without generators: their steam makes no electricity, which is worth showing.
        foreach (ShaftInfo shaft in power.Shafts.Where(shaft => shaft.Turbines.Count > 0))
        {
            List<TurbineInfo> turbines = shaft.Turbines;
            string name = turbines.Select(turbine => turbine.Title).FirstOrDefault(title => !string.IsNullOrEmpty(title)) is { } first
                ? $"with \"{first}\""
                : $"at {Label(turbines[0])}";
            text.AppendLine();
            text.AppendLine($"POWER PLANT {name} (shaft {shaft.Id}): {turbines.Count} turbines, {shaft.Generators.Count} generators, "
                + $"{shaft.Flywheels.Count} {(shaft.Flywheels.Count == 1 ? "flywheel" : "flywheels")}");
            text.AppendLine($"  turbines now {Mw(shaft.TurbinesKw)} of {Mw(shaft.TurbinesMaxKw)} shaft power; "
                + (shaft.Generators.Count > 0
                    ? $"generators now {Mw(shaft.GeneratedKw)} of {Mw(shaft.GeneratorsMaxKw)} (they need {Mw(shaft.GeneratorsMechKw)} shaft power at full)"
                    : "NO GENERATORS on this shaft"));
            text.AppendLine($"  shaft charge {Fmt(shaft.ChargePct)}% now; auto-balance stops turbines at {AutoBalanceStopPct}% and starts them at "
                + $"{AutoBalanceStartPct}%, generators cut output below {GeneratorCutPct}%");
            foreach (TurbineInfo turbine in turbines)
            {
                text.AppendLine(TurbineLine(turbine, spinKnown));
            }

            var feeding = turbines.SelectMany(turbine => boilersByTurbine.GetValueOrDefault(turbine.Id) ?? []).DistinctBy(boiler => boiler.Id).ToList();
            foreach (BoilerInfo boiler in feeding)
            {
                var fed = turbines.Where(turbine => boilersByTurbine.GetValueOrDefault(turbine.Id)?.Contains(boiler) == true).Select(Label).ToList();
                text.AppendLine($"  boiler {Label(boiler)} -> {string.Join(", ", fed)}: {boiler.State}"
                    + (boiler.LastMonth is { } boilerMonth
                        ? boilerMonth.PausedThroughout ? "; paused all last month"
                            : $"; last month working {Fmt(boilerMonth.Working)}%, missing input {Fmt(boilerMonth.MissingInput)}%, "
                            + $"full output {Fmt(boilerMonth.FullOutput)}%" + boilerMonth.PausedSuffix
                        : ""));
            }

            if (shaft.Generators.Count > 0)
            {
                var states = shaft.Generators.GroupBy(generator => generator.State).Select(group => $"{group.Count()} {group.Key}");
                text.AppendLine($"  generators: {string.Join(", ", states)}; priority {Priorities(shaft.Generators)} (surplus generators first, then the lower number)");
            }

            PlantVerdicts(verdicts, name, shaft, feeding, power);
        }

        if (recent is { ShortTicks: > 0 } && grid != null)
        {
            if (recent.DemandMaxKw > grid.MaxCapacityKw && grid.MaxCapacityKw > 0)
            {
                verdicts.Insert(0, $"Peak demand {Mw(recent.DemandMaxKw)} is above all generators together ({Mw(grid.MaxCapacityKw)}): build more generation.");
            }
            else if (recent.DemandAvgKw < recent.CapacityAvgKw)
            {
                verdicts.Insert(0, $"Capacity ({Mw(grid.MaxCapacityKw)} max, {Mw(recent.CapacityAvgKw)} on average) is above the average demand, but "
                    + "it was short for moments: generators slowed while turbines restarted. More turbines running without auto-balance, "
                    + "or another flywheel, smooth that out.");
            }
        }

        if (verdicts.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("VERDICT:");
            foreach (string verdict in verdicts)
            {
                text.AppendLine($"  - {verdict}");
            }
        }

        if (byType)
        {
            AppendByType(text, power);
        }

        return text.ToString();
    }

    /// <summary>One line: capacity against demand now, and how often demand was not met in the sampled seconds.</summary>
    internal static string SummaryLine(PowerResponse power)
    {
        GridNow grid = power.Grid ?? new GridNow();
        string line = $"POWER: capacity {Mw(grid.CapacityKw)} (max {Mw(grid.MaxCapacityKw)}), demand {Mw(grid.DemandKw)}, used {Mw(grid.ConsumedKw)}";
        if (power.Recent is { Seconds: > 0 } recent)
        {
            line += recent.ShortTicks > 0
                ? $"; SHORT in {Fmt(recent.ShortPct)}% of steps over the last {recent.Seconds} s "
                    + $"(longest {recent.LongestSpellSeconds} s, up to {Mw(recent.MissingMaxKw)} missing) - see live_power"
                : $"; demand met every step over the last {recent.Seconds} s";
        }

        return line;
    }

    private static string Mw(double kw) => $"{Fmt(kw / 1000)} MW";

    /// <summary>"Title" (id) when the player named it, else Name (id).</summary>
    private static string Label(SimpleInfo building) =>
        $"{(!string.IsNullOrEmpty(building.Title) ? $"\"{building.Title}\"" : building.Name)} ({building.Id})";

    /// <summary>The turbines each boiler sends steam to, following the pipes in the network.</summary>
    private static Dictionary<int, List<BoilerInfo>> BoilersByTurbine(List<BoilerInfo> boilers, NetworkResponse? network)
    {
        var byTurbine = new Dictionary<int, List<BoilerInfo>>();
        if (network == null)
        {
            return byTurbine;
        }

        var net = new Network(network);
        foreach (BoilerInfo boiler in boilers)
        {
            if (!net.Nodes.TryGetValue(boiler.Id, out NetworkNodeInfo? node))
            {
                continue;
            }

            foreach (NetworkNodeInfo fed in net.Downstream(node))
            {
                if (!byTurbine.TryGetValue(fed.Id, out List<BoilerInfo>? list))
                {
                    byTurbine[fed.Id] = list = [];
                }

                list.Add(boiler);
            }
        }

        return byTurbine;
    }

    private static string TurbineLine(TurbineInfo turbine, bool spinKnown)
    {
        var line = new StringBuilder($"  {Label(turbine)}: auto-balance {(turbine.AutoBalance ? "ON" : "off")}, {turbine.State}");
        if (turbine.Paused)
        {
            line.Append(" PAUSED");
        }

        if (turbine.OffByAutoBalance)
        {
            line.Append(" (stopped by auto-balance)");
        }

        line.Append($", {Mw(turbine.PowerKw)} of {Mw(turbine.MaxPowerKw)}");
        if (spinKnown && turbine.SpinUpPct is double spinUp)
        {
            line.Append($", spin-up {Fmt(spinUp)}%");
        }

        if (turbine.Recent is { } recent)
        {
            line.Append($"; last {recent.Seconds} s: running {Fmt(recent.RunningPct)}%");
            if (recent.AutoBalanceOffPct > 0)
            {
                line.Append($", stopped by auto-balance {Fmt(recent.AutoBalanceOffPct)}%");
            }

            line.Append($", {recent.Starts} restarts, avg {Mw(recent.PowerAvgKw)}");
            if (recent.ChargeMinPct is double chargeMin)
            {
                line.Append($", shaft charge {Fmt(chargeMin)}-{Fmt(recent.ChargeMaxPct ?? 0)}%");
            }
        }

        if (turbine.LastMonth is { PausedThroughout: true })
        {
            line.Append("; paused all last month");
        }
        else if (turbine.LastMonth is { } month)
        {
            line.Append($"; last month working {Fmt(month.Working)}%, no steam {Fmt(month.MissingInput)}%, shaft full {Fmt(month.FullOutput)}%"
                + month.PausedSuffix);
        }

        return line.ToString();
    }

    /// <summary>
    /// The verdicts for one plant. The same rules are in the dashboard (<c>findingsOf</c> in <c>power-view.tsx</c>).
    /// A plant whose boilers burn every bit of fuel that arrives, while the grid was never short, is not there for
    /// demand: it runs on what it gets (often a by-product such as light oil). It is judged on whether its turbines
    /// keep taking steam, not on power: the usual advice (auto-balance on some turbines, boilers short of fuel) is wrong for it.
    /// </summary>
    private static void PlantVerdicts(List<string> verdicts, string name, ShaftInfo shaft, List<BoilerInfo> boilers, PowerResponse power)
    {
        var built = shaft.Turbines.Where(turbine => turbine.Constructed && !turbine.Paused).ToList();
        var working = shaft.Generators.Where(generator => generator.Constructed && !generator.Paused).ToList();
        if (built.Count > 0 && working.Count == 0)
        {
            verdicts.Add($"Plant {name}: {built.Count} turbines but no working generator on the shaft, so the steam they take makes "
                + "no electricity. Add generators to the shaft, or pause the turbines and send the steam elsewhere.");
            return;
        }

        var running = boilers.Where(boiler => boiler.Constructed && !boiler.Paused).ToList();
        bool gridOk = power.Recent is { Seconds: > 0, ShortTicks: 0 };
        if (gridOk && running.Count > 0 && running.All(boiler => boiler.LastMonth is { MissingInput: > FuelLimitedPct }))
        {
            FuelLimitedVerdicts(verdicts, name, shaft, built, working, running, power);
            return;
        }

        foreach (BoilerInfo boiler in running.Where(boiler => boiler.LastMonth is { MissingInput: > 10 }))
        {
            verdicts.Add($"{Label(boiler)} lacked fuel or water {Fmt(boiler.LastMonth!.MissingInput)}% of last month, so its turbines lose steam.");
        }

        int balanced = built.Count(turbine => turbine.AutoBalance);
        if (built.Count > 1 && balanced == built.Count)
        {
            verdicts.Add($"Plant {name}: auto-balance is ON for all {built.Count} turbines. They all stop at {AutoBalanceStopPct}% "
                + "shaft charge and take about 27 s to spin up again, so a jump in demand finds them stopped. Turn it off on about half.");
        }
        else if (built.Count > 0 && balanced == 0)
        {
            verdicts.Add($"Plant {name}: auto-balance is off on every turbine; they burn steam whenever they can. That is fine "
                + "for steady demand; turn it on for one or two to save fuel when demand is low.");
        }

        if (shaft.GeneratorsMechKw > shaft.TurbinesMaxKw && shaft.TurbinesMaxKw > 0)
        {
            verdicts.Add($"Plant {name}: generators can take {Mw(shaft.GeneratorsMechKw)} of shaft power but the turbines make at most "
                + $"{Mw(shaft.TurbinesMaxKw)}: the plant can't run all generators at full.");
        }

        var stalled = built.Where(turbine => turbine.LastMonth is { MissingInput: > 20 }).ToList();
        if (stalled.Count > 0)
        {
            verdicts.Add($"Plant {name}: {string.Join(", ", stalled.Select(Label))} lacked steam more than 20% of last month: "
                + "add a boiler or check the steam pipes.");
        }
    }

    /// <summary>
    /// A plant whose boilers were all short of fuel more than this share of last month runs on whatever fuel arrives
    /// (a plant kept for demand has its fuel in stock: its boilers wait on full steam instead).
    /// </summary>
    private const double FuelLimitedPct = 25;

    private static void FuelLimitedVerdicts(List<string> verdicts, string name, ShaftInfo shaft, List<TurbineInfo> built,
        List<GeneratorInfo> working, List<BoilerInfo> boilers, PowerResponse power)
    {
        double least = boilers.Min(boiler => boiler.LastMonth!.MissingInput);
        double most = boilers.Max(boiler => boiler.LastMonth!.MissingInput);
        string fuels = string.Join(", ", boilers.SelectMany(boiler => boiler.Recipes).Select(FuelOf).Distinct());
        string shortRange = least == most ? $"{Fmt(least)}%" : $"{Fmt(least)}-{Fmt(most)}%";
        verdicts.Add($"Plant {name} runs on whatever fuel reaches it ({fuels}): its boilers were short of fuel {shortRange} of last month "
            + "while the grid was never short, so other plants cover demand. If it is there to burn a by-product, what matters is that "
            + "its turbines never stop taking steam; if it should make power when needed, its boilers need more fuel.");

        var balanced = built.Where(turbine => turbine.AutoBalance).ToList();
        if (balanced.Count > 0)
        {
            verdicts.Add($"Plant {name}: auto-balance is ON for {string.Join(", ", balanced.Select(Label))}. They stop at "
                + $"{AutoBalanceStopPct}% shaft charge and the steam backs up into the boilers: turn it off to burn every bit of fuel.");
        }

        var others = power.Shafts.Where(other => other.Id != shaft.Id)
            .SelectMany(other => other.Generators)
            .Where(generator => generator.Constructed && !generator.Paused)
            .ToList();
        if (others.Count > 0 && working.Max(DrawOrder) >= others.Min(DrawOrder))
        {
            verdicts.Add($"Plant {name}: the grid does not draw from its generators first (priority {Priorities(working)}, the other "
                + $"plants' {Priorities(others)}), so when demand is low its shaft fills and its turbines stop. Mark its generators as "
                + "surplus generators (the grid draws from those first) or give them a lower priority number than the others.");
        }

        var blocked = boilers.Where(boiler => boiler.LastMonth is { FullOutput: > 10 }).ToList();
        if (blocked.Count > 0)
        {
            verdicts.Add($"Plant {name}: {string.Join(", ", blocked.Select(boiler => $"{Label(boiler)} {Fmt(boiler.LastMonth!.FullOutput)}%"))} "
                + "of last month blocked by steam the turbines did not take, so the fuel waited. Add a steam outlet (smoke stack or "
                + "cooling tower) for when the shaft is full.");
        }
    }

    /// <summary>The order the grid draws from generators: surplus generators first, then the lower priority number.</summary>
    private static int DrawOrder(GeneratorInfo generator) => (generator.SurplusGenerator ? 0 : 100) + generator.Priority;

    private static string Priorities(List<GeneratorInfo> generators)
    {
        var groups = generators.GroupBy(generator => (generator.SurplusGenerator, generator.Priority))
            .OrderBy(group => group.Key.SurplusGenerator ? 0 : 1).ThenBy(group => group.Key.Priority)
            .Select(group => $"{group.Key.Priority}{(group.Key.SurplusGenerator ? " surplus" : "")}");
        return string.Join("/", groups);
    }

    /// <summary>"SteamGenerationLightOil" -> "light oil".</summary>
    private static string FuelOf(string recipe)
    {
        string fuel = recipe.StartsWith("SteamGeneration", StringComparison.Ordinal) ? recipe["SteamGeneration".Length..] : recipe;
        return string.Concat(fuel.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
    }

    private static void AppendByType(StringBuilder text, PowerResponse power)
    {
        text.AppendLine();
        text.AppendLine("PRODUCERS (now):");
        foreach (ProducerInfo producer in power.Producers)
        {
            text.AppendLine($"  {producer.Name} x{producer.Count}: {Mw(producer.ProducedKw)} of {Mw(producer.CapacityKw)}, "
                + $"last month avg {Mw(producer.LastMonthKw)}" + (producer.WastedKw > 0 ? $", wasted {Mw(producer.WastedKw)}" : ""));
        }

        text.AppendLine("CONSUMERS (now, by demand):");
        foreach (ConsumerInfo consumer in power.Consumers)
        {
            text.AppendLine($"  {consumer.Name} x{consumer.Count}: wants {Mw(consumer.DemandKw)}, gets {Mw(consumer.ConsumedKw)} (max {Mw(consumer.MaxKw)}), "
                + $"last month avg {Mw(consumer.LastMonthKw)}" + (consumer.ConsumedKw + 1 < consumer.DemandKw ? " - SHORT" : ""));
        }
    }
}

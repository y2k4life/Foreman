using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Recipes;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

[McpServerToolType]
public static class RecipeTools
{
    private const int MaxResults = 30;

    [McpServerTool(Name = "search"), Description(
        "Search Captain of Industry products, buildings and recipes by ID or name (case-insensitive substring). " +
        "Use this first to find exact IDs.")]
    public static async Task<string> Search(DataStore store,
        [Description("Text to find, e.g. 'steel', 'assembly', 'Product_IronOre'")] string query,
        [Description("Optional filter: product, building or recipe")] string? kind = null)
    {
        (GameData? d, string? noData) = await store.TryGetAsync();
        if (d == null)
        {
            return noData!;
        }

        string q = query.Trim();
        bool Match(string s) => s.Contains(q, StringComparison.OrdinalIgnoreCase);
        var sb = new StringBuilder();

        if (kind is null or "product")
        {
            var items = d.Products.Values.Where(p => Match(p.Id) || Match(p.Name)).Take(MaxResults).ToList();
            if (items.Count > 0)
            {
                sb.AppendLine("Products:");
                items.ForEach(p => sb.AppendLine($"  {p.Id} = {p.Name} [{p.Type}{(p.IsRawResource ? ", raw" : "")}]"));
            }
        }

        if (kind is null or "building")
        {
            var items = d.Buildings.Values.Where(b => Match(b.Id) || Match(b.Name)).Take(MaxResults).ToList();
            if (items.Count > 0)
            {
                sb.AppendLine("Buildings:");
                items.ForEach(b => sb.AppendLine($"  {b.Id} = {b.Name} [{b.Kind}, {b.Recipes.Count} recipes]"));
            }
        }

        if (kind is null or "recipe")
        {
            var items = d.Producers.Values.Where(p => Match(p.Key)).Take(MaxResults).ToList();
            if (items.Count > 0)
            {
                sb.AppendLine("Recipes:");
                items.ForEach(p => sb.AppendLine("  " + Line(d, p)));
            }
        }

        return sb.Length > 0 ? sb.ToString() : $"Nothing matches '{query}'.";
    }

    [McpServerTool(Name = "get_product"), Description(
        "Details of a product: type, flags, and every recipe/farm that produces or consumes it, with per-building rates.")]
    public static async Task<string> GetProduct(DataStore store,
        [Description("Product ID or name, e.g. 'Product_Steel', 'Steel', 'Iron ore'")] string product)
    {
        (GameData? d, string? noData) = await store.TryGetAsync();
        if (d == null)
        {
            return noData!;
        }

        Product? p = d.FindProduct(product);
        if (p == null)
        {
            return $"Unknown product '{product}'. Try the search tool.";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{p.Id} = {p.Name}");
        sb.AppendLine($"  type {p.Type}; storable {p.IsStorable}; waste {p.IsWaste}; recyclable {p.IsRecyclable}"
            + (p.Radioactivity > 0 ? $"; radioactivity {p.Radioactivity}" : "")
            + (p.IsPower ? "; POWER (quantities are kW)" : "")
            + (p.IsRawResource ? "; RAW (mined, harvested or imported)" : ""));
        AppendProducers(sb, d, "Produced by", d.ProducersOf.GetValueOrDefault(p.Id, []));
        AppendProducers(sb, d, "Consumed by", d.ConsumersOf.GetValueOrDefault(p.Id, []));

        var settlement = p.ConsumedBy.Concat(p.ProducedBy).Where(x => x.StartsWith("Settlement:")).Distinct().ToList();
        if (settlement.Count > 0)
        {
            sb.AppendLine("Settlement: " + string.Join(", ", settlement) + " (see settlement_needs)");
        }

        return sb.ToString();
    }

    [McpServerTool(Name = "get_building"), Description(
        "Details of a building: costs, workers, maintenance, power, tier/upgrades, unlocking research, and all its recipes.")]
    public static async Task<string> GetBuilding(DataStore store,
        [Description("Building ID or name, e.g. 'AssemblyRoboticT1', 'Mill'")] string building)
    {
        (GameData? d, string? noData) = await store.TryGetAsync();
        if (d == null)
        {
            return noData!;
        }

        Building? b = d.FindBuilding(building);
        if (b == null)
        {
            return $"Unknown building '{building}'. Try the search tool.";
        }

        var sb = new StringBuilder();
        sb.AppendLine($"{b.Id} = {b.Name} [{b.Kind}] category {b.CategoryName ?? "-"}");
        if (!string.IsNullOrEmpty(b.Description))
        {
            sb.AppendLine("  " + b.Description);
        }

        sb.AppendLine($"  workers {b.Workers}; electricity used {b.ElectricityConsumedKw} kW"
            + (b.ElectricityProducedKw > 0 ? $"; electricity produced {b.ElectricityProducedKw} kW" : "")
            + (b.MechPowerProducedKw > 0 ? $"; mech power produced {b.MechPowerProducedKw} kW" : "")
            + (b.ComputingConsumed > 0 ? $"; computing {b.ComputingConsumed}" : ""));
        if (b.MaintenanceProduct != null)
        {
            sb.AppendLine($"  maintenance {d.ProductName(b.MaintenanceProduct)} {Fmt(b.MaintenancePerMonth)}/min");
        }

        sb.AppendLine("  build cost: " + string.Join(", ", b.BuildCosts.Select(c => $"{d.ProductName(c.Product)} {Fmt(c.Quantity)}")));
        if (b.Tier.HasValue || b.NextTier != null || b.PreviousTier != null)
        {
            sb.AppendLine($"  tier {b.Tier?.ToString() ?? "-"}; previous {b.PreviousTier ?? "-"}; next {b.NextTier ?? "-"}");
        }

        if (b.UnlockedBy.Count > 0)
        {
            sb.AppendLine("  unlocked by research: " + string.Join(", ", b.UnlockedBy));
        }

        var producers = d.Producers.Values.Where(p => p.Building.Equals(b.Id, StringComparison.OrdinalIgnoreCase)).ToList();
        if (producers.Count > 0)
        {
            sb.AppendLine($"Recipes ({producers.Count}), per building:");
            producers.ForEach(p => sb.AppendLine("  " + Line(d, p)));
        }

        return sb.ToString();
    }

    [McpServerTool(Name = "get_recipe"), Description(
        "Exact data for one recipe: duration, per-cycle quantities and per-minute rates for one building.")]
    public static async Task<string> GetRecipe(DataStore store,
        [Description("Recipe key 'Building:RecipeId' (e.g. 'FoodMill:WheatMilling'), a farm crop 'FarmT1:Crop_Wheat', or a bare recipe ID to list all buildings that run it")] string recipe)
    {
        (GameData? d, string? noData) = await store.TryGetAsync();
        if (d == null)
        {
            return noData!;
        }

        if (d.Recipes.TryGetValue(recipe, out Recipe? r))
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{r.Key}: duration {Fmt(r.DurationSec)}s, electricity {Fmt(r.ElectricityKw)} kW, workers {r.Workers}"
                + (r.ComputingConsumed > 0 ? $", computing {r.ComputingConsumed}" : ""));
            sb.AppendLine("  inputs:  " + string.Join(", ", r.Inputs.Select(io => FormatIo(d, io))));
            sb.AppendLine("  outputs: " + string.Join(", ", r.Outputs.Select(io => FormatIo(d, io))));
            return sb.ToString();
        }

        if (d.Producers.TryGetValue(recipe, out Producer? p))
        {
            return Line(d, p);
        }

        var byId = d.Recipes.Values.Where(x => x.RecipeId.Equals(recipe, StringComparison.OrdinalIgnoreCase)).ToList();
        if (byId.Count > 0)
        {
            return $"'{recipe}' runs in {byId.Count} buildings:\n" + string.Join("\n", byId.Select(x => "  " + Line(d, d.Producers[x.Key])));
        }

        return $"Unknown recipe '{recipe}'. Try the search tool.";
    }

    [McpServerTool(Name = "plan_production"), Description(
        "Calculate a full production chain for a target rate: buildings needed (exact and rounded up), raw inputs, " +
        "left-over by-products, electricity, workers, maintenance and build costs. Lists alternative recipes at each step; " +
        "re-run with 'choices' to pick different ones. Use this instead of doing chain arithmetic yourself. " +
        "Plans for the loaded save: its multipliers (crop yield and water, maintenance) and only recipes it has unlocked, " +
        "unless nothing unlocked makes a product; those are marked LOCKED with the research they need.")]
    public static async Task<string> PlanProduction(DataStore store,
        [Description("Target product ID or name, e.g. 'Product_ConstructionParts2' or 'Steel'")] string product,
        [Description("Target rate per minute (kW for electricity or mechanical power)")] double perMinute,
        [Description("Optional recipe choices: 'Product_X=Building:Recipe; Product_Y=FarmT2:Crop_Wheat'")] string? choices = null,
        [Description("Optional comma-separated products to treat as external inputs (stop expanding), e.g. 'Product_Steel, Product_Water'")] string? stopAt = null,
        [Description("Also plan electricity generation for the buildings' power use")] bool includePower = false,
        [Description("Plan with every recipe as if unlocked, to plan ahead (default false: the save's unlocked recipes first)")] bool anyRecipe = false)
    {
        (GameData? d, string? noData) = await store.TryGetForSaveAsync();
        if (d == null)
        {
            return noData!;
        }

        Product? p = d.FindProduct(product);
        if (p == null)
        {
            return $"Unknown product '{product}'. Try the search tool.";
        }

        if (perMinute <= 0)
        {
            return "perMinute must be positive.";
        }

        var choiceMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var problems = new List<string>();
        foreach (string part in (choices ?? "").Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
            Product? cp = kv.Length == 2 ? d.FindProduct(kv[0]) : null;
            if (cp == null)
            {
                problems.Add($"Ignored choice '{part}' (expected Product=Building:Recipe).");
                continue;
            }

            choiceMap[cp.Id] = kv[1];
        }

        var stops = new List<string>();
        foreach (string s in (stopAt ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            Product? sp = d.FindProduct(s);
            if (sp == null)
            {
                problems.Add($"Ignored unknown stopAt product '{s}'.");
            }
            else
            {
                stops.Add(sp.Id);
            }
        }

        string plan = new Planner(d, choiceMap, stops, includePower, anyRecipe).Plan(p.Id, perMinute);
        return problems.Count == 0 ? plan : plan + string.Join("\n", problems.Select(x => "NOTE: " + x));
    }

    [McpServerTool(Name = "check_capacity"), Description(
        "Check a fixed set of buildings (what you have built, or a small design) instead of planning a maxed-out chain. " +
        "Reports each building's load (how busy its inputs let it be, and how much of that is actually used), spare buildings, " +
        "bottlenecks, what is short or left over, what is needed from outside (ore, coal, wood...), and totals for workers, " +
        "electricity, maintenance (with depots and mechanical parts needed) and housing. " +
        "End products nobody in the list uses are treated as stored, so they run at full speed. " +
        "Rates use the loaded save's multipliers; buildings or recipes it has not unlocked are marked LOCKED.")]
    public static async Task<string> CheckCapacity(DataStore store,
        [Description("Buildings with counts, separated by ';' or new lines: '1 SmeltingFurnaceT1:IronSmeltingT1Coal; 2 Caster:IronCasting; " +
            "AssemblyElectrifiedT2:CpAssembly x1'. A building with a single recipe can be given without it. " +
            "Buildings without recipes (e.g. storage) are counted in totals only.")] string buildings,
        [Description("Optional outside supply caps per minute: 'Product_IronOre=30; Product_Coal=12' (excavator output, imports). " +
            "Products with no supply given and no producer in the list are treated as unlimited and just reported.")] string? supply = null,
        [Description("Optional consumption per minute beyond the listed buildings, e.g. 'Product_MechanicalParts=5'. " +
            "Use it for things your base consumes; leave stored products (construction parts) out.")] string? demand = null)
    {
        (GameData? d, string? noData) = await store.TryGetForSaveAsync();
        if (d == null)
        {
            return noData!;
        }

        var problems = new List<string>();
        var groups = new List<CapacityCheck.Group>();
        var statics = new List<(Building, double)>();

        foreach (string raw in buildings.Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            (string key, double count) = ParseCount(raw);
            if (count <= 0)
            {
                problems.Add($"Ignored '{raw}': count must be positive.");
                continue;
            }

            if (d.Producers.TryGetValue(key, out Producer? p))
            {
                groups.Add(new CapacityCheck.Group(p, count));
                continue;
            }

            Building? b = d.FindBuilding(key);
            if (b == null)
            {
                problems.Add($"Ignored '{raw}': unknown building or recipe. Use 'Building:RecipeId' as get_building lists it.");
                continue;
            }

            var options = d.Producers.Values.Where(x => x.Building.Equals(b.Id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (options.Count == 1)
            {
                groups.Add(new CapacityCheck.Group(options[0], count));
            }
            else if (options.Count == 0)
            {
                statics.Add((b, count));
            }
            else
            {
                problems.Add($"Ignored '{raw}': {b.Id} has {options.Count} recipes, pick one: {string.Join(", ", options.Select(x => x.Key))}");
            }
        }

        if (groups.Count == 0 && statics.Count == 0)
        {
            return "No buildings to check.\n" + string.Join("\n", problems);
        }

        string result = new CapacityCheck(d, groups, statics, ParseRates(d, supply, problems), ParseRates(d, demand, problems)).Run();
        return problems.Count == 0 ? result : result + "\n" + string.Join("\n", problems.Select(x => "NOTE: " + x));
    }

    /// <summary>Parses '2 Key', 'Key x2', 'Key=2' or 'Key' (count 1).</summary>
    private static (string key, double count) ParseCount(string s)
    {
        string[] parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && double.TryParse(parts[0].TrimEnd('x', 'X'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double a))
        {
            return (parts[1], a);
        }

        if (parts.Length == 2 && parts[1].StartsWith('x') && double.TryParse(parts[1][1..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double b))
        {
            return (parts[0], b);
        }

        int eq = s.IndexOf('=');
        if (eq > 0 && double.TryParse(s[(eq + 1)..].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double c))
        {
            return (s[..eq].Trim(), c);
        }

        return (s.Trim(), 1);
    }

    internal static Dictionary<string, double> ParseRates(GameData d, string? text, List<string> problems)
    {
        var result = new Dictionary<string, double>();
        foreach (string part in (text ?? "").Split([';', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] kv = part.Split('=', 2, StringSplitOptions.TrimEntries);
            Product? p = kv.Length == 2 ? d.FindProduct(kv[0]) : null;
            if (p == null || !double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v) || v < 0)
            {
                problems.Add($"Ignored '{part}' (expected Product=number).");
                continue;
            }

            result[p.Id] = result.GetValueOrDefault(p.Id) + v;
        }

        return result;
    }

    [McpServerTool(Name = "settlement_needs"), Description(
        "What a settlement of the given population consumes and produces per minute: services (water, goods, etc.), " +
        "food per food type, hospital supplies, electricity and computing. Uses the loaded save's settlement and food " +
        "consumption multipliers (difficulty, edicts, research).")]
    public static async Task<string> SettlementNeeds(DataStore store,
        [Description("Number of people")] int population)
    {
        (GameData? d, string? noData) = await store.TryGetForSaveAsync();
        if (d == null)
        {
            return noData!;
        }

        Settlement s = d.Settlement;
        Multipliers mult = d.Multipliers;

        // Service modules, hospital, home electricity and internet scale with settlement consumption; food with food consumption.
        double f = population / 100.0 * mult.SettlementConsumptionPct / 100;
        double food = population / 100.0 * mult.FoodConsumptionPct / 100;
        var sb = new StringBuilder();
        sb.AppendLine($"Settlement of {population} people, per minute (1 month = 1 minute):");
        sb.AppendLine($"For the loaded save: settlement consumption {Fmt(mult.SettlementConsumptionPct)}%, food consumption {Fmt(mult.FoodConsumptionPct)}%, "
            + $"housing capacity {Fmt(mult.HousingCapacityPct)}%.");
        sb.AppendLine("Service modules:");
        foreach (SettlementModule m in s.Modules)
        {
            string output = m.Output != null ? $" -> {d.ProductName(m.Output)} {Fmt((m.OutputPer100PopsPerMonth ?? 0) * f)}" : "";
            sb.AppendLine($"  {m.Need}: {d.ProductName(m.Input)} {Fmt(m.InputPer100PopsPerMonth * f)}{output}  (module {m.Id}, {m.ElectricityConsumedKw} kW)");
        }

        if (s.ElectricityKwPer100Pops.HasValue)
        {
            sb.AppendLine($"  Electricity for homes: {Fmt(s.ElectricityKwPer100Pops.Value * f)} kW");
        }

        if (s.ComputingPer100Pops.HasValue)
        {
            sb.AppendLine($"  Computing (internet): {Fmt(s.ComputingPer100Pops.Value * f)}");
        }

        foreach (ProductQuantity h in s.HospitalSuppliesPer100PopsPerMonth)
        {
            sb.AppendLine($"  Hospital: {d.ProductName(h.Product)} {Fmt(h.Quantity * f)}");
        }

        sb.AppendLine("Food, amount needed if that food were the ONLY food (people split their eating across the foods and categories available):");
        foreach (var group in s.Foods.GroupBy(x => x.Category))
        {
            sb.AppendLine($"  {group.Key}{(group.First().CategoryHasHealthBenefit ? " (health benefit)" : "")}: "
                + string.Join(", ", group.Select(x => $"{d.ProductName(x.Product)} {Fmt(x.Per100PopsPerMonth * food)}")));
        }

        return sb.ToString();
    }

    [McpServerTool(Name = "research_path"), Description(
        "Research needed to unlock something: the research node(s) that unlock a building or recipe, and all prerequisite nodes in order. " +
        "Also accepts a research node ID to show what it unlocks.")]
    public static async Task<string> ResearchPath(DataStore store,
        [Description("Building ID, recipe ID, or research node ID")] string id)
    {
        (GameData? d, string? noData) = await store.TryGetAsync();
        if (d == null)
        {
            return noData!;
        }

        var sb = new StringBuilder();
        if (d.Research.TryGetValue(id, out ResearchNode? node) || d.Research.TryGetValue("Research" + id, out node)
            || (node = d.Research.Values.FirstOrDefault(x => x.Name.Equals(id, StringComparison.OrdinalIgnoreCase))) != null)
        {
            sb.AppendLine($"{node.Id} = {node.Name}; parents: {string.Join(", ", node.Parents)}");
            sb.AppendLine("  unlocks: " + string.Join(", ", node.Unlocks));
            sb.AppendLine("Prerequisites (in order): " + string.Join(" -> ", Prerequisites(d, node.Id)));
            return sb.ToString();
        }

        string target = d.FindBuilding(id)?.Id ?? id;
        var unlockers = d.Research.Values.Where(r => r.Unlocks.Contains(target, StringComparer.OrdinalIgnoreCase)).ToList();
        if (unlockers.Count == 0)
        {
            return $"No research unlocks '{id}' (it may be available from the start, or the ID is wrong).";
        }

        foreach (ResearchNode r in unlockers)
        {
            sb.AppendLine($"'{target}' is unlocked by {r.Id} = {r.Name}");
            sb.AppendLine("  path: " + string.Join(" -> ", Prerequisites(d, r.Id)));
        }

        return sb.ToString();
    }

    [McpServerTool(Name = "reload_data"), Description(
        "Read the game data (products, buildings, recipes, research) from the running game again. It is read once and " +
        "kept, so this is only needed after starting the game with another version or other mods.")]
    public static async Task<string> ReloadData(DataStore store)
    {
        GameData d;
        try
        {
            d = await store.ReloadAsync();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }

        return $"Read from the game (version {d.Version}): {d.Products.Count} products, {d.Buildings.Count} buildings, "
            + $"{d.Recipes.Count} recipes, {d.Farming.FarmCrops.Count} farm crops, {d.Research.Count} research nodes.";
    }

    private static List<string> Prerequisites(GameData d, string nodeId)
    {
        var ordered = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Visit(string id)
        {
            if (!seen.Add(id) || !d.Research.TryGetValue(id, out ResearchNode? r))
            {
                return;
            }

            r.Parents.ForEach(Visit);
            ordered.Add(r.Id);
        }

        Visit(nodeId);
        return ordered;
    }

    private static void AppendProducers(StringBuilder sb, GameData d, string title, List<Producer> producers)
    {
        if (producers.Count == 0)
        {
            return;
        }

        sb.AppendLine($"{title} ({producers.Count}), per building:");
        foreach (Producer p in producers.Take(MaxResults))
        {
            sb.AppendLine("  " + Line(d, p));
        }

        if (producers.Count > MaxResults)
        {
            sb.AppendLine($"  ... and {producers.Count - MaxResults} more");
        }
    }

    private static string Line(GameData d, Producer p)
    {
        string Q(Quantity x) => $"{d.ProductName(x.Product)} {Fmt(x.Value)}{(d.IsPower(x.Product) ? " kW" : "")}";
        string power = p.ElectricityKw > 0 ? $" | {Fmt(p.ElectricityKw)} kW" : "";
        return $"{p.Key}{power} | {string.Join(", ", p.Inputs.Select(Q))} -> {string.Join(", ", p.Outputs.Select(Q))}";
    }

    private static string FormatIo(GameData d, RecipeIo io)
    {
        if (d.IsPower(io.Product))
        {
            return $"{d.ProductName(io.Product)} {Fmt(io.Quantity)} kW";
        }

        string rate = io.PerMinute.HasValue ? $" ({Fmt(io.PerMinute.Value)}/min)" : "";
        return $"{d.ProductName(io.Product)} {Fmt(io.Quantity)}{rate}{(io.AtStart == true ? " at start" : "")}";
    }
}

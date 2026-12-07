using Foreman.Application.Domain.Recipes;

namespace Foreman.Advisor;

/// <summary>
/// The game data read from the Foreman recipes route (products, buildings, recipes, farming, settlement, research),
/// with every way to make each product as a <see cref="Producer"/>. Game time: 1 month = 1 minute = 60 s.
/// <para>
/// On its own it holds the base rates with everything counted as unlocked. <see cref="WithState"/> gives the same data
/// for one save: what that save has unlocked, and rates scaled by its multipliers (difficulty, edicts, research).
/// </para>
/// </summary>
public sealed class GameData
{
    public const string Electricity = "Product_Virtual_Electricity";
    public const string MechPower = "Product_Virtual_MechPower";
    private const string MaintenancePrefix = "Product_Virtual_Maintenance";

    private static readonly Multipliers s_base = new Multipliers();

    private readonly RecipesResponse _response;
    private readonly HashSet<string> _unlockedBuildings = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _unlockedRecipes = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _unlockedCrops = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, List<ResearchNode>>? _unlockedBy;

    /// <summary>The route's version: changes only when the game data does.</summary>
    public string Version { get; }

    public DateTime LoadedAt { get; } = DateTime.Now;

    /// <summary>The save these rates and unlocks are for; null for the base data.</summary>
    public RecipesState? State { get; }

    /// <summary>The save's multipliers, or 100% everywhere for the base data.</summary>
    public Multipliers Multipliers => State?.Multipliers ?? s_base;

    public Dictionary<string, Product> Products { get; }

    public Dictionary<string, Building> Buildings { get; }

    public Dictionary<string, Recipe> Recipes { get; }

    public Farming Farming { get; }

    public Settlement Settlement { get; }

    public Dictionary<string, ResearchNode> Research { get; }

    public Dictionary<string, Producer> Producers { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, List<Producer>> ProducersOf { get; } = [];

    public Dictionary<string, List<Producer>> ConsumersOf { get; } = [];

    public GameData(RecipesResponse response)
        : this(response, null)
    {
    }

    private GameData(RecipesResponse response, RecipesState? state)
    {
        _response = response;
        State = state;
        Version = response.Version;
        Products = response.Products.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        Buildings = response.Buildings.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        Recipes = response.Recipes.ToDictionary(x => x.Key, StringComparer.OrdinalIgnoreCase);
        Farming = response.Farming;
        Settlement = response.Settlement;
        Research = response.Research.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase);
        if (state != null)
        {
            _unlockedBuildings.UnionWith(state.UnlockedBuildings);
            _unlockedRecipes.UnionWith(state.UnlockedRecipes);
            _unlockedCrops.UnionWith(state.UnlockedCrops ?? []);
        }

        BuildProducers();
    }

    /// <summary>The same data for one save: its unlocks, and rates scaled by its multipliers.</summary>
    public GameData WithState(RecipesState state) => new GameData(_response, state);

    /// <summary>True when the save can build this now: building, and recipe or crop, unlocked. Always true for the base data.</summary>
    public bool IsUnlocked(Producer producer)
    {
        if (State == null)
        {
            return true;
        }

        return producer.Kind switch
        {
            "recipe" => _unlockedRecipes.Contains(producer.Key),
            "farm" => _unlockedBuildings.Contains(producer.Building)
                && (State.UnlockedCrops == null || _unlockedCrops.Contains(producer.Unlock ?? "")),
            _ => _unlockedBuildings.Contains(producer.Building),
        };
    }

    /// <summary>The research still needed for a locked producer, e.g. "Corn farming (ResearchCornCrop)"; empty when unlocked.</summary>
    public string MissingResearch(Producer producer)
    {
        if (IsUnlocked(producer))
        {
            return "";
        }

        string id = !_unlockedBuildings.Contains(producer.Building) || producer.Unlock == null ? producer.Building : producer.Unlock;
        List<ResearchNode> nodes = UnlockedBy(id);
        return nodes.Count == 0
            ? "not unlocked"
            : "research " + string.Join(" or ", nodes.Take(2).Select(n => $"{n.Name} ({n.Id})"));
    }

    /// <summary>Research nodes that unlock a building, recipe or crop id.</summary>
    public List<ResearchNode> UnlockedBy(string id)
    {
        if (_unlockedBy == null)
        {
            var map = new Dictionary<string, List<ResearchNode>>(StringComparer.OrdinalIgnoreCase);
            foreach (ResearchNode node in Research.Values)
            {
                foreach (string unlocked in node.Unlocks.Distinct())
                {
                    List(map, unlocked).Add(node);
                }
            }

            _unlockedBy = map;
        }

        return _unlockedBy.GetValueOrDefault(id, []);
    }

    /// <summary>A building's maintenance per month in this save (the maintenance consumption multiplier applied).</summary>
    public double MaintenancePerMonth(Building building) => building.MaintenancePerMonth * Multipliers.MaintenanceConsumptionPct / 100;

    private void BuildProducers()
    {
        Multipliers m = Multipliers;
        foreach (Recipe recipe in Recipes.Values)
        {
            // Thermal storage only buffers heat/steam; it is not a real source of anything.
            if (Buildings.GetValueOrDefault(recipe.Building)?.Kind == "ThermalStorageProto")
            {
                continue;
            }

            Add(new Producer
            {
                Key = recipe.Key,
                Building = recipe.Building,
                Kind = "recipe",
                Unlock = recipe.RecipeId,
                Inputs = recipe.Inputs.Select(Rate).ToList(),

                // Maintenance depots make more (or less) with the maintenance production multiplier.
                Outputs = recipe.Outputs.Select(Rate)
                    .Select(q => q.Product.StartsWith(MaintenancePrefix, StringComparison.Ordinal) ? Scaled(q, m.MaintenanceProductionPct) : q)
                    .ToList(),
                ElectricityKw = recipe.ElectricityKw,
                Workers = recipe.Workers,
                Computing = recipe.ComputingConsumed,
            });
        }

        foreach (FarmCrop crop in Farming.FarmCrops)
        {
            Building? farm = Buildings.GetValueOrDefault(crop.Farm);
            var inputs = new List<Quantity>();
            if (crop.WaterPerDay > 0)
            {
                inputs.Add(new Quantity { Product = "Product_Water", Value = crop.WaterPerDay * 30 * m.FarmWaterConsumptionPct / 100 });
            }

            Add(new Producer
            {
                Key = $"{crop.Farm}:{crop.Crop}",
                Building = crop.Farm,
                Kind = "farm",
                Unlock = crop.Crop,
                Inputs = inputs,
                Outputs = [new Quantity { Product = crop.Product, Value = crop.YieldPerMonth * m.FarmYieldPct / 100 }],
                ElectricityKw = farm?.ElectricityConsumedKw ?? 0,
                Workers = farm?.Workers ?? 0,
            });
        }

        foreach (AnimalFarm animals in Farming.AnimalFarms)
        {
            Building? farm = Buildings.GetValueOrDefault(animals.Id);
            Add(new Producer
            {
                Key = animals.Id,
                Building = animals.Id,
                Kind = "animal farm",
                Inputs = animals.FullFarmInputsPerMonth.Select(ToQuantity).ToList(),
                Outputs = animals.FullFarmOutputsPerMonth.Select(ToQuantity).ToList(),
                ElectricityKw = farm?.ElectricityConsumedKw ?? 0,
                Workers = farm?.Workers ?? 0,
            });
        }
    }

    private static Quantity Scaled(Quantity q, double percent) => new Quantity { Product = q.Product, Value = q.Value * percent / 100 };

    private static Quantity ToQuantity(ProductQuantity amount) => new Quantity { Product = amount.Product, Value = amount.Quantity };

    /// <summary>Per minute; power products are already a rate in kW.</summary>
    private Quantity Rate(RecipeIo io) => new Quantity { Product = io.Product, Value = IsPower(io.Product) ? io.Quantity : io.PerMinute ?? io.Quantity };

    private void Add(Producer p)
    {
        Producers[p.Key] = p;
        foreach (Quantity o in p.Outputs.Where(x => x.Value > 0))
        {
            List(ProducersOf, o.Product).Add(p);
        }

        foreach (Quantity i in p.Inputs.Where(x => x.Value > 0))
        {
            List(ConsumersOf, i.Product).Add(p);
        }
    }

    private static List<T> List<T>(Dictionary<string, List<T>> dict, string key)
    {
        if (!dict.TryGetValue(key, out List<T>? l))
        {
            dict[key] = l = [];
        }

        return l;
    }

    /// <summary>Resolves "Product_Wheat", "Wheat" or a display name like "Iron ore".</summary>
    public Product? FindProduct(string query)
    {
        query = query.Trim();
        if (Products.TryGetValue(query, out Product? p) || Products.TryGetValue("Product_" + query, out p)
            || Products.TryGetValue("Product_Virtual_" + query, out p))
        {
            return p;
        }

        string squashed = Squash(query);
        return Products.Values.FirstOrDefault(x => Squash(x.Name) == squashed || Squash(x.Id) == "product" + squashed);
    }

    public Building? FindBuilding(string query)
    {
        query = query.Trim();
        if (Buildings.TryGetValue(query, out Building? b))
        {
            return b;
        }

        string squashed = Squash(query);
        return Buildings.Values.FirstOrDefault(x => Squash(x.Name) == squashed);
    }

    public string ProductName(string id) => Products.TryGetValue(id, out Product? p) ? p.Name : id;

    public bool IsPower(string id) => Products.TryGetValue(id, out Product? p) && p.IsPower;

    private static string Squash(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
}

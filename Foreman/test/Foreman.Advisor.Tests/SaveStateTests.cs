using Foreman.Application.Domain.Recipes;

namespace Foreman.Advisor.Tests;

/// <summary>
/// The planner with a save's state: unlocked recipes first, locked ones only when nothing unlocked works,
/// and the save's multipliers in the rates. Small made-up data, so the tests do not need the game.
/// </summary>
public class SaveStateTests
{
    // Plate is made from ore by a fast machine (locked) or a slow one (unlocked). Wheat comes from a farm.
    private static RecipesResponse Data() => new RecipesResponse
    {
        Version = "test",
        Products =
        [
            new Product { Id = "Product_Ore", Name = "Ore", IsRawResource = true, IsStorable = true },
            new Product { Id = "Product_Plate", Name = "Plate", IsStorable = true },
            new Product { Id = "Product_Gear", Name = "Gear", IsStorable = true },
            new Product { Id = "Product_Wheat", Name = "Wheat", IsStorable = true },
            new Product { Id = "Product_Water", Name = "Water", IsRawResource = true },
        ],
        Buildings =
        [
            new Building { Id = "Fast", Name = "Fast press", Kind = "MachineProto", MaintenanceProduct = "Product_Virtual_MaintenanceT1", MaintenancePerMonth = 2 },
            new Building { Id = "Slow", Name = "Slow press", Kind = "MachineProto", MaintenanceProduct = "Product_Virtual_MaintenanceT1", MaintenancePerMonth = 2 },
            new Building { Id = "Gears", Name = "Gear cutter", Kind = "MachineProto" },
            new Building { Id = "Farm", Name = "Farm", Kind = "FarmProto" },
        ],
        Recipes =
        [
            Recipe("Fast", "PlateFast", ("Product_Ore", 10), ("Product_Plate", 10)),
            Recipe("Slow", "PlateSlow", ("Product_Ore", 10), ("Product_Plate", 2)),
            Recipe("Gears", "GearCutting", ("Product_Plate", 5), ("Product_Gear", 5)),
        ],
        Farming = new Farming
        {
            FarmCrops = [new FarmCrop { Farm = "Farm", Crop = "Crop_Wheat", Product = "Product_Wheat", YieldPerMonth = 10, WaterPerDay = 1 }],
        },
        Research =
        [
            new ResearchNode { Id = "ResearchFastPress", Name = "Fast press", Unlocks = ["Fast", "PlateFast"] },
            new ResearchNode { Id = "ResearchGears", Name = "Gears", Unlocks = ["Gears", "GearCutting"] },
        ],
    };

    private static Recipe Recipe(string building, string id, (string Product, double PerMinute) input, (string Product, double PerMinute) output) => new Recipe
    {
        Key = $"{building}:{id}",
        RecipeId = id,
        Building = building,
        Inputs = [new RecipeIo { Product = input.Product, Quantity = input.PerMinute, PerMinute = input.PerMinute }],
        Outputs = [new RecipeIo { Product = output.Product, Quantity = output.PerMinute, PerMinute = output.PerMinute }],
    };

    private static RecipesState State(Multipliers? multipliers = null) => new RecipesState
    {
        Version = "test",
        UnlockedBuildings = ["Slow", "Farm"],
        UnlockedRecipes = ["Slow:PlateSlow"],
        UnlockedCrops = ["Crop_Wheat"],
        Multipliers = multipliers ?? new Multipliers(),
    };

    private static string Plan(GameData data, string product, bool anyRecipe = false) =>
        new Planner(data, new Dictionary<string, string>(), [], includePower: false, anyRecipe).Plan(product, 10);

    [Fact]
    public void BaseDataPicksTheCheapestRecipe()
    {
        string plan = Plan(new GameData(Data()), "Product_Plate");
        Assert.Contains("Fast:PlateFast  x1 -> 1", plan);
        Assert.DoesNotContain("LOCKED", plan);
    }

    [Fact]
    public void SavePrefersUnlockedRecipes()
    {
        string plan = Plan(new GameData(Data()).WithState(State()), "Product_Plate");
        Assert.Contains("Slow:PlateSlow  x5 -> 5", plan);
        Assert.Contains("Fast:PlateFast (locked)", plan);
        Assert.DoesNotContain("LOCKED", plan);
    }

    [Fact]
    public void AnyRecipeIgnoresUnlocks()
    {
        string plan = Plan(new GameData(Data()).WithState(State()), "Product_Plate", anyRecipe: true);
        Assert.Contains("Fast:PlateFast  x1 -> 1", plan);
    }

    [Fact]
    public void LockedRecipeIsUsedWhenNothingElseWorksAndNamesTheResearch()
    {
        string plan = Plan(new GameData(Data()).WithState(State()), "Product_Gear");
        Assert.Contains("Gears:GearCutting  x2 -> 2", plan);
        Assert.Contains("LOCKED: needs research Gears (ResearchGears)", plan);
        Assert.Contains("Not unlocked in this save yet", plan);
    }

    [Fact]
    public void MultipliersScaleCropsAndMaintenance()
    {
        var multipliers = new Multipliers { FarmYieldPct = 125, FarmWaterConsumptionPct = 150, MaintenanceConsumptionPct = 50 };
        GameData data = new GameData(Data()).WithState(State(multipliers));

        Producer wheat = data.Producers["Farm:Crop_Wheat"];
        Assert.Equal(12.5, wheat.OutputRate("Product_Wheat"), 6);
        Assert.Equal(45, wheat.InputRate("Product_Water"), 6);
        Assert.Equal(1, data.MaintenancePerMonth(data.Buildings["Slow"]), 6);

        // 5 slow presses at 2 maintenance each, halved.
        Assert.Contains("Maintenance per minute: Product_Virtual_MaintenanceT1 5", Plan(data, "Product_Plate"));
    }

    [Fact]
    public void MissingMultipliersMeanBaseRates()
    {
        Assert.Equal(100, new Multipliers().FarmYieldPct);
        Assert.Equal(10, new GameData(Data()).Producers["Farm:Crop_Wheat"].OutputRate("Product_Wheat"), 6);
    }
}

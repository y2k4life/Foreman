using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Http;
using Mafi;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core;
using Mafi.Core.Buildings.Farms;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Entities.Static.Layout;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.NuclearReactors;
using Mafi.Core.Factory.Recipes;
using Mafi.Core.Population;
using Mafi.Core.Products;
using Mafi.Core.PropertiesDb;
using Mafi.Core.Prototypes;
using Mafi.Core.Research;
using Mafi.Core.UnlockingTree;
using Mafi.Core.WebApi;
using R = Foreman.Application.Domain.Recipes;

namespace Foreman;

/// <summary>
/// Read-only routes for the game data itself, read from the running game's prototypes: products, buildings, recipes,
/// farms, settlement needs and the research tree (<c>/recipes</c>), and what changes during a game: which buildings
/// and recipes are unlocked, and the multipliers from difficulty, edicts and research (<c>/recipes/state</c>).
/// The prototypes do not change while a game runs, so <c>/recipes</c> is built on the first request and the same
/// JSON is sent after that. Nothing is written to disk and no game assets are read.
/// </summary>
internal sealed class RecipesApi
{
    /// <summary>Settlement rates are given per this many people.</summary>
    private const int Pops = 100;

    private readonly Option<ProtosDb> _protos;
    private readonly Option<IPropertiesDb> _properties;
    private readonly HashSet<string> _powerProducts = new HashSet<string>
    {
        IdsCore.Products.Electricity.Value,
        IdsCore.Products.MechanicalPower.Value,
    };

    private byte[] _json;
    private string _version;
    private readonly List<LayoutEntityProto> _buildingProtos = new List<LayoutEntityProto>();
    private readonly List<(string Key, LayoutEntityProto Building, IRecipeForUi Recipe)> _recipeProtos =
        new List<(string, LayoutEntityProto, IRecipeForUi)>();

    public RecipesApi(Option<ProtosDb> protos, Option<IPropertiesDb> properties)
    {
        _protos = protos;
        _properties = properties;
    }

    [WebRoute("/api/v1/mod/foreman/recipes", WebRouteStage.Sim, "GET",
        "Foreman: the game data that does not change while a game runs, read from the game itself: products, buildings " +
        "(costs, workers, maintenance, power, tier, research that unlocks them), every recipe in every building (inputs " +
        "and outputs per cycle and per minute), farm crops and animal farms, settlement needs per 100 people, and the " +
        "research tree with what each node unlocks. Base rates ('/recipes/state' has the multipliers), except building " +
        "costs, which the game itself scales by the construction cost setting. 'version' changes " +
        "only when the data does, so a client can keep its copy.")]
    private WebRouteResponse Recipes(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        if (!_protos.HasValue)
        {
            return WebRouteResponse.Json("{\"error\":\"No game data: load a game first.\"}");
        }

        EnsureBuilt();
        // Built once per game (its first call's collect includes the build), then served as is: write is 0.
        return RouteJson.Cached(_json, timer);
    }

    [WebRoute("/api/v1/mod/foreman/recipes/state", WebRouteStage.Sim, "GET",
        "Foreman: what changes during a game: the buildings, recipes and crops unlocked now, and the multipliers in effect " +
        "(maintenance, farm yield and water, rain, food and settlement consumption, housing, Unity, construction costs, " +
        "research, solar, mining, fuel), each combining difficulty, edicts and research, in percent (100 = base).")]
    private WebRouteResponse State(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        if (!_protos.HasValue)
        {
            return WebRouteResponse.Json("{\"error\":\"No game data: load a game first.\"}");
        }

        EnsureBuilt();
        var state = new R.RecipesState
        {
            Version = _version,
            UnlockedBuildings = _buildingProtos.Where(b => b.IsUnlockedAndAvailable).Select(b => b.Id.Value).ToList(),
            UnlockedRecipes = _recipeProtos
                .Where(r => r.Building.IsUnlockedAndAvailable && (!(r.Recipe is IProto p) || p.IsUnlockedAndAvailable))
                .Select(r => r.Key)
                .ToList(),
            UnlockedCrops = _protos.Value.All<CropProto>()
                .Where(c => !c.IsEmptyCrop && c.IsUnlockedAndAvailable)
                .Select(c => c.Id.Value)
                .ToList(),
            Multipliers = ReadMultipliers(),
        };
        return RouteJson.Response(state, timer);
    }

    private R.Multipliers ReadMultipliers()
    {
        if (!_properties.HasValue)
        {
            return new R.Multipliers();
        }

        IPropertiesDb db = _properties.Value;
        double Get(PropertyId<Percent> id) => Pct(db.GetProperty(id).Value);
        return new R.Multipliers
        {
            MaintenanceConsumptionPct = Get(IdsCore.PropertyIds.MaintenanceConsumptionMultiplier),
            MaintenanceProductionPct = Get(IdsCore.PropertyIds.MaintenanceProductionMultiplier),
            FarmYieldPct = Get(IdsCore.PropertyIds.FarmYieldMultiplier),
            FarmWaterConsumptionPct = Get(IdsCore.PropertyIds.FarmWaterConsumptionMultiplier),
            RainYieldPct = Get(IdsCore.PropertyIds.RainYieldMultiplier),
            FoodConsumptionPct = Get(IdsCore.PropertyIds.FoodConsumptionMultiplier),
            SettlementConsumptionPct = Get(IdsCore.PropertyIds.SettlementConsumptionMultiplier),
            HousingCapacityPct = Get(IdsCore.PropertyIds.HousingCapacityMultiplier),
            UnityProductionPct = Get(IdsCore.PropertyIds.UnityProductionMultiplier),
            ConstructionCostsPct = Get(IdsCore.PropertyIds.ConstructionCostsMultiplier),
            ResearchStepsPct = Get(IdsCore.PropertyIds.ResearchStepsMultiplier),
            SolarPowerPct = Get(IdsCore.PropertyIds.SolarPowerMultiplier),
            MiningPct = Get(IdsCore.PropertyIds.MiningMultiplier),
            VehiclesFuelConsumptionPct = Get(IdsCore.PropertyIds.VehiclesFuelConsumptionMultiplier),
            ShipsFuelConsumptionPct = Get(IdsCore.PropertyIds.ShipsFuelConsumptionMultiplier),
        };
    }

    /// <summary>Builds the data once: the prototypes are fixed for the whole game.</summary>
    private void EnsureBuilt()
    {
        if (_json != null)
        {
            return;
        }

        ProtosDb db = _protos.Value;
        var response = new R.RecipesResponse();
        var products = new Dictionary<string, R.Product>();
        foreach (ProductProto p in db.All<ProductProto>())
        {
            string id = p.Id.Value;
            products[id] = new R.Product
            {
                Id = id,
                Name = p.Strings.Name.TranslatedString,
                Type = p.GetType().Name.Replace("ProductProto", ""),
                IsStorable = p.IsStorable,
                IsWaste = p.IsWaste,
                IsRecyclable = p.IsRecyclable,
                Radioactivity = p.Radioactivity,
                IsPower = _powerProducts.Contains(id),
            };
        }

        Dictionary<string, List<string>> unlockedBy = AddResearch(db, response.Research);
        AddBuildings(db, response, unlockedBy);
        AddFarming(db, response.Farming);
        AddSettlement(db, response.Settlement);
        LinkProducts(response, products, db.All<NuclearReactorProto>().ToList());

        response.Products = products.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
        response.Buildings = response.Buildings.OrderBy(x => x.Id, StringComparer.Ordinal).ToList();
        response.Recipes = response.Recipes.OrderBy(x => x.Key, StringComparer.Ordinal).ToList();

        // The version is a hash of the data itself (its JSON written without the version), so it changes exactly
        // when the data does.
        _version = Fnv1a64(RouteJson.Write(response)).ToString("x16");
        response.Version = _version;
        _json = RouteJson.Write(response);
    }

    // ProtoUnlock.GetUnlockedProtos adds a recipe's machine only while that machine is still locked, so its answer
    // changes with the save. This always adds it, so the data (and its version) is the same in every save.
    private static IEnumerable<IProto> UnlockedProtos(ResearchNodeProto node)
    {
        foreach (IUnlockNodeUnit unit in node.Units)
        {
            if (unit is IProtoUnlock protoUnlock)
            {
                foreach (IProto proto in protoUnlock.UnlockedProtos)
                {
                    yield return proto;
                }

                if (protoUnlock is RecipeUnlock recipeUnlock && recipeUnlock.EnsureMachineIsUnlocked)
                {
                    yield return recipeUnlock.MachineProto;
                }
            }
        }
    }

    /// <summary>
    /// Whether the research window shows the node: the same rule as <c>ResearchNode.IsNotAvailable()</c>. Nodes kept
    /// only so old saves load (Storage, Deconstruction efficiency, Heavy oil cracking) are not available, and neither
    /// is a node without property changes whose unlocks are all hidden.
    /// </summary>
    private static bool IsShown(ResearchNodeProto node)
    {
        if (node.IsNotAvailable)
        {
            return false;
        }

        return node.PropertiesPerIncrement.IsNotEmpty || node.Units.AsEnumerable().Any(unit => !unit.HideInUI);
    }

    private static Dictionary<string, List<string>> AddResearch(ProtosDb db, List<R.ResearchNode> research)
    {
        var unlockedBy = new Dictionary<string, List<string>>();
        foreach (ResearchNodeProto node in db.All<ResearchNodeProto>().Where(IsShown).OrderBy(n => n.Id.Value, StringComparer.Ordinal))
        {
            var data = new R.ResearchNode
            {
                Id = node.Id.Value,
                Name = node.Strings.Name.TranslatedString,
                Parents = node.Parents.AsEnumerable().Where(IsShown).Select(x => x.Id.Value).ToList(),
                MaxResearchCount = node.MaxResearchCount,
            };
            foreach (IProto unlocked in UnlockedProtos(node))
            {
                string unlockedId = unlocked.Id.Value;
                data.Unlocks.Add(unlockedId);
                if (!unlockedBy.TryGetValue(unlockedId, out List<string> nodes))
                {
                    unlockedBy[unlockedId] = nodes = new List<string>();
                }

                if (!nodes.Contains(data.Id))
                {
                    nodes.Add(data.Id);
                }
            }

            research.Add(data);
        }

        return unlockedBy;
    }

    private void AddBuildings(ProtosDb db, R.RecipesResponse response, Dictionary<string, List<string>> unlockedBy)
    {
        foreach (LayoutEntityProto proto in db.All<LayoutEntityProto>())
        {
            List<IRecipeForUi> recipes = UiRecipes(proto);
            bool relevant = recipes.Count > 0
                || proto is IProtoWithPowerProduction
                || proto is MechPowerGeneratorFromProductProto
                || proto is SettlementHousingModuleProto;
            if (!relevant)
            {
                continue;
            }

            R.Building building = CreateBuilding(proto);
            if (unlockedBy.TryGetValue(building.Id, out List<string> nodes))
            {
                building.UnlockedBy = nodes;
            }

            response.Buildings.Add(building);
            _buildingProtos.Add(proto);

            int index = 0;
            foreach (IRecipeForUi r in recipes)
            {
                R.Recipe recipe = CreateRecipe(building, r, index++);
                if (recipe != null)
                {
                    response.Recipes.Add(recipe);
                    building.Recipes.Add(recipe.Key);
                    _recipeProtos.Add((recipe.Key, proto, r));
                }
            }
        }
    }

    private static List<IRecipeForUi> UiRecipes(LayoutEntityProto proto)
    {
        // A machine's recipes come with its own duration and multiplier.
        if (proto is IProtoWithUiRecipes withRecipes)
        {
            return withRecipes.Recipes.AsEnumerable().ToList();
        }

        if (proto is IProtoWithUiRecipe withRecipe && withRecipe.Recipe != null)
        {
            return new List<IRecipeForUi> { withRecipe.Recipe };
        }

        return new List<IRecipeForUi>();
    }

    private static R.Building CreateBuilding(LayoutEntityProto proto)
    {
        var b = new R.Building
        {
            Id = proto.Id.Value,
            Name = proto.Strings.Name.TranslatedString,
            Description = proto.Strings.DescShort.TranslatedString,
            Kind = proto.GetType().Name,
            Workers = proto.Costs.Workers,
            ElectricityConsumedKw = ElectricityConsumed(proto),
            ComputingConsumed = ComputingConsumed(proto),
        };

        if (proto.Graphics.Categories.IsNotEmpty)
        {
            var category = proto.Graphics.Categories.Last.CategoryProto;
            b.Category = category.Id.Value;
            b.CategoryName = category.Strings.Name.TranslatedString;
        }

        var maintenance = proto.Costs.Maintenance;
        if (maintenance.MaxMaintenancePerMonth.Value.ToDouble() > 0)
        {
            b.MaintenanceProduct = maintenance.Product.Id.Value;
            b.MaintenancePerMonth = maintenance.MaxMaintenancePerMonth.Value.ToDouble();
        }

        foreach (ProductQuantity cost in proto.Costs.BaseConstructionCost.Products)
        {
            b.BuildCosts.Add(new R.ProductQuantity { Product = cost.Product.Id.Value, Quantity = cost.Quantity.Value });
        }

        switch (proto)
        {
            case ElectricityGeneratorFromProductProto g:
                b.ElectricityProducedKw = g.OutputElectricity.Value;
                break;
            case ElectricityGeneratorFromMechPowerProto g:
                b.ElectricityProducedKw = g.OutputElectricity.Value;
                break;
            case MechPowerGeneratorFromProductProto g:
                b.MechPowerProducedKw = g.MechPowerOutput.Value;
                break;
            case IProtoWithPowerProduction g:
                b.ElectricityProducedKw = g.ElectricityProduced.Value;
                break;
        }

        if (proto is IProtoWithTiers withTiers)
        {
            ITierData tiers = withTiers.TierData;
            b.Tier = tiers.TierNumberForUi;
            if (tiers.NextTierIndirect.HasValue)
            {
                b.NextTier = tiers.NextTierIndirect.Value.Id.Value;
            }

            if (tiers.PreviousTierIndirect.HasValue)
            {
                b.PreviousTier = tiers.PreviousTierIndirect.Value.Id.Value;
            }
        }

        return b;
    }

    private static int ElectricityConsumed(LayoutEntityProto proto) => proto switch
    {
        MachineProto machine => machine.ConsumedPowerPerTick.Value,
        IProtoWithPowerConsumption consumer => consumer.ElectricityConsumed.Value,
        _ => 0,
    };

    private static int ComputingConsumed(LayoutEntityProto proto) => proto switch
    {
        MachineProto machine => machine.ComputingConsumed.Value,
        IProtoWithComputingConsumption consumer => consumer.ComputingConsumed.Value,
        _ => 0,
    };

    private R.Recipe CreateRecipe(R.Building building, IRecipeForUi r, int index)
    {
        // Farms, settlements and the like show recipes with no quantities; their numbers are in farming and settlement.
        bool hasQuantities = r.AllUserVisibleInputs.Any(x => x.Quantity.Value != 0)
            || r.AllUserVisibleOutputs.Any(x => x.Quantity.Value != 0);
        if (!hasQuantities)
        {
            return null;
        }

        string recipeId = r.Id.Value;
        if (string.IsNullOrEmpty(recipeId) || recipeId == "RecipeForUiData" || recipeId == building.Id)
        {
            recipeId = index == 0 ? building.Id : $"{building.Id}_{index}";
        }

        double durationSec = r.Duration.Seconds.ToDouble();
        double powerMultiplier = r is RecipeForUiData data ? data.PowerMultiplier.ToDouble() : 1.0;
        bool normalize = !r.DoNotNormalize && durationSec > 0;

        var recipe = new R.Recipe
        {
            Key = $"{building.Id}:{recipeId}",
            RecipeId = recipeId,
            Building = building.Id,
            DurationSec = durationSec,
            ElectricityKw = building.ElectricityConsumedKw * powerMultiplier,
            ComputingConsumed = building.ComputingConsumed,
            Workers = building.Workers,
        };
        foreach (RecipeInput input in r.AllUserVisibleInputs)
        {
            recipe.Inputs.Add(CreateIo(input.Product, input.Quantity.Value, durationSec, normalize, atStart: null));
        }

        foreach (RecipeOutput output in r.AllUserVisibleOutputs)
        {
            recipe.Outputs.Add(CreateIo(output.Product, output.Quantity.Value, durationSec, normalize,
                atStart: output.TriggerAtStart ? true : (bool?)null));
        }

        return recipe;
    }

    private R.RecipeIo CreateIo(ProductProto product, int quantity, double durationSec, bool normalize, bool? atStart)
    {
        string id = product.Id.Value;
        return new R.RecipeIo
        {
            Product = id,
            Quantity = quantity,
            PerMinute = normalize && !_powerProducts.Contains(id) ? Round(quantity * 60.0 / durationSec) : (double?)null,
            AtStart = atStart,
        };
    }

    private static void AddFarming(ProtosDb db, R.Farming farming)
    {
        List<CropProto> crops = db.All<CropProto>().Where(x => !x.IsEmptyCrop).ToList();
        foreach (FarmProto farm in db.All<FarmProto>())
        {
            foreach (CropProto crop in crops)
            {
                if ((crop.RequiresGreenhouse && !farm.IsGreenhouse) || crop.ProductProduced.IsEmpty)
                {
                    continue;
                }

                ProductQuantity produced = crop.GetProductProduced(farm);
                farming.FarmCrops.Add(new R.FarmCrop
                {
                    Farm = farm.Id.Value,
                    Crop = crop.Id.Value,
                    Product = produced.Product.Id.Value,
                    YieldPerHarvest = produced.Quantity.Value,
                    DaysToGrow = crop.DaysToGrow,
                    YieldPerMonth = Round(produced.Quantity.Value * 30.0 / crop.DaysToGrow),
                    WaterPerDay = Round(crop.GetConsumedWaterPerDay(farm).Value.ToDouble()),
                    FertilityPerDayPct = Round(crop.GetConsumedFertilityPerDay(farm).ToDouble() * 100),
                });
            }
        }

        foreach (AnimalFarmProto farm in db.All<AnimalFarmProto>())
        {
            int capacity = farm.AnimalsCapacity;
            var data = new R.AnimalFarm
            {
                Id = farm.Id.Value,
                Animal = farm.Animal.Id.Value,
                AnimalsCapacity = capacity,
            };
            data.FullFarmInputsPerMonth.Add(Scaled(farm.FoodPerAnimalPerMonth, capacity));
            data.FullFarmInputsPerMonth.Add(Scaled(farm.WaterPerAnimalPerMonth, capacity));
            if (farm.ProducedPerAnimalPerMonth.HasValue)
            {
                data.FullFarmOutputsPerMonth.Add(Scaled(farm.ProducedPerAnimalPerMonth.Value, capacity));
            }

            // At full capacity the animals born beyond it become carcasses.
            data.FullFarmOutputsPerMonth.Add(new R.ProductQuantity
            {
                Product = farm.CarcassProto.Id.Value,
                Quantity = Round(capacity * farm.AnimalsBornPer100AnimalsPerMonth.ToDouble() / 100.0 * farm.CarcassMultiplier.ToDouble()),
            });
            farming.AnimalFarms.Add(data);
        }
    }

    private static void AddSettlement(ProtosDb db, R.Settlement settlement)
    {
        foreach (SettlementModuleProto module in db.All<SettlementModuleProto>())
        {
            settlement.Modules.Add(new R.SettlementModule
            {
                Id = module.Id.Value,
                Need = module.PopsNeed.Id.Value,
                Input = module.InputProduct.Id.Value,
                InputPer100PopsPerMonth = Round(module.GetConsumedPerPopPerMonth(Pops, Percent.Hundred).Value.ToDouble()),
                Output = module.OutputProduct.HasValue ? module.OutputProduct.Value.Id.Value : null,
                OutputPer100PopsPerMonth = module.OutputProduct.HasValue
                    ? Round(module.GetProducedPerPopPerMonth(Pops, Percent.Hundred).Value.ToDouble()) : (double?)null,
                ElectricityConsumedKw = module.ElectricityConsumed.Value,
            });
        }

        foreach (FoodProto food in db.All<FoodProto>())
        {
            settlement.Foods.Add(new R.Food
            {
                Product = food.Product.Id.Value,
                Category = food.FoodCategory.Id.Value,
                CategoryHasHealthBenefit = food.FoodCategory.HasHealthBenefit,
                Per100PopsPerMonth = Round(food.GetConsumedQuantityFromPopDays(Pops * 30, Percent.Hundred).Value.ToDouble()),
                UnityProvided = food.GetUnityProvided(Percent.Hundred).Value.ToDouble(),
            });
        }

        foreach (HospitalProto hospital in db.All<HospitalProto>())
        {
            double perMonth = hospital.GetSuppliesConsumedQuantityFromPopDays(Pops * 30, Percent.Hundred).Value.ToDouble();
            foreach (ProductProto supply in hospital.SupportedProducts)
            {
                settlement.HospitalSuppliesPer100PopsPerMonth.Add(new R.ProductQuantity { Product = supply.Id.Value, Quantity = Round(perMonth) });
            }
        }

        SettlementIspModuleProto isp = db.All<SettlementIspModuleProto>().FirstOrDefault();
        if (isp != null)
        {
            settlement.ComputingPer100Pops = Round(isp.GetComputingRequired(Pops, Percent.Hundred).ToDouble());
        }

        SettlementTransformerProto transformer = db.All<SettlementTransformerProto>().FirstOrDefault();
        if (transformer != null)
        {
            settlement.ElectricityKwPer100Pops = Round(transformer.GetPowerRequired(Pops, Percent.Hundred).ToDouble());
        }
    }

    /// <summary>
    /// Fills each product's makers and users from the recipes, farms, settlement and nuclear reactors (the reactors
    /// only here, so spent fuel is not taken for a raw resource).
    /// </summary>
    private static void LinkProducts(R.RecipesResponse response, Dictionary<string, R.Product> products, List<NuclearReactorProto> reactors)
    {
        void Add(string productId, string by, bool consumed)
        {
            if (productId == null || !products.TryGetValue(productId, out R.Product p))
            {
                return;
            }

            List<string> list = consumed ? p.ConsumedBy : p.ProducedBy;
            if (!list.Contains(by))
            {
                list.Add(by);
            }
        }

        foreach (R.Recipe r in response.Recipes)
        {
            r.Inputs.ForEach(i => Add(i.Product, r.Key, consumed: true));
            r.Outputs.ForEach(o => Add(o.Product, r.Key, consumed: false));
        }

        foreach (R.FarmCrop fc in response.Farming.FarmCrops)
        {
            Add(fc.Product, $"{fc.Farm}:{fc.Crop}", consumed: false);
        }

        foreach (R.AnimalFarm af in response.Farming.AnimalFarms)
        {
            af.FullFarmInputsPerMonth.ForEach(q => Add(q.Product, af.Id, consumed: true));
            af.FullFarmOutputsPerMonth.ForEach(q => Add(q.Product, af.Id, consumed: false));
        }

        foreach (R.SettlementModule m in response.Settlement.Modules)
        {
            Add(m.Input, "Settlement:" + m.Id, consumed: true);
            Add(m.Output, "Settlement:" + m.Id, consumed: false);
        }

        foreach (R.Food f in response.Settlement.Foods)
        {
            Add(f.Product, "Settlement:Food", consumed: true);
        }

        foreach (NuclearReactorProto reactor in reactors)
        {
            string id = reactor.Id.Value;
            Add(reactor.WaterInPerPowerLevel.Product.Id.Value, id, consumed: true);
            Add(reactor.SteamOutPerPowerLevel.Product.Id.Value, id, consumed: false);
            foreach (NuclearReactorProto.FuelData fuel in reactor.FuelPairs)
            {
                Add(fuel.FuelInProto.Id.Value, id, consumed: true);
                Add(fuel.SpentFuelOutProto.Id.Value, id, consumed: false);
            }
        }

        foreach (R.Product p in products.Values)
        {
            p.IsRawResource = p.ProducedBy.Count == 0 && p.ConsumedBy.Count > 0;
        }
    }

    private static R.ProductQuantity Scaled(PartialProductQuantity q, int factor) =>
        new R.ProductQuantity { Product = q.Product.Id.Value, Quantity = Round(Round(q.Quantity.Value.ToDouble()) * factor) };

    private static double Pct(Percent p) => Math.Round(p.RawValue / 1000.0, 2);

    private static double Round(double value) => Math.Round(value, 3);

    /// <summary>FNV-1a, 64 bit, over the UTF-8 JSON bytes: a stable fingerprint of the data (not for security).</summary>
    private static ulong Fnv1a64(byte[] json)
    {
        ulong hash = 14695981039346656037UL;
        foreach (byte b in json)
        {
            hash ^= b;
            hash *= 1099511628211UL;
        }

        return hash;
    }
}

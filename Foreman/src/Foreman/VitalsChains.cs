using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Maintenance;
using Foreman.Application.Domain.Power;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Mafi;
using Mafi.Base;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Core.Buildings.FuelStations;
using Mafi.Core.Entities.Dynamic;
using Mafi.Core.Entities.Static;
using Mafi.Core.Factory.ElectricPower;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.Recipes;
using Mafi.Core.Maintenance;
using Mafi.Core.Products;

namespace Foreman;

/// <summary>
/// The vitals that run on supplies, each as one chain: the demand, the buildings that meet it (providers), what they
/// run on (supplies) and where that comes from, with the one fix worked out from the state of the buildings that make
/// each supply (<see cref="FixRules"/>). Each supply is judged by its end use: a fuel the other generators cover stops
/// at watch, one food short in a group that holds is not a warning.
/// </summary>
internal sealed partial class VitalsReport
{
    private Dictionary<ProductProto, List<(Machine Machine, MachineRecipeBinding Binding)>> _makers;
    private List<VitalsDemand> _demands;
    private readonly List<VitalsRunOut> _fuelRunOuts = new List<VitalsRunOut>();

    /// <summary>Power, maintenance (one per tier), fuel and food; built once per read.</summary>
    private List<VitalsDemand> Demands()
    {
        if (_demands is not null)
        {
            return _demands;
        }

        _demands = new List<VitalsDemand>();
        if (_products is null)
        {
            return _demands;
        }

        VitalsDemand power = PowerDemand();
        if (power is not null)
        {
            _demands.Add(power);
        }

        _demands.AddRange(MaintenanceDemands());
        _demands.AddRange(FuelDemands());
        VitalsDemand food = FoodDemand();
        if (food is not null)
        {
            _demands.Add(food);
        }

        return _demands;
    }

    /// <summary>The worst supply level of an area's chains: a row is at least as bad as what it runs on.</summary>
    private VitalsLevel ChainLevel(string area) => Demands()
        .Where(demand => demand.Area == area)
        .SelectMany(demand => demand.Providers)
        .SelectMany(provider => provider.Supplies)
        .Select(supply => supply.Level)
        .DefaultIfEmpty(VitalsLevel.Ok)
        .Max();

    #region Power

    private VitalsDemand PowerDemand()
    {
        GridNow grid = _power.Grid;
        if (grid is null)
        {
            return null;
        }

        // The generators themselves: the game leaves switched-off ones out of its count per type (and their capacity
        // reads 0), so with every generator off its list is empty while the buildings are still there to switch on.
        Dictionary<string, List<IElectricityGeneratingEntity>> built = _entities.GetAllEntitiesOfType<IElectricityGeneratingEntity>()
            .Where(generator => generator is not IStaticEntity s || s.IsConstructed)
            .GroupBy(generator => generator.Prototype.Id.Value)
            .ToDictionary(group => group.Key, group => group.ToList());
        List<ProducerInfo> producers = _power.Producers.Where(p => p.Count > 0 || p.CapacityKw > 0).ToList();
        foreach (KeyValuePair<string, List<IElectricityGeneratingEntity>> kind in built.Where(k => producers.All(p => p.Building != k.Key)))
        {
            producers.Add(new ProducerInfo { Building = kind.Key, Name = kind.Value[0].Prototype.Strings.Name.TranslatedString });
        }

        if (producers.Count == 0)
        {
            return null;
        }

        double available = producers.Sum(producer => producer.CapacityKw);
        double peak = Math.Max(grid.DemandKw, _power.Recent?.DemandMaxKw ?? 0);
        var demand = new VitalsDemand { Area = "POWER", Unit = "kW", Used = grid.DemandKw, Available = available };

        List<ElectricityGeneratorFromProduct> burners = _entities.GetAllEntitiesOfType<ElectricityGeneratorFromProduct>()
            .Where(generator => generator.IsConstructed)
            .ToList();
        List<Machine> boilers = _entities.GetAllEntitiesOfType<Machine>()
            .Where(machine => machine.IsConstructed && !machine.IsPaused && MakesSteam(machine))
            .ToList();
        HashSet<ProductProto> vehicleFuels = VehicleFuels();

        bool unmet = grid.DemandKw > available || grid.DemandKw > grid.ConsumedKw + 1;
        foreach (ProducerInfo producer in producers)
        {
            var provider = new VitalsProvider
            {
                Building = producer.Building,
                Name = producer.Name,
                Count = producer.Count,
                Working = producer.Count,
                Output = producer.ProducedKw,
                Max = producer.CapacityKw,
            };
            if (built.TryGetValue(producer.Building, out List<IElectricityGeneratingEntity> units))
            {
                provider.Count = Math.Max(units.Count, producer.Count);
                provider.Working = units.Count(unit => unit.IsEnabled);
                int paused = units.Count(unit => unit.IsPaused);
                int stopped = units.Count - provider.Working - paused;
                provider.Note = JoinNotes(paused > 0 ? $"{paused} switched off: switch {(paused == 1 ? "it" : "them")} on" : null,
                    stopped > 0 ? $"{stopped} not running (workers or upkeep)" : null);
            }

            // Without this kind of generator, would the rest still meet the peak? Then its fuel is worth fixing, not a spiral.
            double without = available - producer.CapacityKw;
            bool covered = without >= peak;
            List<string> impact = covered
                ? new List<string> { $"{producer.Name} stops" }
                : new List<string> { $"{producer.Name} stops", $"Power {FormatPower(peak - without)} short", "Machines slow down" };
            string coveredNote = covered ? "The other generators still meet demand without it" : null;
            VitalsLevel max = covered ? VitalsLevel.Watch : VitalsLevel.Critical;

            List<ElectricityGeneratorFromProduct> mine = burners.Where(g => g.Prototype.Id.Value == producer.Building).ToList();
            if (mine.Count > 0)
            {
                foreach (ProductProto fuel in mine.Select(g => g.Prototype.InputProduct.Product).Distinct())
                {
                    bool shared = vehicleFuels.Contains(fuel);
                    string note = shared ? JoinNotes(coveredNote, "Trucks and excavators run on it too: see Fuel") : coveredNote;
                    provider.Supplies.Add(SupplyOf(fuel, shared ? $"{producer.Name} and vehicles" : producer.Name, impact, note, max).Supply);
                }
            }
            else if (IsSteamGenerator(producer.Building) && boilers.Count > 0)
            {
                // Generators on turbine shafts: what the boilers burn, water left out (it does not run out).
                provider.Note = JoinNotes(provider.Note, $"steam from {boilers.Count} boiler{(boilers.Count == 1 ? "" : "s")}");
                IEnumerable<ProductProto> fuels = boilers
                    .SelectMany(machine => machine.RecipesAssigned.AsEnumerable())
                    .Where(recipe => recipe.AllOutputs.AsEnumerable().Any(o => o.Product.Id == Ids.Products.SteamHi || o.Product.Id == Ids.Products.SteamSp))
                    .SelectMany(recipe => recipe.AllInputs.AsEnumerable().Select(input => input.Product))
                    .Where(product => product.IsStorable && product.Id.Value != "Product_Water")
                    .Distinct();
                List<string> steamImpact = new List<string> { "Boilers stop", "Less steam" }.Concat(impact.Skip(1)).ToList();
                foreach (ProductProto fuel in fuels)
                {
                    provider.Supplies.Add(SupplyOf(fuel, "boilers", covered ? new List<string> { "Boilers stop", "Less steam" } : steamImpact,
                        coveredNote, max).Supply);
                }
            }

            provider.Level = provider.Supplies.Select(s => s.Level).DefaultIfEmpty(VitalsLevel.Ok).Max();
            if (provider.Working < provider.Count)
            {
                // Generators standing still: red while demand is not met, otherwise worth a look.
                provider.Level = Worse(provider.Level, unmet ? VitalsLevel.Critical : VitalsLevel.Watch);
            }

            demand.Providers.Add(provider);
        }

        return demand;
    }

    private static bool MakesSteam(Machine machine) => machine.RecipesAssigned.AsEnumerable()
        .Any(recipe => recipe.AllOutputs.AsEnumerable().Any(o => o.Product.Id == Ids.Products.SteamHi || o.Product.Id == Ids.Products.SteamSp));

    /// <summary>A generator driven by a turbine shaft (the power generators), not one that burns a product or the sun.</summary>
    private bool IsSteamGenerator(string building) =>
        _protos is not null && _protos.All<ElectricityGeneratorFromMechPowerProto>().Any(proto => proto.Id.Value == building);

    #endregion

    #region Maintenance

    private IEnumerable<VitalsDemand> MaintenanceDemands()
    {
        List<MaintenanceDepot> depots = _entities.GetAllEntitiesOfType<MaintenanceDepot>().Where(d => d.IsConstructed).ToList();
        foreach (MaintenanceKind kind in _maintenance.Kinds.Where(k => k.NeededPerMonth > 0 || k.Capacity > 0))
        {
            VitalsRunOut runOut = MaintenanceRunOut(kind);
            var demand = new VitalsDemand
            {
                Area = "MAINTENANCE",
                Unit = "perMonth",
                Used = Math.Round(kind.NeededPerMonth, 2),
                Made = kind.ProducedLastMonth,
                Stock = new VitalsStock
                {
                    Product = kind.Product,
                    Name = kind.Name,
                    Now = kind.Stored,
                    Capacity = kind.Capacity > 0 ? kind.Capacity : (double?)null,
                    Level = runOut?.Level ?? (kind.Stored <= 0 && kind.NeededPerMonth > 0 ? VitalsLevel.Critical : VitalsLevel.Ok),
                    RealMinutesLeft = runOut?.RealMinutesLeft,
                },
            };

            var mine = depots
                .SelectMany(depot => Bindings(depot).Select(binding => (Depot: depot, Binding: binding)))
                .Where(x => x.Binding.Recipe.AllOutputs.AsEnumerable().Any(o => o.Product.Id.Value == kind.Product))
                .ToList();
            foreach (var group in mine.GroupBy(x => x.Depot.Prototype.Id.Value))
            {
                var list = group.ToList();
                List<MaintenanceDepot> units = list.Select(x => x.Depot).Distinct().ToList();
                string name = units[0].Prototype.Strings.Name.TranslatedString;
                var provider = new VitalsProvider
                {
                    Building = group.Key,
                    Name = name,
                    Count = units.Count,
                    // A depot waiting because the stock is full is doing its job, not stopped.
                    Working = units.Count(d => !d.IsPaused && (d.CurrentState == Machine.State.Working || d.CurrentState == Machine.State.OutputFull)),
                    Output = Math.Round(_maintenance.Depots.Where(d => units.Any(u => u.Id.Value == d.Id)).Sum(d => d.PerMonthNow), 2),
                    Max = Math.Round(units.Sum(d => Bindings(d).Where(b => b.Recipe.AllOutputs.AsEnumerable().Any(o => o.Product.Id.Value == kind.Product))
                        .Select(b => PerMonthAtFull(b, o => o.Id.Value == kind.Product)).DefaultIfEmpty(0).Max()), 2),
                };

                var impact = new List<string> { $"{name} slows down", $"{kind.Name} stock falls faster", "Machines and vehicles break down" };
                foreach (ProductProto input in list.SelectMany(x => x.Binding.Recipe.AllInputs.AsEnumerable()).Select(i => i.Product)
                    .Where(p => p.IsStorable).Distinct())
                {
                    provider.Supplies.Add(SupplyOf(input, $"{name}s", impact, null, VitalsLevel.Critical).Supply);
                }

                provider.Level = provider.Supplies.Select(s => s.Level).DefaultIfEmpty(VitalsLevel.Ok).Max();
                int idle = units.Count(d => !d.IsPaused && d.CurrentState == Machine.State.OutputFull);
                if (idle > 0)
                {
                    provider.Note = idle == units.Count ? $"idle: {kind.Name} stock full" : $"{idle} idle: {kind.Name} stock full";
                }

                demand.Providers.Add(provider);
                demand.Available += provider.Max;
            }

            yield return demand;
        }
    }

    /// <summary>A maintenance tier's stock run-out, as the row works it out; null while it is near full or not used.</summary>
    private VitalsRunOut MaintenanceRunOut(MaintenanceKind kind)
    {
        if (kind.Stored <= 0 || (kind.Capacity > 0 && kind.Stored >= kind.Capacity * 0.9) || (kind.NeededPerMonth <= 0 && kind.ConsumedLastMonth <= 0))
        {
            return null;
        }

        return StockRunOut($"{kind.Name} stock", "units", kind.Stored,
            Series($"maintenance.{kind.Product}.produced"), Series($"maintenance.{kind.Product}.consumed"),
            Series($"maintenance.{kind.Product}.stock"));
    }

    #endregion

    #region Fuel

    private HashSet<ProductProto> VehicleFuels() => new HashSet<ProductProto>(_entities.GetAllEntitiesOfType<Vehicle>()
        .Where(vehicle => vehicle.FuelTank.HasValue)
        .Select(vehicle => vehicle.FuelTank.Value.Proto.Product));

    /// <summary>
    /// One chain per fuel the vehicles burn: they take it from any fuel station or storage that offers it, and the
    /// stations send their own trucks to refuel excavators.
    /// </summary>
    private IEnumerable<VitalsDemand> FuelDemands()
    {
        List<Vehicle> vehicles = _entities.GetAllEntitiesOfType<Vehicle>().Where(vehicle => vehicle.FuelTank.HasValue).ToList();
        List<FuelStation> stations = _entities.GetAllEntitiesOfType<FuelStation>().Where(station => station.IsConstructed).ToList();
        HashSet<ProductProto> generatorFuels = new HashSet<ProductProto>(_entities.GetAllEntitiesOfType<ElectricityGeneratorFromProduct>()
            .Where(generator => generator.IsConstructed)
            .Select(generator => generator.Prototype.InputProduct.Product));

        foreach (var byFuel in vehicles.GroupBy(vehicle => vehicle.FuelTank.Value.Proto.Product))
        {
            ProductProto fuel = byFuel.Key;
            List<FuelStation> mine = stations.Where(station => station.FuelProto == fuel).ToList();
            bool shared = generatorFuels.Contains(fuel);
            var impact = new List<string>();
            if (mine.Count > 0)
            {
                impact.Add("Fuel stations run dry");
            }

            impact.Add("Trucks and excavators stop");
            impact.Add("Nothing is delivered or mined");
            (VitalsSupply supply, VitalsRunOut runOut) = SupplyOf(fuel, shared ? "Vehicles and diesel generators" : "Vehicles", impact,
                shared ? "The diesel generators run on it too: see Power" : null, VitalsLevel.Critical);
            if (runOut is not null)
            {
                _fuelRunOuts.Add(runOut);
            }

            int count = byFuel.Count();
            var provider = mine.Count > 0
                ? new VitalsProvider
                {
                    Building = mine[0].Prototype.Id.Value,
                    Name = mine[0].Prototype.Strings.Name.TranslatedString,
                    Count = mine.Count,
                    Working = mine.Count(station => !station.IsPaused),
                    Output = supply.UsedPerMonth,
                    Note = $"refuels {count} vehicles",
                }
                : new VitalsProvider { Name = "Storages", Output = supply.UsedPerMonth, Note = $"no fuel station: {count} vehicles refuel at storages" };
            provider.Supplies.Add(supply);
            provider.Level = supply.Level;

            yield return new VitalsDemand
            {
                Area = "FUEL",
                Unit = "perMonth",
                Used = supply.UsedPerMonth,
                Made = supply.MadePerMonth,
                Stock = new VitalsStock
                {
                    Product = fuel.Id.Value,
                    Name = fuel.Strings.Name.TranslatedString,
                    Now = supply.Stored,
                    Level = supply.Level,
                    RealMinutesLeft = supply.RealMinutesLeft,
                },
                Providers = new List<VitalsProvider> { provider },
            };
        }
    }

    private VitalsRow Fuel()
    {
        List<VitalsDemand> fuels = Demands().Where(demand => demand.Area == "FUEL").ToList();
        if (fuels.Count == 0)
        {
            return new VitalsRow("FUEL", VitalsLevel.Ok, "no vehicles burn fuel", "nothing to check");
        }

        List<VitalsSupply> supplies = fuels.SelectMany(d => d.Providers).SelectMany(p => p.Supplies).ToList();
        string status = string.Join("; ", supplies.Select(s => $"vehicles use {Format(s.UsedPerMonth)}/month of {s.Name}, {Format(s.MadePerMonth)} made"));
        string why = string.Join(" · ", supplies.Select(s => $"{s.Name} {Format(s.Stored)}, {RunsOut(s)}"));
        VitalsLevel now = supplies.Any(s => s.Stored <= 0 && !s.FedStraight) ? VitalsLevel.Critical : VitalsLevel.Ok;
        return RunOutRules.Apply(new VitalsRow("FUEL", now, status, why), RunOutRules.Worst(_fuelRunOuts));
    }

    #endregion

    #region Food

    /// <summary>
    /// The food market's supplies are the food groups, not the foods: people spread over the groups on sale, and within
    /// a group over the foods in stock (Settlement.feedPopsFromCategories). A food running out only moves its eaters to
    /// the others in its group; a group running out loses its health bonus and sends its people to the other groups.
    /// </summary>
    private VitalsDemand FoodDemand()
    {
        List<FoodBalance> foods = Foods();
        if (foods.Count == 0)
        {
            return null;
        }

        List<string> groupIds = foods.Select(food => food.Category).Distinct().ToList();
        var market = new VitalsProvider
        {
            Name = "Food market",
            Count = _settlements.Count(settlement => settlement.Population > 0),
            Output = Math.Round(foods.Sum(food => food.Eaten), 2),
            Note = $"feeds {_population.Population} people",
        };
        market.Working = market.Count;

        foreach (IGrouping<string, FoodBalance> group in foods.GroupBy(food => food.Category))
        {
            market.Supplies.Add(FoodGroup(group.Key, group.ToList(), groupIds));
        }

        market.Supplies = market.Supplies.OrderByDescending(s => s.Level).ThenBy(s => s.RealMinutesLeft ?? double.MaxValue).ToList();
        market.Level = market.Supplies.Select(s => s.Level).DefaultIfEmpty(VitalsLevel.Ok).Max();
        return new VitalsDemand
        {
            Area = "FOOD",
            Unit = "perMonth",
            Used = market.Output,
            Made = Math.Round(foods.Where(food => food.Eaten > 0).Sum(food => food.Average), 2),
            Stock = new VitalsStock
            {
                Product = "",
                Name = "Food",
                Now = foods.Sum(food => food.Stored),
                Text = $"{_population.MonthsOfFood} months of food",
                Level = VitalsLevel.Ok,
            },
            Providers = new List<VitalsProvider> { market },
        };
    }

    private VitalsSupply FoodGroup(string category, List<FoodBalance> members, List<string> groupIds)
    {
        string name = GroupName(category);
        bool health = _healthGroups.Contains(category);
        double made = members.Sum(food => food.Average);
        double eaten = members.Sum(food => food.Eaten);
        double stored = members.Sum(food => food.Stored);
        double? months = eaten > made + 0.01 ? stored / (eaten - made) : (double?)null;
        double? minutes = months is double m ? Math.Round(_clock.RealMinutes(m), 1) : (double?)null;
        // Treats give no health: worth fixing, not a spiral.
        VitalsLevel max = health ? VitalsLevel.Critical : VitalsLevel.Watch;
        VitalsLevel level = stored <= 0 && eaten > 0 ? max : _clock.LevelOf(minutes, max);
        // Every food of the group has stopped coming in (its farms paused): worth a look however long the stock lasts.
        bool stopped = members.All(food => _foodProducts.TryGetValue(food.Product, out ProductProto p) && FixRules.AllStopped(MakersFor(p)));
        if (stopped && eaten > 0)
        {
            level = Worse(level, VitalsLevel.Watch);
        }

        string others = string.Join(" and ", groupIds.Where(id => id != category).Select(GroupName));
        var impact = new List<string> { $"No {name} on sale" };
        if (health)
        {
            impact.Add("−4% health a month");
        }

        if (others.Length > 0)
        {
            impact.Add($"Its people eat {others} instead");
        }

        var supply = new VitalsSupply
        {
            Product = category,
            Name = name,
            Level = level,
            UsedBy = !health ? "no health bonus" : members.Count == 1 ? $"health, {members[0].Name} only" : "health",
            MadePerMonth = Math.Round(made, 2),
            UsedPerMonth = Math.Round(eaten, 2),
            Stored = stored,
            RealMinutesLeft = minutes,
            Impact = impact,
            From = GroupChain(members.OrderByDescending(food => food.Eaten - food.Average).First()),
            Members = members.Select(food => new VitalsSupplyMember
            {
                Product = food.Product,
                Name = food.Name,
                MadePerMonth = food.Average,
                UsedPerMonth = food.Eaten,
                Stored = food.Stored,
            }).ToList(),
        };

        if (level != VitalsLevel.Ok)
        {
            // The food to make more of: the one furthest behind what is eaten of it.
            FoodBalance target = members.OrderByDescending(food => food.Eaten - food.Average).First();
            ProductProto product = _foodProducts.TryGetValue(target.Product, out ProductProto p) ? p : null;
            List<MakerState> makers = product is null ? new List<MakerState>() : MakersFor(product);
            supply.Cause = FixRules.CauseOf(makers, "eaten", made, eaten, stored);
            VitalsSupplyFix fix = product is null ? null : FixRules.Choose(makers, eaten - made, BuildWith(product));
            if (fix is not null)
            {
                fix.Product = target.Product;
                fix.ProductName = target.Name;
                supply.Fix = fix;
            }
        }

        return supply;
    }

    /// <summary>Where a group comes from: the chain of its food furthest behind, then that food ("Farm > Potato").</summary>
    private List<VitalsChainStep> GroupChain(FoodBalance food)
    {
        var chain = _foodProducts.TryGetValue(food.Product, out ProductProto product) ? ChainOf(product) ?? new List<VitalsChainStep>() : new List<VitalsChainStep>();
        chain.Add(new VitalsChainStep { Id = food.Product, Name = food.Name, Kind = VitalsChainKind.Product });
        return chain;
    }

    #endregion

    #region Supplies and fixes

    /// <summary>
    /// One product as a supply: last month's made and used (as on the Products page), the stock and its run-out, and the
    /// fix when it runs out. <paramref name="max"/> caps the level for a supply its end use covers.
    /// </summary>
    private (VitalsSupply Supply, VitalsRunOut RunOut) SupplyOf(ProductProto product, string usedBy, List<string> impact, string note, VitalsLevel max)
    {
        ProductBalance balance = BalanceOf(product);
        var supply = new VitalsSupply
        {
            Product = product.Id.Value,
            Name = product.Strings.Name.TranslatedString,
            UsedBy = usedBy,
            MadePerMonth = Math.Round(balance.LastMonthMade, 2),
            UsedPerMonth = Math.Round(balance.LastMonthUsed, 2),
            Stored = balance.Stored,
            Impact = impact,
            ImpactNote = note,
        };

        VitalsRunOut runOut = null;
        if (balance.Stored <= 0)
        {
            // No stock: fed straight from its maker by pipe or belt (oil from distillation to the boilers).
            bool keepsUp = !balance.IsUsed || (balance.LastMonthMade >= balance.LastMonthUsed * 0.95 && balance.YearMade >= balance.YearUsed * 0.95);
            supply.FedStraight = keepsUp && balance.IsUsed;
            supply.Level = keepsUp ? VitalsLevel.Ok : max;
        }
        else
        {
            ProductMonths months = _productMonths(product);
            runOut = StockRunOut($"{supply.Name} stock", "units", balance.Stored, months.Made, months.Used, months.Stored, max);
            supply.Level = runOut?.Level ?? VitalsLevel.Ok;
            supply.RealMinutesLeft = runOut?.RealMinutesLeft;
        }

        if (supply.Level != VitalsLevel.Ok)
        {
            List<MakerState> makers = MakersFor(product);
            supply.Cause = FixRules.CauseOf(makers, "used", balance.LastMonthMade, balance.LastMonthUsed, balance.Stored);
            supply.Fix = FixRules.Choose(makers, balance.LastMonthUsed - balance.LastMonthMade, BuildWith(product));
        }

        supply.From = ChainOf(product);
        return (supply, runOut);
    }

    /// <summary>The fix from the buildings that make it: machines with a recipe for it, and farms growing it.</summary>
    /// <summary>Every building that makes it, with its state: machines with a recipe for it, farms growing it.</summary>
    private List<MakerState> MakersFor(ProductProto product)
    {
        var makers = new List<MakerState>();
        foreach ((Machine machine, MachineRecipeBinding binding) in MakersOf(product))
        {
            string state = machine.CurrentState.ToString();
            ProductProto starved = state == "NotEnoughInput" ? StarvedInput(binding.Recipe) : null;
            makers.Add(new MakerState(machine.Prototype.Id.Value, machine.Prototype.Strings.Name.TranslatedString, state, machine.IsPaused,
                PerMonthAtFull(binding, p => p == product), starved?.Id.Value, starved?.Strings.Name.TranslatedString));
        }

        foreach (var farm in _farms.Farms.Where(f => f.Constructed && f.YieldPerYear.Any(y => y.Product == product.Id.Value)))
        {
            double perMonth = farm.YieldPerYear.Where(y => y.Product == product.Id.Value).Sum(y => y.Quantity) / 12.0;
            makers.Add(new MakerState(farm.Building, $"{farm.Name} ({product.Strings.Name.TranslatedString})", farm.State, farm.Paused, perMonth));
        }

        return makers;
    }

    /// <summary>A machine that could make it, for when nothing does yet.</summary>
    private (string Id, string Name)? BuildWith(ProductProto product)
    {
        MachineProto proto = _protos?.All<MachineProto>()
            .FirstOrDefault(machine => machine.Recipes.AsEnumerable().Any(recipe => recipe.AllOutputs.AsEnumerable().Any(o => o.Product == product)));
        return proto is null ? null : (proto.Id.Value, proto.Strings.Name.TranslatedString);
    }

    /// <summary>The input a starved machine is shortest of: the one with the least in stock.</summary>
    private ProductProto StarvedInput(RecipeProto recipe) => recipe.AllInputs.AsEnumerable()
        .Select(input => input.Product)
        .Where(product => product.IsStorable)
        .OrderBy(product => BalanceOf(product).Stored)
        .FirstOrDefault();

    /// <summary>Where it comes from: the main input of the recipe that makes it, then the building; farms for crops.</summary>
    private List<VitalsChainStep> ChainOf(ProductProto product)
    {
        var makers = MakersOf(product).ToList();
        if (makers.Count > 0)
        {
            (Machine machine, MachineRecipeBinding binding) = makers
                .Where(m => m.Machine.CurrentState == Machine.State.Working)
                .DefaultIfEmpty(makers[0])
                .First();
            var chain = new List<VitalsChainStep>();
            RecipeInput main = binding.Recipe.AllInputs.AsEnumerable()
                .Where(input => input.Product.IsStorable && input.Product.Id.Value != "Product_Water")
                .OrderByDescending(input => input.Quantity.Value)
                .FirstOrDefault();
            if (main is not null)
            {
                chain.Add(new VitalsChainStep { Id = main.Product.Id.Value, Name = main.Product.Strings.Name.TranslatedString, Kind = VitalsChainKind.Product });
            }

            chain.Add(new VitalsChainStep { Id = machine.Prototype.Id.Value, Name = machine.Prototype.Strings.Name.TranslatedString, Kind = VitalsChainKind.Building });
            return chain;
        }

        var farm = _farms.Farms.FirstOrDefault(f => f.Constructed && f.YieldPerYear.Any(y => y.Product == product.Id.Value));
        return farm is null ? null : new List<VitalsChainStep> { new VitalsChainStep { Id = farm.Building, Name = farm.Name, Kind = VitalsChainKind.Building } };
    }

    /// <summary>The constructed machines with a recipe for it assigned, and that recipe.</summary>
    private IEnumerable<(Machine Machine, MachineRecipeBinding Binding)> MakersOf(ProductProto product)
    {
        if (_makers is null)
        {
            _makers = new Dictionary<ProductProto, List<(Machine, MachineRecipeBinding)>>();
            foreach (Machine machine in _entities.GetAllEntitiesOfType<Machine>().Where(m => m.IsConstructed).OrderBy(m => m.Id.Value))
            {
                foreach (MachineRecipeBinding binding in Bindings(machine))
                {
                    foreach (ProductProto output in binding.Recipe.AllOutputs.AsEnumerable().Select(o => o.Product).Distinct())
                    {
                        if (!_makers.TryGetValue(output, out var list))
                        {
                            list = new List<(Machine, MachineRecipeBinding)>();
                            _makers[output] = list;
                        }

                        list.Add((machine, binding));
                    }
                }
            }
        }

        return _makers.TryGetValue(product, out var makers) ? makers : Enumerable.Empty<(Machine, MachineRecipeBinding)>();
    }

    /// <summary>The machine's recipe bindings for the recipes the player assigned.</summary>
    private static IEnumerable<MachineRecipeBinding> Bindings(Machine machine)
    {
        var assigned = new HashSet<RecipeProto>(machine.RecipesAssigned.AsEnumerable());
        return machine.Prototype.RecipeBindings.AsEnumerable().Where(binding => assigned.Contains(binding.Recipe));
    }

    /// <summary>What one run of the binding makes of the products that match, times the runs in a game month.</summary>
    private static double PerMonthAtFull(MachineRecipeBinding binding, Func<ProductProto, bool> product) =>
        binding.Duration.Ticks <= 0
            ? 0
            : binding.Recipe.AllOutputs.AsEnumerable().Where(o => product(o.Product)).Sum(o => o.Quantity.Value)
                * (double)Duration.OneMonth.Ticks / binding.Duration.Ticks;

    private static string RunsOut(VitalsSupply supply) =>
        supply.Stored <= 0 ? (supply.FedStraight ? "fed straight through" : "EMPTY")
        : supply.RealMinutesLeft is double minutes ? $"empty in {RunOutRules.FormatMinutes(minutes)}" : "holds";

    private static string JoinNotes(string a, string b) => a is null ? b : b is null ? a : $"{a}. {b}";

    #endregion
}

using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain;
using Foreman.Application.Domain.Maintenance;
using Foreman.Application.Domain.Network;
using Foreman.Application.Domain.Power;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Machines;
using Foreman.Application.Vitals;
using Mafi;
using Mafi.Base;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Core.Buildings.Farms;
using Mafi.Core.Buildings.FuelStations;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Buildings.Storages;
using Mafi.Collections;
using Mafi.Core.Entities;
using Mafi.Core.Entities.Dynamic;
using Mafi.Core.Entities.Static;
using Mafi.Core.Factory;
using Mafi.Core.Factory.ElectricPower;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.NuclearReactors;
using Mafi.Core.Factory.Recipes;
using Mafi.Core.Maintenance;
using Mafi.Core.Ports;
using Mafi.Core.Ports.Io;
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
    private readonly Dictionary<ProductProto, List<(MakerState State, MachineRecipeBinding? Binding, bool RainFed, bool Observed)>> _makerEntries =
        new Dictionary<ProductProto, List<(MakerState State, MachineRecipeBinding? Binding, bool RainFed, bool Observed)>>();
    private EntityProductFlowTracker _flow;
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
        .SelectMany(provider => provider.Supplies.Select(supply => supply.Level).Append(provider.Level))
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
            // Each generator as a maker of power: paused by the player, or off for want of workers or maintenance.
            var generators = new List<MakerState>();
            if (built.TryGetValue(producer.Building, out List<IElectricityGeneratingEntity> units))
            {
                provider.Count = Math.Max(units.Count, producer.Count);
                provider.Working = units.Count(unit => unit.IsEnabled);
                generators = units
                    .Select(unit => new MakerState(producer.Building, producer.Name, unit.IsEnabled ? "Working" : unit.IsPaused ? "Paused" : "NotRunning", unit.IsPaused, 0,
                        entityId: unit.Id.Value))
                    .ToList();
                provider.Entities = FixRules.EntitiesOf(generators);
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
                    provider.Supplies.Add(SupplyOf(fuel, shared ? $"{producer.Name} and vehicles" : producer.Name, impact, note, max,
                        mine.OfType<IEntityWithPorts>().ToList(), $"{producer.Name}s").Supply);
                }
            }
            else if (IsSteamGenerator(producer.Building))
            {
                // Generators on turbine shafts run on what the turbines take in: steam from boilers or reactors, or a
                // fuel a turbine burns itself. Whatever makes the steam is that supply's own chain.
                List<MechPowerGeneratorFromProduct> turbines = TurbinesFor(producer.Building);
                foreach (IGrouping<ProductProto, MechPowerGeneratorFromProduct> input in turbines.GroupBy(t => t.Prototype.ConsumedProduct.Product))
                {
                    VitalsSupply supply = SupplyOf(input.Key, "turbines", impact, coveredNote, max, input.Cast<IEntityWithPorts>().ToList(), "turbines").Supply;
                    if (!input.Key.IsStorable)
                    {
                        LastsAsItsMakersInputs(supply, input.Key, max);
                        TurbinesShortOf(supply, producer.Building, input.Key);
                    }

                    provider.Supplies.Add(supply);
                }
            }

            provider.Level = provider.Supplies.Select(s => s.Level).DefaultIfEmpty(VitalsLevel.Ok).Max();
            if (provider.Working < provider.Count)
            {
                // Generators standing still: red while demand is not met. Otherwise the Power rule's total decides
                // (agreed 2026-12-26): they are not needed, so a note with why and what to do, not a warning.
                if (unmet)
                {
                    provider.Level = Worse(provider.Level, VitalsLevel.Critical);
                }

                provider.Cause = FixRules.CauseOf(generators, "used", 0, 0, 1);
                provider.Fix = FixRules.Choose(generators, 0, null);
                double missing = Math.Max(peak, grid.DemandKw) - available;
                provider.Impact = unmet && missing > 0
                    ? new List<string> { $"Power {FormatPower(missing)} short", "Machines slow down" }
                    : new List<string> { "Less power to spare", "A peak in demand can leave machines short" };
            }

            demand.Providers.Add(provider);
        }

        return demand;
    }

    /// <summary>
    /// What the turbines run on, judged where it shows (<see cref="PowerRules.FeedLevel"/>): when the turbines driving
    /// these generators were short of it last month and power depends on them, the card takes the Power level with that
    /// cause, and the fix from what makes it (unpause the boilers).
    /// </summary>
    private void TurbinesShortOf(VitalsSupply supply, string generator, ProductProto product)
    {
        double missing = (_power.Shafts ?? new List<ShaftInfo>())
            .Where(shaft => shaft.Generators.Any(g => g.Building == generator))
            .SelectMany(shaft => shaft.Turbines)
            .Where(turbine => !turbine.Paused && turbine.Input.Split(new[] { ", " }, StringSplitOptions.None).Contains(product.Id.Value))
            .Select(turbine => turbine.LastMonth?.MissingInput ?? 0)
            .DefaultIfEmpty(0)
            .Max();
        VitalsLevel level = PowerRules.FeedLevel(missing, PowerJudgementNow()?.Level ?? VitalsLevel.Ok, SporadicMissingPct);
        if (level <= supply.Level)
        {
            return;
        }

        supply.Level = level;
        supply.Cause = $"turbines short of {supply.Name} {Format(missing)}% of last month, and power depends on them";
        supply.Fix = FixRules.Choose(MakersFor(product), Math.Max(0, supply.UsedPerMonth - supply.MadePerMonth), BuildWith(product),
            consumersStarved: true, PlacedFor(product)) ?? supply.Fix;
    }

    /// <summary>The constructed turbines on the shafts that drive generators of this kind.</summary>
    private List<MechPowerGeneratorFromProduct> TurbinesFor(string generator)
    {
        var ids = new HashSet<int>((_power.Shafts ?? new List<ShaftInfo>())
            .Where(shaft => shaft.Generators.Any(g => g.Building == generator))
            .SelectMany(shaft => shaft.Turbines.Select(t => t.Id)));
        return _entities.GetAllEntitiesOfType<MechPowerGeneratorFromProduct>()
            .Where(turbine => turbine.IsConstructed && ids.Contains(turbine.Id.Value))
            .ToList();
    }

    /// <summary>
    /// A supply that is not stored (steam) lasts as long as what its makers burn: Coal for the boilers, fuel for a
    /// reactor. The input closest to running out, when it is worse than the supply itself, gives the supply its level,
    /// run-out, cause and fix, so a boiler fuel running low shows on the steam the generators run on.
    /// </summary>
    private void LastsAsItsMakersInputs(VitalsSupply supply, ProductProto product, VitalsLevel max)
    {
        VitalsSupply worst = null;
        ProductProto worstInput = null;
        string startsAt = null;
        string makersText = null;
        foreach ((ProductProto input, List<IEntityWithPorts> makers) in MakerInputs(product))
        {
            // Sporadic makers (boilers that burn by-products as they come) are not relied on: the Power rule judges
            // them (a note when not needed, Critical when it depends on them), so their fuel does not set the level.
            if (makers.All(IsSporadic))
            {
                continue;
            }

            (VitalsSupply inputSupply, VitalsRunOut inputRunOut) = SupplyOf(input, supply.UsedBy, supply.Impact, null, max, makers, Plural(makers));
            if (worst is null || inputSupply.Level > worst.Level
                || (inputSupply.Level == worst.Level && (inputSupply.RealMinutesLeft ?? double.MaxValue) < (worst.RealMinutesLeft ?? double.MaxValue)))
            {
                worst = inputSupply;
                worstInput = input;
                startsAt = inputRunOut?.StartsAt;
                makersText = $"{makers.Count} {Plural(makers)}";
            }
        }

        if (worst is null)
        {
            return;
        }

        // The whole grid is the Power rule's; this is one fuel running out: the plants that keep going without it (and
        // the fuels that come from the same place) may still meet the peak.
        VitalsLevel level = worst.Level;
        (VitalsLevel Max, double KeepsKw, double PeakKw)? cover = FuelCover(worstInput, startsAt);
        if (cover is { } c && c.Max < level)
        {
            level = c.Max;
            supply.Impact = new List<string> { $"{worst.Name} for {makersText} stops", "Less steam to spare" };
            supply.ImpactNote = $"The plants that keep going without it give {FormatPower(c.KeepsKw)} against a peak of {FormatPower(c.PeakKw)}";
        }

        if (level <= supply.Level)
        {
            return;
        }

        supply.Level = level;
        supply.RealMinutesLeft = worst.RealMinutesLeft;
        supply.RunOutText = worst.RunOutText;
        string left = worst.RealMinutesLeft is double minutes ? $"empty in {RunOutRules.FormatMinutes(minutes)}" : worst.Stored <= 0 ? "empty" : null;
        supply.Cause = $"{worst.Name} for {makersText}: {JoinWith(", ", Uncapital(worst.Cause), left) ?? "running short"}";
        supply.Fix = worst.Fix;
        if (supply.Fix is not null && supply.Fix.Product is null)
        {
            supply.Fix.Product = worst.Product;
            supply.Fix.ProductName = worst.Name;
        }
    }

    /// <summary>
    /// The most a fuel running out can make the power supply (<see cref="PowerRules.FuelMax"/>), with what the steady
    /// plants that keep going give and the peak; null before the Power rule has its samples.
    /// </summary>
    private (VitalsLevel Max, double KeepsKw, double PeakKw)? FuelCover(ProductProto fuel, string startsAt)
    {
        PowerJudgementNow();
        if (_powerPlants is null || _power.Recent is null)
        {
            return null;
        }

        var upstream = new Dictionary<string, IReadOnlyCollection<string>>();
        foreach (string name in _powerPlants.Where(plant => plant.Fuels is not null).SelectMany(plant => plant.Fuels).SelectMany(fuels => fuels).Distinct())
        {
            upstream[name] = _fuelProducts.TryGetValue(name, out ProductProto product) ? Upstream(product) : new HashSet<string>();
        }

        HashSet<string> lost = PowerRules.LostTogether(fuel.Strings.Name.TranslatedString, startsAt, upstream);
        double peak = Math.Max(_power.Grid?.DemandKw ?? 0, _power.Recent.DemandMaxKw);
        return (PowerRules.FuelMax(_powerPlants, lost, peak), PowerRules.KeepsGoingKw(_powerPlants, lost), peak);
    }

    // Each fuel a plant burns, by name, for Upstream.
    private readonly Dictionary<string, ProductProto> _fuelProducts = new Dictionary<string, ProductProto>();

    /// <summary>
    /// What a shaft's turbines run on: one entry per boiler or reactor that feeds them (followed back through the pipes),
    /// each with the fuels it can burn; a turbine that burns a stored product itself is its own entry.
    /// </summary>
    private List<IReadOnlyCollection<string>> ShaftFuels(ShaftInfo shaft)
    {
        var ids = new HashSet<int>(shaft.Turbines.Where(turbine => !turbine.Paused).Select(turbine => turbine.Id));
        Dictionary<int, Machine> machines = _entities.GetAllEntitiesOfType<Machine>()
            .Where(machine => machine.IsConstructed && !machine.IsPaused)
            .ToDictionary(machine => machine.Id.Value);
        Dictionary<int, NuclearReactor> reactors = _entities.GetAllEntitiesOfType<NuclearReactor>()
            .Where(reactor => reactor.IsConstructed && !reactor.IsPaused)
            .ToDictionary(reactor => reactor.Id.Value);
        var fuels = new List<IReadOnlyCollection<string>>();
        var seen = new HashSet<int>();
        foreach (MechPowerGeneratorFromProduct turbine in _entities.GetAllEntitiesOfType<MechPowerGeneratorFromProduct>()
            .Where(turbine => turbine.IsConstructed && ids.Contains(turbine.Id.Value)))
        {
            ProductProto steam = turbine.Prototype.ConsumedProduct.Product;
            if (steam.IsStorable)
            {
                fuels.Add(FuelNames(new[] { steam }));
                continue;
            }

            foreach (IoPort port in turbine.Ports.AsEnumerable().Where(port => port.Type == IoPortType.Input))
            {
                foreach (LinkEnd end in NetworkApi.Follow(port, forward: false).Where(end => seen.Add(end.Id)))
                {
                    if (machines.TryGetValue(end.Id, out Machine machine))
                    {
                        List<ProductProto> burns = machine.RecipesAssigned.AsEnumerable()
                            .Where(recipe => recipe.AllOutputs.AsEnumerable().Any(output => output.Product == steam))
                            .SelectMany(recipe => recipe.AllInputs.AsEnumerable().Select(input => input.Product))
                            .Where(product => product.IsStorable && product.Id.Value != "Product_Water")
                            .Distinct()
                            .ToList();
                        if (burns.Count > 0 || machine.RecipesAssigned.AsEnumerable().Any(recipe => recipe.AllOutputs.AsEnumerable().Any(output => output.Product == steam)))
                        {
                            fuels.Add(FuelNames(burns));
                        }
                    }
                    else if (reactors.TryGetValue(end.Id, out NuclearReactor reactor))
                    {
                        fuels.Add(FuelNames(reactor.AllowedFuel.AsEnumerable().Select(fuel => fuel.FuelInProto)));
                    }
                }
            }
        }

        return fuels;
    }

    private HashSet<string> FuelNames(IEnumerable<ProductProto> products)
    {
        var names = new HashSet<string>();
        foreach (ProductProto product in products)
        {
            string name = product.Strings.Name.TranslatedString;
            _fuelProducts[name] = product;
            names.Add(name);
        }

        return names;
    }

    /// <summary>The products up a fuel's chain: its makers' stored inputs, and theirs, up to <see cref="ChainRules.MaxDepth"/> links.</summary>
    private HashSet<string> Upstream(ProductProto product)
    {
        var found = new HashSet<string>();
        var level = new List<ProductProto> { product };
        var visited = new HashSet<ProductProto> { product };
        for (int depth = 0; depth < ChainRules.MaxDepth && level.Count > 0; depth++)
        {
            var next = new List<ProductProto>();
            foreach (ProductProto item in level)
            {
                foreach (RecipeInput input in MakersOf(item).SelectMany(maker => maker.Binding.Recipe.AllInputs.AsEnumerable()))
                {
                    if (input.Product.IsStorable && input.Product.Id.Value != "Product_Water" && visited.Add(input.Product))
                    {
                        found.Add(input.Product.Strings.Name.TranslatedString);
                        next.Add(input.Product);
                    }
                }
            }

            level = next;
        }

        return found;
    }

    /// <summary>
    /// A machine that was short of input for <see cref="SporadicMissingPct"/>% or more of last month: it runs as its
    /// input comes, so it cannot be relied on (the same test as for a shaft's turbines).
    /// </summary>
    private static bool IsSporadic(IEntityWithPorts maker) =>
        maker is Machine machine && LastMonth(machine) is Productivity lastMonth && lastMonth.MissingInput >= SporadicMissingPct;

    /// <summary>
    /// A machine's last full month (working, missing input, full output, cannot work, in % of the time not paused); null
    /// before its first, and for a month paused throughout, whose states say nothing (as before 0.8.9 counted it).
    /// </summary>
    private static Productivity LastMonth(Machine machine)
    {
        Productivity? month = machine.ProductivityCounterHistory.LastMonth();
        return month != null && !MachineTime.PausedThroughout(month.Paused) ? month : null;
    }

    /// <summary>What the buildings that make it burn, each with the makers that take it in: stored inputs only, water left out (it does not run out).</summary>
    private List<(ProductProto Input, List<IEntityWithPorts> Makers)> MakerInputs(ProductProto product)
    {
        var inputs = new Dictionary<ProductProto, List<IEntityWithPorts>>();
        void Add(ProductProto input, IEntityWithPorts maker)
        {
            if (!input.IsStorable || input.Id.Value == "Product_Water")
            {
                return;
            }

            if (!inputs.TryGetValue(input, out List<IEntityWithPorts> makers))
            {
                makers = new List<IEntityWithPorts>();
                inputs[input] = makers;
            }

            if (!makers.Contains(maker))
            {
                makers.Add(maker);
            }
        }

        foreach ((Machine machine, MachineRecipeBinding binding) in MakersOf(product).Where(m => !m.Machine.IsPaused))
        {
            foreach (RecipeInput input in binding.Recipe.AllInputs.AsEnumerable())
            {
                Add(input.Product, machine);
            }
        }

        foreach (NuclearReactor reactor in ReactorsMaking(product).Where(r => !r.IsPaused))
        {
            foreach (NuclearReactorProto.FuelData fuel in reactor.AllowedFuel.AsEnumerable())
            {
                Add(fuel.FuelInProto, reactor);
            }
        }

        return inputs.Select(pair => (pair.Key, pair.Value)).ToList();
    }

    private IEnumerable<NuclearReactor> ReactorsMaking(ProductProto product) => _entities.GetAllEntitiesOfType<NuclearReactor>()
        .Where(reactor => reactor.IsConstructed && reactor.Prototype.SteamOutPerPowerLevel.Product == product);

    /// <summary>"boilers" from the kind most of them are, as the player names them: the prototype name with an s.</summary>
    private static string Plural(List<IEntityWithPorts> makers)
    {
        string name = makers.GroupBy(m => m.Prototype).OrderByDescending(g => g.Count()).First().Key.Strings.Name.TranslatedString;
        return makers.Count == 1 ? name : $"{name}s";
    }

    private static string Uncapital(string text) => string.IsNullOrEmpty(text) ? text : char.ToLowerInvariant(text[0]) + text.Substring(1);

    private static string JoinWith(string separator, params string[] parts)
    {
        string[] present = parts.Where(p => !string.IsNullOrEmpty(p)).ToArray();
        return present.Length == 0 ? null : string.Join(separator, present);
    }

    /// <summary>A generator driven by a turbine shaft (the power generators), not one that burns a product or the sun.</summary>
    private bool IsSteamGenerator(string building) =>
        _protos is not null && _protos.All<ElectricityGeneratorFromMechPowerProto>().Any(proto => proto.Id.Value == building);

    /// <summary>A generator that burns a product (diesel generators), as <see cref="FuelGenerators"/> counts them.</summary>
    private bool IsFuelGenerator(string building) =>
        _entities.GetAllEntitiesOfType<ElectricityGeneratorFromProduct>().Any(generator => generator.Prototype.Id.Value == building);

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
                    // A depot whose output is full waits for room in the stock: idle, not blocked.
                    Entities = units.Select(d => new VitalsEntity
                    {
                        Id = d.Id.Value,
                        State = !d.IsPaused && d.CurrentState == Machine.State.OutputFull
                            ? "Idle: the stock is full"
                            : FixRules.StateText(new MakerState(group.Key, name, d.CurrentState.ToString(), d.IsPaused, 0)),
                    }).ToList(),
                };

                var impact = new List<string> { $"{name} slows down", $"{kind.Name} stock falls faster", "Machines and vehicles break down" };
                foreach (ProductProto input in list.SelectMany(x => x.Binding.Recipe.AllInputs.AsEnumerable()).Select(i => i.Product)
                    .Where(p => p.IsStorable).Distinct())
                {
                    provider.Supplies.Add(SupplyOf(input, $"{name}s", impact, null, VitalsLevel.Critical,
                        units.Cast<IEntityWithPorts>().ToList(), $"{name}s").Supply);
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

            // The depots make nothing because the stock is full: not a shortage.
            List<MaintenanceDepot> running = mine.Select(x => x.Depot).Distinct().Where(d => !d.IsPaused).ToList();
            demand.Waiting = running.Count > 0 && running.All(d => d.CurrentState == Machine.State.OutputFull);

            yield return demand;
        }
    }

    /// <summary>
    /// A maintenance tier's stock run-out, as the row works it out; null while it is empty or not used, and while it is
    /// near full with no depots to read (the trend of a full stock is not an alert).
    /// </summary>
    private VitalsRunOut MaintenanceRunOut(MaintenanceKind kind)
    {
        if (kind.Stored <= 0 || (kind.NeededPerMonth <= 0 && kind.ConsumedLastMonth <= 0))
        {
            return null;
        }

        return MaintenanceChainRunOut(kind, $"{kind.Name} stock", Series($"maintenance.{kind.Product}.produced"),
            Series($"maintenance.{kind.Product}.consumed"), Series($"maintenance.{kind.Product}.stock"));
    }

    #endregion

    #region Fuel

    /// <summary>
    /// The generators that burn a product (diesel generators): their capacity now (switched-off ones read 0, as in the
    /// game) and one part per kind for the Power row, e.g. "3 Diesel generators, if they get Diesel".
    /// </summary>
    private (double Kw, List<string> Parts) FuelGenerators()
    {
        var parts = new List<string>();
        double kw = 0;
        foreach (var kind in _entities.GetAllEntitiesOfType<ElectricityGeneratorFromProduct>()
            .Where(generator => generator.IsConstructed)
            .GroupBy(generator => generator.Prototype.Id.Value))
        {
            ProducerInfo producer = _power.Producers.FirstOrDefault(p => p.Building == kind.Key);
            if (producer is null || producer.CapacityKw <= 0)
            {
                continue;
            }

            int count = kind.Count();
            string name = kind.First().Prototype.Strings.Name.TranslatedString;
            string fuel = kind.First().Prototype.InputProduct.Product.Strings.Name.TranslatedString;
            kw += producer.CapacityKw;
            parts.Add($"{count} {name}{(count == 1 ? "" : "s")}, if they get {fuel}");
        }

        return (kw, parts);
    }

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
                    Entities = mine.Select(station => new VitalsEntity { Id = station.Id.Value, State = station.IsPaused ? "Paused" : "Working" }).ToList(),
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
                Waiting = FixRules.AllWaitingForRoom(MakersFor(fuel)),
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
        string status = string.Join("; ", supplies.Select(s => $"{s.UsedBy.ToLowerInvariant()} burn {Format(s.UsedPerMonth)}/month of {s.Name}, {Format(s.MadePerMonth)} made"));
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
        (int markets, int open) = FoodMarkets();
        var market = new VitalsProvider
        {
            Name = "Food market",
            Count = markets,
            Working = open,
            Output = Math.Round(foods.Sum(food => food.Eaten), 2),
            Note = markets > 0 && open == 0 ? $"all {markets} paused: nobody gets the food in storage"
                : open < markets ? $"{markets - open} of {markets} paused; feeds {_population.Population} people"
                : $"feeds {_population.Population} people",
        };
        List<MakerState> marketStates = _entities.GetAllEntitiesOfType<SettlementFoodModule>().Where(m => m.IsConstructed)
            .Select(m => new MakerState(m.Prototype.Id.Value, m.Prototype.Strings.Name.TranslatedString, m.IsPaused ? "Paused" : "Working", m.IsPaused, 0,
                entityId: m.Id.Value))
            .ToList();
        market.Entities = FixRules.EntitiesOf(marketStates);
        if (markets > 0 && open == 0)
        {
            // Every market paused: the food is there but nobody can get it. The fix is the same rule as paused makers.
            List<MakerState> states = marketStates;
            market.Building = states.Count > 0 ? states[0].Building : "";
            market.Name = states.Count > 0 ? states[0].Name : market.Name;
            market.Cause = $"{market.Name} ({markets} of {markets}) paused: people cannot get the food";
            market.Fix = FixRules.Choose(states, 0, null);
        }

        foreach (IGrouping<string, FoodBalance> group in foods.GroupBy(food => food.Category))
        {
            market.Supplies.Add(FoodGroup(group.Key, group.ToList(), groupIds));
        }

        market.Supplies = market.Supplies.OrderByDescending(s => s.Level).ThenBy(s => s.RealMinutesLeft ?? double.MaxValue).ToList();
        market.Level = markets > 0 && open == 0 ? VitalsLevel.Critical : market.Supplies.Select(s => s.Level).DefaultIfEmpty(VitalsLevel.Ok).Max();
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
                Level = FoodRunOut()?.Level ?? VitalsLevel.Ok,
                RealMinutesLeft = FoodRunOut()?.RealMinutesLeft,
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
        // The run-out in months of food, so foods that feed more per unit weigh more (Potato and Corn add up).
        double madeMonths = members.Sum(food => food.Average * MonthsPerUnitOf(food.Product));
        double eatenMonths = members.Sum(food => food.Eaten * MonthsPerUnitOf(food.Product));
        double storedMonths = members.Sum(food => food.Stored * MonthsPerUnitOf(food.Product));
        double? months = eatenMonths > madeMonths + 1e-6 ? storedMonths / (eatenMonths - madeMonths)
            : eaten > made + 0.01 && eatenMonths <= 0 ? stored / (eaten - made)
            : (double?)null;
        double? minutes = months is double m ? Math.Round(_clock.RealMinutes(m), 1) : (double?)null;
        // One group running short costs its health bonus, and its people eat the other groups: worth a look, never a
        // spiral on its own. Only all food together (the Food row) can go critical.
        VitalsLevel max = VitalsLevel.Watch;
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
            // A farm planted but not harvested yet: say what it will add, without counting it as made.
            double farms = members.Sum(food => food.FarmAverage);
            if (FoodRules.NotHarvestedYet(farms, made) is double coming)
            {
                supply.Cause = (supply.Cause is null ? "" : supply.Cause + "; ") + $"farms planted will add {Format(coming)}/month once they harvest";
            }
            VitalsSupplyFix fix = product is null ? null : FixRules.Choose(makers, eaten - made, BuildWith(product), irrigatedFarm: IrrigatedFarm());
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
    /// fix when it runs out. <paramref name="max"/> caps the level for a supply its end use covers. <paramref name="consumers"/>
    /// are the buildings that take it in, for the storage fixes; null for vehicles, which refuel at any storage.
    /// </summary>
    private (VitalsSupply Supply, VitalsRunOut RunOut) SupplyOf(ProductProto product, string usedBy, List<string> impact, string note, VitalsLevel max,
        IReadOnlyList<IEntityWithPorts> consumers = null, string consumerName = null)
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
        if (FlowRules.IsFlow(product.IsStorable, balance.Stored))
        {
            // No stock to judge: fed straight from its maker by pipe or belt (oil from distillation to the boilers), or
            // one the game cannot store (steam: what sits in the pipes is not a stock). Steam running short shows at the
            // turbines, which the Power rule judges.
            bool keepsUp = FlowRules.KeepsUp(product.IsStorable, balance.IsUsed, balance.LastMonthMade, balance.LastMonthUsed, balance.YearMade, balance.YearUsed);
            supply.FedStraight = keepsUp && balance.IsUsed;
            supply.Level = keepsUp ? VitalsLevel.Ok : max;
        }
        else
        {
            ProductMonths months = _productMonths(product);
            runOut = SupplyRunOut(product, $"{supply.Name} stock", balance.Stored, months, max);
            supply.Level = runOut?.Level ?? VitalsLevel.Ok;
            supply.RealMinutesLeft = runOut?.RealMinutesLeft;
            supply.RunOutText = runOut?.Text;
        }

        if (supply.Level != VitalsLevel.Ok)
        {
            List<MakerState> makers = MakersFor(product);
            bool starved = ConsumersStarved(product, consumers);
            supply.Cause = FixRules.CauseOf(makers, "used", balance.LastMonthMade, balance.LastMonthUsed, balance.Stored, starved);
            supply.Fix = FixRules.Choose(makers, balance.LastMonthUsed - balance.LastMonthMade, BuildWith(product), starved, PlacedFor(product));
            if (supply.Fix?.Action == VitalsFixAction.AddStorage)
            {
                StorageFix(supply.Fix, product, consumers, consumerName);
            }
        }

        supply.From = ChainOf(product);
        return (supply, runOut);
    }

    /// <summary>
    /// Something that needs it is starved of it now: a consumer short of input whose recipe takes it, or, for vehicles
    /// (no consumers given), a vehicle out of this fuel. When nothing is, a maker full of it is a backlog, not a cause.
    /// </summary>
    private bool ConsumersStarved(ProductProto product, IReadOnlyList<IEntityWithPorts> consumers)
    {
        if (consumers is null)
        {
            return _entities.GetAllEntitiesOfType<Vehicle>()
                .Any(vehicle => vehicle.CannotWorkDueToLowFuel && vehicle.FuelTank.HasValue && vehicle.FuelTank.Value.Proto.Product == product);
        }

        return consumers.OfType<Machine>().Any(machine => !machine.IsPaused
            && machine.CurrentState == Machine.State.NotEnoughInput
            && Bindings(machine).Any(binding => binding.Recipe.AllInputs.AsEnumerable().Any(input => input.Product == product)));
    }

    /// <summary>The fix from the buildings that make it: machines with a recipe for it, and farms growing it.</summary>
    /// <summary>
    /// Everything that makes it, with its state: machines with a recipe for it (paused ones too: they drop out of the
    /// game's records), farms growing it, and whatever else the game recorded making it lately (excavators mining it,
    /// tree harvesters, ...), from the game's own per-entity records (<see cref="EntityProductFlowTracker"/>).
    /// </summary>
    private List<MakerState> MakersFor(ProductProto product) => MakerEntries(product).Select(entry => entry.State).ToList();

    /// <summary>
    /// <see cref="MakersFor"/> with, for each machine, the recipe it makes it with (for its inputs), and for each farm
    /// whether it is rain-fed (no irrigation tank). Kept for the report.
    /// </summary>
    private List<(MakerState State, MachineRecipeBinding? Binding, bool RainFed, bool Observed)> MakerEntries(ProductProto product)
    {
        if (_makerEntries.TryGetValue(product, out var cached))
        {
            return cached;
        }

        var makers = new List<(MakerState State, MachineRecipeBinding? Binding, bool RainFed, bool Observed)>();
        _makerEntries[product] = makers;
        var known = new HashSet<int>();
        foreach ((Machine machine, MachineRecipeBinding binding) in MakersOf(product))
        {
            string state = machine.CurrentState.ToString();
            ProductProto starved = state == "NotEnoughInput" ? StarvedInput(binding.Recipe) : null;
            ProductProto full = null;
            if (machine.CurrentState == Machine.State.OutputFull)
            {
                // Any full output stops the recipe. A by-product with no room is a real stop; the traced product
                // itself full means it is made but not taken away (MainOutputFull).
                // No full buffer found at all: the output goes where no buffer shows it (a maintenance depot into
                // the pool), so it waits for room in the stock it fills, the same as its own product full.
                (full, bool byProduct) = FullOutput(machine, binding.Recipe, product);
                if (!byProduct)
                {
                    state = MakerState.MainOutputFull;
                }
            }

            makers.Add((new MakerState(machine.Prototype.Id.Value, machine.Prototype.Strings.Name.TranslatedString, state, machine.IsPaused,
                PerMonthAtFull(binding, p => p == product), starved?.Id.Value, starved?.Strings.Name.TranslatedString,
                full?.Strings.Name.TranslatedString, workedShare: machine.IsPaused ? null : LastMonth(machine)?.Working / 100, entityId: machine.Id.Value),
                binding, false, false));
            known.Add(machine.Id.Value);
        }

        foreach (NuclearReactor reactor in ReactorsMaking(product))
        {
            // Not a machine: its own states (Meltdown, NotEnoughMaintenance, NotEnoughInput = not enough fuel to start).
            ProductProto fuel = reactor.CurrentState == NuclearReactor.State.NotEnoughInput
                ? reactor.AllowedFuel.AsEnumerable().Select(f => f.FuelInProto).OrderBy(p => BalanceOf(p).Stored).FirstOrDefault()
                : null;
            NuclearReactorProto proto = reactor.Prototype;
            double perMonth = proto.ProcessDuration.Ticks <= 0 ? 0
                : (double)proto.SteamOutPerPowerLevel.Quantity.Value * proto.MaxPowerLevel * Duration.OneMonth.Ticks / proto.ProcessDuration.Ticks;
            makers.Add((new MakerState(proto.Id.Value, proto.Strings.Name.TranslatedString, reactor.CurrentState.ToString(), reactor.IsPaused, perMonth,
                fuel?.Id.Value, fuel?.Strings.Name.TranslatedString, entityId: reactor.Id.Value), (MachineRecipeBinding?)null, false, false));
            known.Add(reactor.Id.Value);
        }

        foreach (var farm in _farms.Farms.Where(f => f.Constructed && f.YieldPerYear.Any(y => y.Product == product.Id.Value)))
        {
            double perMonth = farm.YieldPerYear.Where(y => y.Product == product.Id.Value).Sum(y => y.Quantity) / 12.0;
            makers.Add((new MakerState(farm.Building, $"{farm.Name} ({product.Strings.Name.TranslatedString})", farm.State, farm.Paused, perMonth,
                rainFed: farm.IrrigationWaterCapacity <= 0, entityId: farm.Id),
                (MachineRecipeBinding?)null, farm.IrrigationWaterCapacity <= 0, false));
            known.Add(farm.Id);
        }

        foreach ((IEntity entity, double perMonth) in RecentMakers(product).Where(m => !known.Contains(m.Entity.Id.Value)))
        {
            string state = entity switch
            {
                _ when entity.IsPaused => "Paused",
                Vehicle vehicle when vehicle.CannotWorkDueToLowFuel => "NoFuel",
                Vehicle vehicle when !vehicle.IsEnabled => "VehicleStopped",
                Machine machine => machine.CurrentState.ToString(),
                _ => "Working",
            };
            // Counted at what the game recorded it making lately: on demand, that is the use, not its limit. Only
            // buildings have a place on the map: vehicles (excavators, tree harvesters) get no id.
            makers.Add((new MakerState(entity.Prototype.Id.Value, entity.Prototype.Strings.Name.TranslatedString, state, entity.IsPaused, perMonth,
                entityId: entity is IStaticEntity ? entity.Id.Value : (int?)null),
                (MachineRecipeBinding?)null, false, true));
        }

        return makers;
    }

    /// <summary>
    /// What the game recorded making it over the last months, per entity, with its monthly amount: the data behind the
    /// game's own overlays. Whole months only, so a change shows once its month is over.
    /// </summary>
    private List<(IEntity Entity, double PerMonth)> RecentMakers(ProductProto product)
    {
        if (_flow is null)
        {
            _flow = _entities.GetAllEntitiesOfType<Entity>().FirstOrDefault()?.Context.ProductFlowTracker;
        }

        if (_flow is null)
        {
            return new List<(IEntity, double)>();
        }

        var amounts = new Lyst<KeyValuePair<IEntity, Fix64>>();
        _flow.GetAllAvgPerMonthForOverlays(product, isOutput: true, amounts);
        return amounts.AsEnumerable()
            .Select(pair => (pair.Key, pair.Value.ToDouble()))
            .Where(pair => pair.Item2 > 0)
            .ToList();
    }

    /// <summary>Mined (excavators, pumps) more than made in buildings over the last year: never "build a maker" for it.</summary>
    private bool MostlyMined(ProductProto product)
    {
        ProductStats stats = _products?.GetStatsFor(product);
        return stats is not null && stats.CreatedByMiningStats.LastYear.Value > stats.CreatedByProduction.LastYear.Value;
    }

    /// <summary>The output with no room left: a by-product first (it is what stops the recipe), else the traced product.</summary>
    private static (ProductProto Product, bool ByProduct) FullOutput(Machine machine, RecipeProto recipe, ProductProto traced)
    {
        ProductProto main = null;
        foreach (var batch in recipe.AllOutputs.AsEnumerable().GroupBy(o => o.Product))
        {
            // The game stops a machine when the next batch does not fit (all outputs must fit), not only when the
            // buffer is at its capacity: full means less room left than one batch.
            ProductProto output = batch.Key;
            Quantity capacity = machine.GetOutputCapacityFor(output);
            int perBatch = batch.Sum(o => o.Quantity.Value);
            if (!OutputRules.IsFull(capacity.Value, machine.GetOutputQuantityFor(output).Value, perBatch))
            {
                continue;
            }

            if (output != traced)
            {
                return (output, true);
            }

            main = output;
        }

        return (main, false);
    }

    /// <summary>
    /// The transport fix for a product made but stuck in its maker while it runs short where it is needed, from the
    /// pipes and belts: the storage the maker fills is full (connect it or let trucks take from it), a storage feeds
    /// the buildings that need it (raise its keep-full slider so trucks bring more), or none does (add one).
    /// </summary>
    private void StorageFix(VitalsSupplyFix fix, ProductProto product, IReadOnlyList<IEntityWithPorts> consumers, string consumerName)
    {
        fix.Product = product.Id.Value;
        fix.ProductName = product.Strings.Name.TranslatedString;
        fix.ConsumerName = consumerName;
        Dictionary<int, StorageBase> storages = _entities.GetAllEntitiesOfType<StorageBase>()
            .Where(storage => storage.IsConstructed && storage.Buffer.HasValue)
            .ToDictionary(storage => storage.Id.Value);

        // The maker pipes it straight into a storage that is full.
        StorageBase filled = MakersOf(product)
            .Select(maker => maker.Machine)
            .Where(machine => machine.CurrentState == Machine.State.OutputFull)
            .SelectMany(machine => machine.Ports.AsEnumerable().Where(port => port.Type == IoPortType.Output))
            .SelectMany(port => NetworkApi.Follow(port, forward: true))
            .Select(end => storages.TryGetValue(end.Id, out StorageBase storage) ? storage : null)
            .FirstOrDefault(storage => storage is not null && storage.Buffer.Value.Product == product && storage.Buffer.Value.IsFull);
        if (filled is not null)
        {
            SetStorage(fix, VitalsFixAction.StorageFull, filled);
            return;
        }

        // A storage of it feeding the buildings that need it; for vehicles any storage of it (they refuel there).
        IEnumerable<StorageBase> feeding = consumers is null
            ? storages.Values.Where(storage => storage.Buffer.Value.Product == product)
            : consumers
                .SelectMany(consumer => consumer.Ports.AsEnumerable().Where(port => port.Type == IoPortType.Input))
                .SelectMany(port => NetworkApi.Follow(port, forward: false))
                .Select(end => storages.TryGetValue(end.Id, out StorageBase storage) ? storage : null)
                .Where(storage => storage is not null && storage.Buffer.Value.Product == product);
        StorageBase feeder = feeding.OrderBy(storage => storage.Buffer.Value.ImportUntilPercent.ToIntPercentRounded()).FirstOrDefault();
        if (feeder is not null)
        {
            SetStorage(fix, VitalsFixAction.RaiseKeepFull, feeder);
            fix.KeepFullPercent = feeder.Buffer.Value.ImportUntilPercent.ToIntPercentRounded();
        }
    }

    private static void SetStorage(VitalsSupplyFix fix, VitalsFixAction action, StorageBase storage)
    {
        fix.Action = action;
        fix.Storage = storage.Id.Value;
        string title = storage is IObjectWithCustomTitle t && t.CustomTitle.HasValue && !string.IsNullOrWhiteSpace(t.CustomTitle.Value)
            ? t.CustomTitle.Value : null;
        fix.StorageName = title ?? $"{storage.Prototype.Strings.Name.TranslatedString} #{storage.Id.Value}";
    }

    /// <summary>A machine that could make it, for when nothing does yet.</summary>
    private (string Id, string Name)? BuildWith(ProductProto product)
    {
        if (MostlyMined(product))
        {
            // Coal is dug, not made: a Charcoal maker is the wrong advice.
            return null;
        }

        // Only one the player can build now: never a locked one (seen 2026-12-27: "build 1 Assembly V" early on).
        MachineProto proto = _protos?.All<MachineProto>()
            .Where(machine => machine.IsUnlockedAndAvailable)
            .FirstOrDefault(machine => machine.Recipes.AsEnumerable().Any(recipe => recipe.AllOutputs.AsEnumerable().Any(o => o.Product == product)));
        return proto is null ? null : (proto.Id.Value, proto.Strings.Name.TranslatedString);
    }

    /// <summary>An irrigated farm the player can build now (a field before a greenhouse); null when none is unlocked.</summary>
    private (string Id, string Name)? IrrigatedFarm()
    {
        FarmProto farm = _protos?.All<FarmProto>()
            .Where(proto => proto.HasIrrigationAndFertilizerSupport && proto.IsUnlockedAndAvailable)
            .OrderBy(proto => proto.IsGreenhouse)
            .FirstOrDefault();
        return farm is null ? null : (farm.Id.Value, farm.Strings.Name.TranslatedString);
    }

    /// <summary>
    /// Machines that make it placed but not built yet (waiting for materials or being built), the kind there are most
    /// of; null when there are none.
    /// </summary>
    private PlacedMakers PlacedFor(ProductProto product)
    {
        var placed = _entities.GetAllEntitiesOfType<Machine>()
            .Where(machine => machine.ConstructionState == ConstructionState.NotInitialized || machine.ConstructionState == ConstructionState.InConstruction)
            .Select(machine => (Machine: machine, Binding: Bindings(machine).Concat(machine.Prototype.RecipeBindings.AsEnumerable())
                .Where(binding => binding.Recipe.AllOutputs.AsEnumerable().Any(o => o.Product == product))
                .Select(binding => (MachineRecipeBinding?)binding)
                .FirstOrDefault()))
            .Where(entry => entry.Binding.HasValue)
            .GroupBy(entry => entry.Machine.Prototype)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault();
        return placed is null ? null : new PlacedMakers(placed.Key.Id.Value, placed.Key.Strings.Name.TranslatedString, placed.Count(),
            PerMonthAtFull(placed.First().Binding.Value, p => p == product), placed.Select(entry => entry.Machine.Id.Value).ToList());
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
                // A product step lights the buildings making it.
                chain.Add(new VitalsChainStep
                {
                    Id = main.Product.Id.Value,
                    Name = main.Product.Strings.Name.TranslatedString,
                    Kind = VitalsChainKind.Product,
                    Entities = FixRules.EntitiesOf(MakersFor(main.Product)),
                });
            }

            chain.Add(new VitalsChainStep
            {
                Id = machine.Prototype.Id.Value,
                Name = machine.Prototype.Strings.Name.TranslatedString,
                Kind = VitalsChainKind.Building,
                Entities = MakersOfKind(product, machine.Prototype.Id.Value),
            });
            return chain;
        }

        var farm = _farms.Farms.FirstOrDefault(f => f.Constructed && f.YieldPerYear.Any(y => y.Product == product.Id.Value));
        if (farm is not null)
        {
            return new List<VitalsChainStep>
            {
                new VitalsChainStep { Id = farm.Building, Name = farm.Name, Kind = VitalsChainKind.Building, Entities = MakersOfKind(product, farm.Building) },
            };
        }

        // Anything else that made it lately (excavators for mined products): the kind that made the most.
        var biggest = RecentMakers(product)
            .GroupBy(m => m.Entity.Prototype)
            .OrderByDescending(g => g.Sum(m => m.PerMonth))
            .FirstOrDefault();
        return biggest is null
            ? null
            : new List<VitalsChainStep>
            {
                new VitalsChainStep
                {
                    Id = biggest.Key.Id.Value,
                    Name = biggest.Key.Strings.Name.TranslatedString,
                    Kind = VitalsChainKind.Building,
                    Entities = MakersOfKind(product, biggest.Key.Id.Value),
                },
            };
    }

    /// <summary>The buildings of one kind that make it, with their states, for a chain step; null when none has a place on the map.</summary>
    private List<VitalsEntity> MakersOfKind(ProductProto product, string building) =>
        FixRules.EntitiesOf(MakersFor(product).Where(maker => maker.Building == building));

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
        supply.FedStraight ? "fed straight through"
        : supply.Stored <= 0 ? "EMPTY"
        : supply.RealMinutesLeft is double minutes ? $"empty in {RunOutRules.FormatMinutes(minutes)}" : "holds";

    private static string JoinNotes(string a, string b) => a is null ? b : b is null ? a : $"{a}. {b}";

    #endregion
}

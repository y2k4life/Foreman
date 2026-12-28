using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Foreman.Application.Domain.Farms;
using Foreman.Application.Domain.History;
using Foreman.Application.Domain.Maintenance;
using Foreman.Application.Domain.Population;
using Foreman.Application.Domain.Power;
using Foreman.Application.Domain.Unity;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Trends;
using Foreman.Application.Vitals;
using Mafi;
using Mafi.Base;
using Mafi.Base.Prototypes.Machines.PowerGenerators;
using Mafi.Core.Buildings.Farms;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Entities;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Maintenance;
using Mafi.Core.Products;
using Mafi.Core.Prototypes;

namespace Foreman;

/// <summary>
/// One read of the game turned into the vitals table: the inputs are taken once from the population, power,
/// maintenance, Unity and farms routes, the monthly history and the product statistics. Every row gets a level from
/// what is happening now, and a run-out from its trend in real minutes at the game's speed (<see cref="RunOutRules"/>);
/// the row's level is the worse of the two.
/// </summary>
internal sealed partial class VitalsReport
{
    /// <summary>A power dip within this many game seconds counts as short now (red); older ones in the minute, watch.</summary>
    private const int ShortNowSeconds = 2;

    /// <summary>Health (%) below which one lost food group (-4%) or more pollution takes it below 0%.</summary>
    private const double HealthWatch = 5;

    private readonly IEntitiesManager _entities;
    private readonly IProductsManager _products;
    private readonly ProtosDb _protos;
    private readonly PopulationResponse _population;
    private readonly PowerResponse _power;
    private readonly MaintenanceResponse _maintenance;
    private readonly UnityResponse _unity;
    private readonly FarmsResponse _farms;
    private readonly HistoryResponse _history;
    private readonly Func<ProductProto, ProductMonths> _productMonths;
    private readonly RunOutClock _clock;
    private readonly List<SettlementInfo> _settlements;
    private readonly HashSet<string> _healthGroups = new HashSet<string>();
    private readonly Dictionary<string, ProductProto> _foodProducts = new Dictionary<string, ProductProto>();

    /// <summary>Months of food one unit of each food gives the settlements (<see cref="FoodRules.MonthsPerUnit"/>).</summary>
    private readonly Dictionary<string, double> _monthsPerUnit = new Dictionary<string, double>();

    /// <summary>People-days one unit of each food feeds.</summary>
    private readonly Dictionary<string, double> _peopleDaysPerUnit = new Dictionary<string, double>();
    private VitalsRunOut _foodRunOut;
    private bool _foodRunOutDone;
    private List<FoodBalance> _foods;

    public VitalsReport(
        IEntitiesManager entities,
        Option<IProductsManager> products,
        Option<ProtosDb> protos,
        Option<SettlementsManager> settlements,
        PopulationResponse population,
        PowerResponse power,
        MaintenanceResponse maintenance,
        UnityResponse unity,
        FarmsResponse farms,
        HistoryResponse history,
        Func<ProductProto, ProductMonths> productMonths,
        RunOutClock clock)
    {
        _history = history;
        _productMonths = productMonths;
        _clock = clock;
        _entities = entities;
        _products = products.ValueOrNull;
        _protos = protos.ValueOrNull;
        _population = population;
        _settlements = population.Settlements ?? new List<SettlementInfo>();
        _power = power;
        _maintenance = maintenance;
        _unity = unity;
        _farms = farms;

        if (settlements.HasValue)
        {
            // What the settlements eat a day, in people-days, as the game counts its months of food.
            double eatenPerDay = settlements.Value.Settlements.Sum(settlement => settlement.Population.ScaledByRounded(settlement.FoodNeed.ConsumptionMultiplier));
            foreach (Settlement settlement in settlements.Value.Settlements)
            {
                foreach (var food in settlement.FoodTypesMap.Values)
                {
                    _foodProducts[food.Prototype.Product.Id.Value] = food.Prototype.Product;
                    if (food.Category.Prototype.HasHealthBenefit)
                    {
                        _healthGroups.Add(food.Category.Prototype.Id.Value);
                    }

                    // Units eaten by 100 people in a month (3000 people-days), turned round: people-days per unit.
                    double per3000 = food.Prototype.GetConsumedQuantityFromPopDays(3000, Percent.Hundred).Value.ToDouble();
                    _monthsPerUnit[food.Prototype.Product.Id.Value] = per3000 > 0 ? FoodRules.MonthsPerUnit(3000 / per3000, eatenPerDay) : 0;
                    _peopleDaysPerUnit[food.Prototype.Product.Id.Value] = per3000 > 0 ? Math.Round(3000 / per3000, 3) : 0;
                }
            }
        }

    }

    /// <summary>Rows whose own run-out is the chain's: the stock followed up through its makers' inputs.</summary>
    private static readonly HashSet<string> s_ownChainRows = new HashSet<string> { "MAINTENANCE", "FOOD" };

    /// <summary>
    /// The supply cards of a row judged by its own chain run-out show no worse than the row. A provider worse than its
    /// supplies for a reason of its own (every food market paused) still raises the row: that is now, not a run-out.
    /// </summary>
    private static void CapSupplies(List<VitalsDemand> demands, VitalsRow row)
    {
        List<VitalsProvider> providers = demands.Where(demand => demand.Area == row.Area).SelectMany(demand => demand.Providers).ToList();
        foreach (VitalsProvider provider in providers)
        {
            VitalsLevel supplies = provider.Supplies.Select(supply => supply.Level).DefaultIfEmpty(VitalsLevel.Ok).Max();
            if (provider.Level > supplies)
            {
                row.Level = Worse(row.Level, provider.Level);
            }
        }

        foreach (VitalsProvider provider in providers)
        {
            VitalsLevel supplies = provider.Supplies.Select(supply => supply.Level).DefaultIfEmpty(VitalsLevel.Ok).Max();
            VitalsLevel own = provider.Level > supplies ? provider.Level : VitalsLevel.Ok;
            foreach (VitalsSupply supply in provider.Supplies)
            {
                supply.Level = supply.Level > row.Level ? row.Level : supply.Level;
            }

            provider.Level = Worse(own, provider.Supplies.Select(supply => supply.Level).DefaultIfEmpty(VitalsLevel.Ok).Max());
        }
    }

    public VitalsResponse Build()
    {
        List<VitalsDemand> demands = Demands();
        var rows = new List<VitalsRow>
        {
            Power(),
            Maintenance(),
            Fuel(),
            Workers(),
            Food(),
            Health(),
            Unity(),
            Housing(),
            Needs(),
            Waste(),
        };

        // A row is at least as bad as what it runs on: diesel for the generators. One judgment per chain (2026-12-26):
        // a row whose own run-out follows its chain up (the maintenance pools, food) is not raised by its supply cards
        // again; they explain it, so none of them shows worse than the row.
        foreach (VitalsRow row in rows)
        {
            if (s_ownChainRows.Contains(row.Area))
            {
                CapSupplies(demands, row);
            }
            else
            {
                row.Level = Worse(row.Level, ChainLevel(row.Area));
            }
        }

        List<string> attention = rows
            .Where(row => row.Level != VitalsLevel.Ok)
            .OrderByDescending(row => row.Level)
            .Select(row => row.Area)
            .ToList();

        return new VitalsResponse
        {
            Rows = rows,
            Verdict = attention.Count == 0 ? "No death-spiral risk found." : $"Look at {string.Join(", ", attention)} first.",
            Foods = Foods(),
            Demands = demands,
            Health = _population.Health,
            Unity = _unity,
            Thresholds = new VitalsThresholds
            {
                YellowMinutes = _clock.Settings.YellowMinutes,
                RedMinutes = _clock.Settings.RedMinutes,
                HealthWatch = HealthWatch,
            },
        };
    }

    /// <summary>Eaten faster than it is made on average.</summary>
    private static bool IsShort(FoodBalance food) => food.Eaten > food.Average + 0.01;

    private static VitalsLevel Worse(VitalsLevel a, VitalsLevel b) => a > b ? a : b;

    /// <summary>One of the history's monthly series by id, oldest first; empty when the game has none.</summary>
    private List<double> Series(string id) =>
        _history?.Series.FirstOrDefault(series => series.Id == id)?.Values ?? new List<double>();

    /// <summary>
    /// The game keeps no months for a statistic that was always 0 (diesel never made), and fewer for one that started
    /// later: the missing older months are 0. Pads both at the oldest end to the save's age in months (the population
    /// series, kept from the start), or to the longer one.
    /// </summary>
    private (List<double> A, List<double> B) Aligned(List<double> a, List<double> b)
    {
        int count = Math.Max(Math.Max(a.Count, b.Count), Series("people.population").Count);
        return (Enumerable.Repeat(0.0, count - a.Count).Concat(a).ToList(), Enumerable.Repeat(0.0, count - b.Count).Concat(b).ToList());
    }

    /// <summary>a − b per month, oldest first; a month one of them lacks counts as 0 there.</summary>
    private List<double> Minus(List<double> a, List<double> b)
    {
        (List<double> left, List<double> right) = Aligned(a, b);
        return left.Select((value, i) => value - right[i]).ToList();
    }

    /// <summary>A stock's run-out from its monthly made and used; null without the history.</summary>
    private VitalsRunOut StockRunOut(string measure, string unit, double stored, List<double> made, List<double> used,
        List<double>? storedMonths, VitalsLevel max = VitalsLevel.Critical)
    {
        (List<double> madeMonths, List<double> usedMonths) = Aligned(made, used);
        return RunOutRules.Stock(measure, unit, stored, Trend.OfFlows(madeMonths, usedMonths, null), _clock, max, storedMonths);
    }

    /// <summary>A level's run-out to <paramref name="line"/> from its monthly values; null when the game has none.</summary>
    private VitalsRunOut LevelRunOut(string measure, string unit, double now, List<double> values, double line, string lineText,
        VitalsLevel max = VitalsLevel.Critical) =>
        values.Count == 0 ? null : RunOutRules.Level(measure, unit, now, line, lineText, Trend.Of(values), _clock, max);

    private static string Format(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatPower(double kw) => kw >= 1000 ? $"{Format(kw / 1000)} MW" : $"{Format(kw)} kW";

    private static string GroupName(string category) => category.Replace("FoodCategory_", "");

    private static string JoinOr(List<string> parts, string empty, string separator = "; ") => parts.Count > 0 ? string.Join(separator, parts) : empty;

    #region Product balances

    /// <summary>Stock and rates of one product from the game's statistics, per month.</summary>
    private readonly struct ProductBalance
    {
        public ProductBalance(double stored, double lastMonthMade, double lastMonthUsed, double yearMade, double yearUsed)
        {
            Stored = stored;
            LastMonthMade = lastMonthMade;
            LastMonthUsed = lastMonthUsed;
            YearMade = yearMade;
            YearUsed = yearUsed;
        }

        public double Stored { get; }

        public double LastMonthMade { get; }

        public double LastMonthUsed { get; }

        /// <summary>Last year's output, per month.</summary>
        public double YearMade { get; }

        /// <summary>Last year's use, per month.</summary>
        public double YearUsed { get; }

        public bool IsUsed => LastMonthUsed > 0.01 || YearUsed > 0.01;
    }

    private ProductBalance BalanceOf(ProductProto product)
    {
        if (_products is null || product is null)
        {
            return default;
        }

        ProductStats stats = _products.GetStatsFor(product);
        return new ProductBalance(
            stats.StoredQuantityTotal.Value,
            stats.CreatedTotalStats.LastMonth.Value,
            stats.UsedTotalStats.LastMonth.Value,
            stats.CreatedTotalStats.LastYear.Value / 12.0,
            stats.UsedTotalStats.LastYear.Value / 12.0);
    }

    #endregion

    #region Rows

    private VitalsRow Power()
    {
        GridNow grid = _power.Grid;
        RecentGrid recent = _power.Recent;
        if (grid is null || recent is null)
        {
            return new VitalsRow("POWER", VitalsLevel.Watch, "not available", "the electricity manager did not resolve");
        }

        List<ShaftInfo> generatorShafts = _power.Shafts.Where(shaft => shaft.GeneratorsMaxKw > 0).ToList();
        List<ShaftInfo> idleShafts = _power.Shafts.Where(shaft => shaft.GeneratorsMaxKw <= 0 && shaft.TurbinesMaxKw > 0).ToList();
        double steamLimit = Math.Min(generatorShafts.Sum(shaft => shaft.TurbinesMaxKw), generatorShafts.Sum(shaft => shaft.GeneratorsMaxKw));
        (double fuelKw, List<string> fuelParts) = FuelGenerators();
        double limit = steamLimit + fuelKw;

        var level = VitalsLevel.Ok;
        var why = new List<string>();
        // Red while power is short now; for the rest of the minute after a dip, watch, so a short dip is still seen.
        if (recent.LastShortSecondsAgo is int ago && ago <= ShortNowSeconds)
        {
            level = VitalsLevel.Critical;
            why.Add($"demand NOT MET NOW ({Format(recent.ShortPct)}% of steps over the last {recent.Seconds} s, up to " +
                $"{FormatPower(recent.MissingMaxKw)} missing): machines slow down, including the ones that feed the power plant");
        }
        else if (recent.LastShortSecondsAgo is int dippedAgo)
        {
            level = VitalsLevel.Watch;
            why.Add($"met now, but short {dippedAgo} s ago ({Format(recent.ShortPct)}% of steps over the last {recent.Seconds} s, " +
                $"up to {FormatPower(recent.MissingMaxKw)} missing)");
        }

        // The total the plants can really give now against the peak (agreed 2026-12-26), not each shaft's charge:
        // a sporadic shaft is not relied on, and relying on it is what the row reports.
        PowerJudgement judgement = PowerJudgementNow();
        level = Worse(level, judgement.Level);
        why.AddRange(judgement.Why);
        why.AddRange(judgement.Notes);

        if (idleShafts.Count > 0)
        {
            why.Add($"note: {idleShafts.Count} shaft(s) have turbines but no generators (shaft " +
                $"{string.Join(", ", idleShafts.Select(shaft => shaft.Id))}): their steam makes no electricity");
        }

        var parts = new List<string>();
        if (generatorShafts.Count > 0)
        {
            parts.Add($"{FormatPower(steamLimit)} from steam, if the boilers give enough");
        }

        parts.AddRange(fuelParts);
        double notSteady = judgement.AllKw - judgement.SteadyKw;
        string status = $"demand {FormatPower(grid.DemandKw)} (peak {FormatPower(recent.DemandMaxKw)} in {recent.Seconds} s)" +
            (parts.Count > 0
                ? $", generators can give {FormatPower(judgement.SteadyKw)} now" + (notSteady > 0 ? $" (+{FormatPower(notSteady)} not steady)" : "")
                    + $" of {FormatPower(limit)} on paper ({string.Join("; ", parts)})"
                : "");
        var row = new VitalsRow("POWER", level, status, JoinOr(why, "met every step; see the power page for each plant"));

        // "On paper": the game's capacity counts generators that may lack steam or fuel, and a month's use hides the
        // peaks; the fuels are in the power chain (Demands) and the drops are the rule above.
        // No grid yet (nothing made or used power in the months read): 0 headroom is not a shortage.
        List<double> used = Series("power.consumed");
        if (!used.Any(kw => kw > 0) && grid.DemandKw <= 0)
        {
            return row;
        }

        List<double> headroom = Minus(Series("power.capacity"), used);
        return RunOutRules.Apply(row, LevelRunOut("power headroom on paper", "kW", headroom.LastOrDefault(), headroom, 0, "0 kW"));
    }

    /// <summary>A shaft is sporadic when a turbine on it was short of input for this share of last month, in percent.</summary>
    private const double SporadicMissingPct = 10;

    /// <summary>
    /// The plants for the Power rule: each generator shaft at what its generators can give with the turbines that are
    /// not starved (idle turbines are on demand and count in full); a shaft whose turbines were short of input for part
    /// of last month is uncertain, counted at what it gives when it gets its input. Then the fuel generators that run,
    /// and any other producer (solar) at its capacity.
    /// </summary>
    private PowerJudgement _powerJudgement;

    // The plants the Power rule judged, with what they burn, for the fuel cover.
    private List<PowerPlant> _powerPlants;

    /// <summary>The Power rule's judgment on this read (once): the plants that can really give power now against the peak.</summary>
    private PowerJudgement PowerJudgementNow()
    {
        if (_powerJudgement is null && _power.Recent is not null)
        {
            List<ShaftInfo> generatorShafts = (_power.Shafts ?? new List<ShaftInfo>()).Where(shaft => shaft.GeneratorsMaxKw > 0).ToList();
            (double fuelKw, List<string> fuelParts) = FuelGenerators();
            _powerPlants = PowerPlants(generatorShafts, fuelKw, fuelParts);
            _powerJudgement = PowerRules.Judge(_powerPlants, _power.Recent.DemandMaxKw);
        }

        return _powerJudgement;
    }

    private List<PowerPlant> PowerPlants(List<ShaftInfo> shafts, double fuelKw, List<string> fuelParts)
    {
        var plants = new List<PowerPlant>();
        foreach (ShaftInfo shaft in shafts)
        {
            List<TurbineInfo> running = shaft.Turbines.Where(turbine => !turbine.Paused).ToList();
            // Turbines give mechanical power; the generators turn it into electricity at their own ratio.
            double ratio = shaft.GeneratorsMechKw > 0 ? (double)shaft.GeneratorsMaxKw / shaft.GeneratorsMechKw : 1;
            double fed = running.Where(turbine => turbine.State != "NotEnoughInput").Sum(turbine => turbine.MaxPowerKw) * ratio;
            double all = running.Sum(turbine => turbine.MaxPowerKw) * ratio;
            TurbineInfo shortest = running.OrderByDescending(turbine => turbine.LastMonth?.MissingInput ?? 0).FirstOrDefault();
            double missing = shortest?.LastMonth?.MissingInput ?? 0;
            string name = $"shaft {shaft.Id} (turbines {string.Join(", ", shaft.Turbines.Select(turbine => turbine.Id))})";
            plants.Add(missing >= SporadicMissingPct
                ? new PowerPlant(name, Math.Min(shaft.GeneratorsMaxKw, all), uncertain: true,
                    $"its turbines were short of {ProductName(shortest.Input)} {Format(missing)}% of last month")
                : new PowerPlant(name, Math.Min(shaft.GeneratorsMaxKw, fed), fuels: ShaftFuels(shaft)));
        }

        if (fuelKw > 0)
        {
            // Each kind of fuel generator burns its own fuel.
            List<IReadOnlyCollection<string>> burned = _entities.GetAllEntitiesOfType<ElectricityGeneratorFromProduct>()
                .Where(generator => generator.IsConstructed)
                .Select(generator => generator.Prototype.InputProduct.Product)
                .Distinct()
                .Select(product => (IReadOnlyCollection<string>)FuelNames(new[] { product }))
                .ToList();
            plants.Add(new PowerPlant(string.Join("; ", fuelParts), fuelKw, fuels: burned));
        }

        foreach (ProducerInfo producer in _power.Producers.Where(p => p.CapacityKw > 0 && !IsSteamGenerator(p.Building) && !IsFuelGenerator(p.Building)))
        {
            plants.Add(new PowerPlant($"{producer.Count} {producer.Name}", producer.CapacityKw));
        }

        return plants;
    }

    private string ProductName(string id) =>
        _protos is not null && _protos.TryGetProto(new Proto.ID(id), out ProductProto product) ? product.Strings.Name.TranslatedString : id;

    private VitalsRow Maintenance()
    {
        var level = VitalsLevel.Ok;
        var status = new List<string>();
        var why = new List<string>();
        var runOuts = new List<VitalsRunOut>();
        foreach (MaintenanceKind kind in _maintenance.Kinds)
        {
            status.Add($"{kind.Name} {kind.Stored}/{kind.Capacity}, needs {Format(kind.NeededPerMonth)}/month");
            if (kind.Stored <= 0 && kind.NeededPerMonth > 0)
            {
                // Nothing in the pool: buildings live on their own points, and harm comes when the first falls under 75%
                // (MaintenanceWear), not at once: a new game's buildings start boosted.
                if (MaintenanceWear.NothingToGive(kind.Name, kind.Capacity > 0, kind.MonthsToWear, kind.WearsFirst, _clock) is VitalsRunOut wear)
                {
                    runOuts.Add(wear);
                    why.Add(wear.Text);
                }
                else
                {
                    level = VitalsLevel.Critical;
                    why.Add(kind.Capacity <= 0
                        ? $"no {kind.Name} depot or storage yet, and buildings need {Format(kind.NeededPerMonth)}/month: build a maintenance depot before they break down"
                        : $"{kind.Name} is EMPTY: buildings and vehicles break down, including the ones that make maintenance");
                }
            }
            else if (MaintenanceRunOut(kind) is VitalsRunOut runOut)
            {
                runOuts.Add(runOut);
                why.Add(runOut.Text);
            }
            else if (kind.Capacity > 0 && kind.Stored >= kind.Capacity * 0.9)
            {
                // No depots to read, and the trend of a full stock is not an alert: made < used is normal there.
                why.Add($"{kind.Name} near full: the depots wait for room, so made < used is normal");
            }
        }

        string[] stuckStates = { "NotEnoughInput", "NotEnoughWorkers", "NotEnoughPower" };
        foreach (MaintenanceDepotInfo depot in _maintenance.Depots.Where(d => !d.Paused && stuckStates.Contains(d.State)))
        {
            level = Worse(level, VitalsLevel.Watch);
            why.Add($"{depot.Title} ({depot.Id}) is {depot.State}");
        }

        var row = new VitalsRow("MAINTENANCE", level, status.Count > 0 ? string.Join("; ", status) : "none",
            JoinOr(why, "made at least as fast as used"));
        return RunOutRules.Apply(row, RunOutRules.Worst(runOuts));
    }

    /// <summary>
    /// The game counts free workers as the people with a home, less those withheld, less the workers needed; so spare
    /// workers move with population − workers needed, and both are in the history. The run-out is no more than watch:
    /// spare workers fall mostly because the player builds (a new game falls fast), a choice and not a drain; missing
    /// or withheld workers now are what make the row critical (<see cref="WorkersNow"/>).
    /// </summary>
    private VitalsRow Workers() => RunOutRules.Apply(WorkersNow(), LevelRunOut("spare workers", "people",
        _population.FreeWorkersOrMissing, Minus(Series("people.population"), Series("people.workersNeeded")), 0, "0 spare",
        VitalsLevel.Watch));

    private VitalsRow WorkersNow()
    {
        int free = _population.FreeWorkersOrMissing;
        int needed = _population.WorkersNeeded;
        string status = $"{_population.WorkersAssigned} of {needed} assigned, " + (free >= 0 ? $"{free} free" : $"MISSING {-free}");

        (VitalsLevel Level, string Why)? withheld = WorkersRules.Withheld(_population.StarvingWithheld, _population.WorkersWithheld);
        if (withheld is { Level: VitalsLevel.Critical } starving)
        {
            return new VitalsRow("WORKERS", VitalsLevel.Critical, status, starving.Why);
        }

        if (free < 0)
        {
            string missing = "buildings without workers stop; pause the least needed ones or add housing";
            return new VitalsRow("WORKERS", VitalsLevel.Critical, status, withheld is { } held ? $"{held.Why}; {missing}" : missing);
        }

        if (withheld is { } quarantine)
        {
            return new VitalsRow("WORKERS", quarantine.Level, status, quarantine.Why);
        }

        if (free < Math.Max(10, needed * 0.03))
        {
            return new VitalsRow("WORKERS", VitalsLevel.Watch, status, "less than 3% spare: the next buildings will be short of workers");
        }

        return new VitalsRow("WORKERS", VitalsLevel.Ok, status, "enough spare for new buildings");
    }

    private VitalsRow Food()
    {
        var level = VitalsLevel.Ok;
        var why = new List<string>();
        int months = _population.MonthsOfFood;
        if (_population.Starving || _population.StarvedLastMonth > 0)
        {
            level = VitalsLevel.Critical;
            why.Add($"PEOPLE STARVING ({_population.StarvedLastMonth} died last month): workers are withheld and Unity drops");
        }

        // All food in months of food, like any stock: what was made, eaten and stored each game month, so harvests
        // count as they came in, not as the farms should yield. Only this can go critical: a group running short costs
        // health, and its people eat the other groups.
        VitalsRunOut foodLeft = FoodRunOut();
        if (foodLeft is not null)
        {
            why.Add(foodLeft.Text);
        }

        var groups = new List<string>();
        foreach (SettlementInfo settlement in _settlements)
        {
            List<string> onSale = settlement.Foods
                .Where(food => food.Satisfied && _healthGroups.Contains(food.Category))
                .Select(food => food.Category)
                .Distinct()
                .ToList();
            IEnumerable<string> listed = _healthGroups
                .OrderBy(group => group)
                .Select(group => onSale.Contains(group) ? GroupName(group) : GroupName(group) + " MISSING");
            groups.Add($"{onSale.Count} of {_healthGroups.Count} health food groups on sale ({string.Join(", ", listed)})");
        }

        // By group, as the game feeds people: one food running out moves its eaters to the others in its group, so only a
        // whole group running out costs its 4% health (and sends its people to the other groups). The group levels come
        // in through the food chain (Demands).
        foreach (VitalsSupply group in Demands().Where(d => d.Area == "FOOD").SelectMany(d => d.Providers).SelectMany(p => p.Supplies)
            .Where(s => s.Level != VitalsLevel.Ok))
        {
            string lasts = group.RealMinutesLeft is double minutes ? $"empty in {RunOutRules.FormatMinutes(minutes)}" : "EMPTY";
            why.Add($"{group.Name} made {Format(group.MadePerMonth)}/month, eaten {Format(group.UsedPerMonth)}/month: " +
                $"{Format(group.Stored)} stored, {lasts}" + (group.Fix?.ProductName is string food ? $"; make more {food}" : ""));
        }

        var row = new VitalsRow("FOOD", level, $"{months} game months of food; " + string.Join("; ", groups),
            JoinOr(why, "staple foods keep up on average"));
        return RunOutRules.Apply(row, foodLeft);
    }

    /// <summary>Net health (gained − lost, % a month) heading for 0%: below it the population shrinks.</summary>
    private VitalsRow Health()
    {
        VitalsRow row = HealthNow();
        if (_population.Health is null)
        {
            return row;
        }

        List<double> net = Minus(Series("health.generated"), Series("health.consumed"));
        return RunOutRules.Apply(row, LevelRunOut("health", "%", _population.Health.LastMonth, net, 0, "0%"));
    }

    private VitalsRow HealthNow()
    {
        HealthInfo health = _population.Health;
        if (health is null)
        {
            return new VitalsRow("HEALTH", VitalsLevel.Watch, "not available", "the health manager did not resolve");
        }

        // "17.44% last month; pollution costs 14.54% (water 8.14, air 4.2, vehicles 2.2)": the pollution kinds summed, as
        // that is what the player can act on, then any other loss on its own.
        const string pollutionSuffix = " pollution";
        List<HealthCause> losses = health.Causes.Where(cause => cause.Change < 0).OrderBy(cause => cause.Change).ToList();
        List<HealthCause> pollution = losses
            .Where(cause => cause.Name.EndsWith(pollutionSuffix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var parts = new List<string>();
        if (pollution.Count > 0)
        {
            string kinds = string.Join(", ", pollution.Select(cause =>
                $"{cause.Name.Substring(0, cause.Name.Length - pollutionSuffix.Length).ToLowerInvariant()} {Format(-cause.Change)}"));
            parts.Add($"pollution costs {Format(-pollution.Sum(cause => cause.Change))}% ({kinds})");
        }

        parts.AddRange(losses.Except(pollution).Select(cause => $"{cause.Name} costs {Format(-cause.Change)}%"));
        bool disease = !string.IsNullOrEmpty(health.Disease);
        if (disease)
        {
            parts.Add($"DISEASE {health.Disease}, {health.DiseaseMonthsLeft} months left");
        }

        string status = $"{Format(health.LastMonth)}% last month; {JoinOr(parts, "nothing lowers it")}";

        if (health.LastMonth < 0)
        {
            return new VitalsRow("HEALTH", VitalsLevel.Critical, status, "below 0%: the population shrinks and Unity falls every month");
        }

        if (health.LastMonth < HealthWatch)
        {
            return new VitalsRow("HEALTH", VitalsLevel.Watch, status,
                $"under {Format(HealthWatch)}%: losing one food group (-4%) or more pollution takes it below 0%");
        }

        return new VitalsRow("HEALTH", disease ? VitalsLevel.Watch : VitalsLevel.Ok, status,
            "above 0%, so people keep moving in and health adds Unity");
    }

    private VitalsRow Unity()
    {
        if (!_unity.Available)
        {
            return new VitalsRow("UNITY", VitalsLevel.Watch, "not available", "the Unity manager did not resolve");
        }

        double change = _unity.ChangeLastMonth;
        string status = $"{Format(_unity.Stored)} of {Format(_unity.Cap)}, {(change >= 0 ? "+" : "")}{Format(change)} last month";

        if (change < -0.01 || _unity.Stored <= 0)
        {
            VitalsRunOut runOut = StockRunOut("Unity", "Unity", _unity.Stored, Series("unity.generated"), Series("unity.consumed"), null);
            VitalsLevel level = _unity.Stored <= 0 ? VitalsLevel.Critical : VitalsLevel.Watch;
            var row = new VitalsRow("UNITY", level, status, $"FALLING: at 0 the edicts and boosts that cost Unity stop; {runOut.Text}");
            return RunOutRules.Apply(row, runOut);
        }

        if (_unity.Stored >= _unity.Cap - 0.01 && _unity.PossibleChangeLastMonth > 0.01)
        {
            return new VitalsRow("UNITY", VitalsLevel.Ok, status,
                $"at the cap: {Format(_unity.PossibleChangeLastMonth)}/month of income is lost; spend it (edicts, boosts) or raise the cap");
        }

        return new VitalsRow("UNITY", VitalsLevel.Ok, status, "steady or rising");
    }

    /// <summary>
    /// Homeless now is critical (they cost health every month); free housing (housing − people) heading for 0 is worth
    /// fixing, not a spiral yet, so its run-out is no worse than watch. With people homeless free housing is already
    /// below 0, so the run-out is left out: the homeless line says it all.
    /// </summary>
    private VitalsRow Housing() => _population.Homeless > 0
        ? HousingNow()
        : RunOutRules.Apply(HousingNow(), LevelRunOut("free housing", "people", _population.FreeHousing,
            Minus(Series("people.housing"), Series("people.population")), 0, "0 free", VitalsLevel.Watch));

    private VitalsRow HousingNow()
    {
        string status = $"{_population.Population} people, housing {_population.HousingCapacity}, {_population.FreeHousing} free";
        if (_population.Homeless > 0)
        {
            return new VitalsRow("HOUSING", VitalsLevel.Critical, status,
                $"{_population.Homeless} HOMELESS: they still eat but cost health; build housing");
        }

        return new VitalsRow("HOUSING", VitalsLevel.Ok, status,
            _population.FreeHousing <= 0 ? "full: the population cannot grow until you add housing" : "room to grow");
    }

    private VitalsRow Needs()
    {
        List<NeedInfo> needs = _settlements
            .SelectMany(settlement => settlement.Needs)
            .Where(need => need.Need != "FoodNeed")
            .ToList();
        List<NeedInfo> unmet = needs.Where(need => need.MetLastMonth < 100).ToList();
        string status = needs.Count > 0 ? string.Join(", ", needs.Select(need => $"{need.Name} {need.MetLastMonth}%")) : "none";

        if (unmet.Count == 0)
        {
            return new VitalsRow("NEEDS", VitalsLevel.Ok, status, "all met last month");
        }

        VitalsLevel level = unmet.Any(need => need.MetLastMonth < 80) ? VitalsLevel.Critical : VitalsLevel.Watch;
        return new VitalsRow("NEEDS", level, status, "not fully met: " + string.Join(", ", unmet.Select(need => need.Name))
            + " (water and other needs add health and Unity only when met)");
    }

    private VitalsRow Waste()
    {
        double landfill = _settlements.Sum(settlement => settlement.Landfill);
        double limit = _settlements.Sum(settlement => settlement.LandfillLimit);
        double penalty = _settlements.Sum(settlement => settlement.WastePenalty);
        string status = $"{Format(landfill)} of {Format(limit)} allowed in the settlement";

        if (penalty > 0)
        {
            return new VitalsRow("WASTE", VitalsLevel.Watch, status,
                $"OVER the limit: costs {Format(penalty)}% health; collect it (waste module + trucks to a dump)");
        }

        return landfill > limit * 0.8
            ? new VitalsRow("WASTE", VitalsLevel.Watch, status, "over 80% of the limit: collection is not keeping up")
            : new VitalsRow("WASTE", VitalsLevel.Ok, status, "collected");
    }

    #endregion

    #region Food table

    /// <summary>Each food eaten or stored: eaten now, average made, stock in markets and storages.</summary>
    private List<FoodBalance> Foods()
    {
        if (_foods is not null)
        {
            return _foods;
        }

        Dictionary<string, double> farmYieldPerMonth = _farms.Farms
            // Farms making nothing now (paused, dry, no workers, ...) give nothing, whatever they would in a normal year.
            .Where(farm => !FixRules.IsStopped(farm.State, farm.Paused))
            .SelectMany(farm => farm.YieldPerYear)
            .GroupBy(yield => yield.Product)
            .ToDictionary(group => group.Key, group => group.Sum(yield => yield.Quantity) / 12.0);

        _foods = new List<FoodBalance>();
        foreach (SettlementInfo settlement in _settlements)
        {
            foreach (FoodInfo food in settlement.Foods.Where(food => food.PerMonth > 0 || food.Stored > 0))
            {
                ProductBalance balance = BalanceOf(_foodProducts.TryGetValue(food.Product, out ProductProto product) ? product : null);
                double farmAverage = farmYieldPerMonth.TryGetValue(food.Product, out double perMonth) ? perMonth : 0;
                // What was made, over the months the game kept: harvests come in batches, and a farm just planted has
                // given nothing yet. Nothing comes in while every farm or machine making it is paused or stopped.
                double average = product is null ? balance.YearMade
                    : FixRules.AllStopped(MakersFor(product)) ? 0
                    : _productMonths(product) is { Made.Count: > 0 } months ? FoodRules.AverageMade(months.Made)
                    : balance.YearMade;
                // The market's food sits in a global buffer, which the game already counts in the product's stored
                // total; adding it again counted it twice. The larger of the two covers either case.
                double stored = Math.Max(balance.Stored, food.Stored);

                var line = new FoodBalance
                {
                    Product = food.Product,
                    Name = food.Name,
                    Category = food.Category,
                    HealthGroup = _healthGroups.Contains(food.Category),
                    Eaten = Math.Round(food.PerMonth, 2),
                    FarmAverage = Math.Round(farmAverage, 2),
                    YearMade = Math.Round(balance.YearMade, 2),
                    LastMonthMade = balance.LastMonthMade,
                    Average = Math.Round(average, 2),
                    Stored = stored,
                    OnSale = food.Satisfied,
                    PeopleDaysPerUnit = _peopleDaysPerUnit.TryGetValue(food.Product, out double peopleDays) ? peopleDays : 0,
                    MonthsLeft = food.PerMonth > average + 0.01 ? Math.Round(stored / (food.PerMonth - average), 2) : null,
                };
                line.RealMinutesLeft = line.MonthsLeft is double left ? Math.Round(_clock.RealMinutes(left), 1) : null;
                line.Verdict = VerdictOf(line);
                _foods.Add(line);
            }
        }

        return _foods;
    }

    /// <summary>Months of food one unit of the food gives; 0 for one the settlements do not eat.</summary>
    private double MonthsPerUnitOf(string product) => _monthsPerUnit.TryGetValue(product, out double months) ? months : 0;

    /// <summary>
    /// All food in months of food: each food's made, eaten and stored months turned into months of food and summed,
    /// and the stock's run-out from them as for any other stock. Null when nothing is eaten.
    /// </summary>
    private VitalsRunOut FoodRunOut()
    {
        if (_foodRunOutDone)
        {
            return _foodRunOut;
        }

        _foodRunOutDone = true;
        var foods = Foods()
            .Where(food => _foodProducts.ContainsKey(food.Product) && MonthsPerUnitOf(food.Product) > 0)
            .Select(food => (Food: food, Months: _productMonths(_foodProducts[food.Product]), PerUnit: MonthsPerUnitOf(food.Product)))
            .ToList();
        if (foods.Count == 0 || foods.All(food => food.Food.Eaten <= 0))
        {
            return null;
        }

        double now = foods.Sum(food => food.Food.Stored * food.PerUnit);
        List<double> made = FoodRules.SumInMonths(foods.Select(food => ((IReadOnlyList<double>)food.Months.Made, food.PerUnit)));
        List<double> used = FoodRules.SumInMonths(foods.Select(food => ((IReadOnlyList<double>)food.Months.Used, food.PerUnit)));
        List<double> stored = FoodRules.SumInMonths(foods.Select(food => ((IReadOnlyList<double>)food.Months.Stored, food.PerUnit)));
        _foodRunOut = FoodChainRunOut(foods, Math.Round(now, 1), made, used, stored);
        return _foodRunOut;
    }

    private static string VerdictOf(FoodBalance food)
    {
        if (food.Average <= 0.01 && food.Eaten > 0)
        {
            return "not made: on sale only until the stock is gone";
        }

        return IsShort(food)
            ? $"short {Format(food.Eaten - food.Average)}/month, stock lasts {LastsFor(food)}"
            : "keeps up";
    }

    /// <summary>"~35 min (35 game months)": real time first, at the speed the game runs.</summary>
    private static string LastsFor(FoodBalance food) => food.MonthsLeft is double months && food.RealMinutesLeft is double minutes
        ? $"{RunOutRules.FormatMinutes(minutes)} ({Format(months)} game months)"
        : "as long as it is made";

    #endregion
}

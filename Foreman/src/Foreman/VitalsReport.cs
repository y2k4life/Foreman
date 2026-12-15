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
internal sealed class VitalsReport
{
    /// <summary>A power dip within this many game seconds counts as short now (red); older ones in the minute, watch.</summary>
    private const int ShortNowSeconds = 2;

    /// <summary>Health (%) below which one lost food group (-4%) or more pollution takes it below 0%.</summary>
    private const double HealthWatch = 5;

    private static readonly string[] s_fertilizerIds = { "Product_Fertilizer", "Product_Fertilizer2", "Product_FertilizerOrganic" };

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
    private readonly List<Supply> _supplies = new List<Supply>();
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
            foreach (Settlement settlement in settlements.Value.Settlements)
            {
                foreach (var food in settlement.FoodTypesMap.Values)
                {
                    _foodProducts[food.Prototype.Product.Id.Value] = food.Prototype.Product;
                    if (food.Category.Prototype.HasHealthBenefit)
                    {
                        _healthGroups.Add(food.Category.Prototype.Id.Value);
                    }
                }
            }
        }

        FindSupplies();
    }

    public VitalsResponse Build()
    {
        var rows = new List<VitalsRow>
        {
            Power(),
            Maintenance(),
            Supplies(),
            Workers(),
            Food(),
            Health(),
            Unity(),
            Housing(),
            Needs(),
            Waste(),
        };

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

    #region Supplies

    /// <summary>A product something vital runs on, and what uses it.</summary>
    private sealed class Supply
    {
        public Supply(ProductProto product) => Product = product;

        public ProductProto Product { get; }

        public List<string> Uses { get; } = new List<string>();

        /// <summary>The fertilizers running machines make from it (organic fertilizer into Fertilizer I).</summary>
        public List<ProductProto> MadeInto { get; } = new List<ProductProto>();

        public bool IsOnlyFor(string use) => Uses.Count == 1 && Uses[0] == use;

        /// <summary>Used only by the farms and to make fertilizer: judged by the fertilizer it is made into.</summary>
        public bool IsFertilizerOnly => Uses.All(use => use == "farms" || use == "fertilizer");
    }

    /// <summary>One supply as the row checks it on its own, before its end use is looked at.</summary>
    private sealed class SupplyCheck
    {
        public Supply Supply { get; set; }

        public ProductBalance Balance { get; set; }

        public VitalsLevel Level { get; set; }

        public string State { get; set; }

        public VitalsRunOut RunOut { get; set; }

        public bool Holds => Level == VitalsLevel.Ok && (RunOut is null || RunOut.Level == VitalsLevel.Ok);
    }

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

    private ProductProto FindProduct(string id) =>
        _protos is not null && _protos.TryGetProto(new ProductProto.ID(id), out ProductProto product) ? product : null;

    private Supply AddSupply(ProductProto product, string use)
    {
        if (product is null || !product.IsStorable)
        {
            return null;
        }

        Supply supply = _supplies.FirstOrDefault(s => s.Product == product);
        if (supply is null)
        {
            supply = new Supply(product);
            _supplies.Add(supply);
        }

        if (!supply.Uses.Contains(use))
        {
            supply.Uses.Add(use);
        }

        return supply;
    }

    /// <summary>
    /// Products a breakdown would cascade from: diesel (trucks, excavators), what the boilers burn, what the maintenance
    /// depots take in, and the farms' fertilizer with what it is made from. Taken from the recipes the running machines
    /// have assigned.
    /// </summary>
    private void FindSupplies()
    {
        AddSupply(FindProduct("Product_Diesel"), "vehicles");

        List<ProductProto> fertilizers = s_fertilizerIds.Select(FindProduct).Where(product => product is not null).ToList();
        bool hasFarms = _entities.GetAllEntitiesOfType<Farm>().Any();
        if (hasFarms)
        {
            fertilizers.ForEach(fertilizer => AddSupply(fertilizer, "farms"));
        }

        IEnumerable<Machine> running = _entities.GetAllEntitiesOfType<Machine>()
            .Where(machine => !machine.IsPaused)
            .OrderBy(machine => machine.Id.Value);

        foreach (Machine machine in running)
        {
            foreach (var recipe in machine.RecipesAssigned.AsEnumerable())
            {
                List<ProductProto> outputs = recipe.AllOutputs.AsEnumerable().Select(output => output.Product).ToList();
                string use = UseOf(machine, outputs, hasFarms ? fertilizers : null);
                if (use is null)
                {
                    continue;
                }

                foreach (var input in recipe.AllInputs.AsEnumerable())
                {
                    if (use == "fertilizer" && input.Product.Id.Value == "Product_Water")
                    {
                        continue;
                    }

                    Supply supply = AddSupply(input.Product, use);
                    if (use != "fertilizer" || supply is null)
                    {
                        continue;
                    }

                    foreach (ProductProto fertilizer in outputs.Where(fertilizers.Contains))
                    {
                        if (fertilizer != input.Product && !supply.MadeInto.Contains(fertilizer))
                        {
                            supply.MadeInto.Add(fertilizer);
                        }
                    }
                }
            }
        }
    }

    private static string UseOf(Machine machine, List<ProductProto> outputs, List<ProductProto> fertilizers)
    {
        if (machine is MaintenanceDepot)
        {
            return "maintenance";
        }

        if (outputs.Any(output => output.Id == Ids.Products.SteamHi || output.Id == Ids.Products.SteamSp))
        {
            return "boilers";
        }

        return fertilizers is not null && outputs.Any(fertilizers.Contains) ? "fertilizer" : null;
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
        double minCharge = generatorShafts.Count > 0 ? generatorShafts.Min(shaft => shaft.ChargePct) : 100;
        double limit = Math.Min(generatorShafts.Sum(shaft => shaft.TurbinesMaxKw), generatorShafts.Sum(shaft => shaft.GeneratorsMaxKw));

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

        if (minCharge < 25)
        {
            level = Worse(level, VitalsLevel.Watch);
            why.Add($"a generator shaft is down to {Format(minCharge)}% charge: the turbines are not keeping up");
        }

        if (generatorShafts.Count > 0 && recent.DemandMaxKw > limit * 0.8)
        {
            level = Worse(level, VitalsLevel.Watch);
            why.Add($"peak demand {FormatPower(recent.DemandMaxKw)} is over 80% of what the generator shafts can give ({FormatPower(limit)})");
        }

        if (idleShafts.Count > 0)
        {
            why.Add($"note: {idleShafts.Count} shaft(s) have turbines but no generators (shaft " +
                $"{string.Join(", ", idleShafts.Select(shaft => shaft.Id))}): their steam makes no electricity");
        }

        string status = $"demand {FormatPower(grid.DemandKw)} (peak {FormatPower(recent.DemandMaxKw)} in {recent.Seconds} s), " +
            $"generators up to {FormatPower(limit)} if the boilers give enough steam";
        var row = new VitalsRow("POWER", level, status, JoinOr(why, "met every step; see the power page for each plant"));

        // "On paper": the game's capacity counts generators that may lack steam or fuel, and a month's use hides the
        // peaks; the fuels are under SUPPLIES and the drops are the rule above.
        // No grid yet (nothing made or used power in the months read): 0 headroom is not a shortage.
        List<double> used = Series("power.consumed");
        if (!used.Any(kw => kw > 0) && grid.DemandKw <= 0)
        {
            return row;
        }

        List<double> headroom = Minus(Series("power.capacity"), used);
        return RunOutRules.Apply(row, LevelRunOut("power headroom on paper", "kW", headroom.LastOrDefault(), headroom, 0, "0 kW"));
    }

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
                level = VitalsLevel.Critical;
                why.Add(kind.Capacity <= 0
                    ? $"no {kind.Name} depot or storage yet, and buildings need {Format(kind.NeededPerMonth)}/month: build a maintenance depot before they break down"
                    : $"{kind.Name} is EMPTY: buildings and vehicles break down, including the ones that make maintenance");
            }
            else if (kind.Capacity > 0 && kind.Stored >= kind.Capacity * 0.9)
            {
                // A full stock is not an alert: the depots wait for room, so made < used is normal.
                why.Add($"{kind.Name} near full: the depots wait for room, so made < used is normal");
            }
            else if (kind.NeededPerMonth > 0 || kind.ConsumedLastMonth > 0)
            {
                VitalsRunOut runOut = StockRunOut($"{kind.Name} stock", "units", kind.Stored,
                    Series($"maintenance.{kind.Product}.produced"), Series($"maintenance.{kind.Product}.consumed"),
                    Series($"maintenance.{kind.Product}.stock"));
                runOuts.Add(runOut);
                why.Add(runOut.Text);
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

    private VitalsRow Supplies()
    {
        if (_products is null)
        {
            return new VitalsRow("SUPPLIES", VitalsLevel.Watch, "not available", "the products manager did not resolve");
        }

        bool powerShort = _power.Recent?.ShortTicks > 0;
        var checks = new List<SupplyCheck>();
        foreach (Supply supply in _supplies)
        {
            ProductBalance balance = BalanceOf(supply.Product);
            if (!balance.IsUsed)
            {
                continue;
            }

            // A fuel only the boilers burn matters through power, and what fertilizer is made from through the
            // fertilizer: worth fixing, not a spiral, so their run-out stops at watch too.
            bool capped = (supply.IsOnlyFor("boilers") && !powerShort) || supply.IsOnlyFor("fertilizer");
            var check = new SupplyCheck { Supply = supply, Balance = balance };
            if (balance.Stored <= 0)
            {
                // No stock: fed straight from its maker by pipe or belt (oil from distillation to the boilers).
                bool keepsUp = balance.LastMonthMade >= balance.LastMonthUsed * 0.95 && balance.YearMade >= balance.YearUsed * 0.95;
                check.Level = keepsUp ? VitalsLevel.Ok : VitalsLevel.Critical;
                check.State = keepsUp ? "fed straight through" : "EMPTY, made slower than used";
            }
            else
            {
                ProductMonths months = _productMonths(supply.Product);
                check.RunOut = StockRunOut($"{supply.Product.Strings.Name.TranslatedString} stock", "units", balance.Stored,
                    months.Made, months.Used, months.Stored, capped ? VitalsLevel.Watch : VitalsLevel.Critical);
                // Now it is fine (there is stock); how soon it runs out is the run-out, which the row takes below.
                check.Level = VitalsLevel.Ok;
                check.State = RunOutRules.ShortText(check.RunOut);
            }

            // A fuel only the boilers burn matters through power: while every step of demand is met, other boilers make
            // up for it. Worth fixing, not a spiral.
            if (check.Level == VitalsLevel.Critical && supply.IsOnlyFor("boilers") && !powerShort)
            {
                check.Level = VitalsLevel.Watch;
                check.State += " (power still met)";
            }

            // What fertilizer is made from matters through the fertilizer itself, which is checked on its own.
            if (check.Level == VitalsLevel.Critical && supply.IsOnlyFor("fertilizer"))
            {
                check.Level = VitalsLevel.Watch;
                check.State += " (fertilizer checked on its own)";
            }

            checks.Add(check);
        }

        // What is only made into another fertilizer is judged by that fertilizer: while it holds, the input's run-out is
        // shown but does not raise the row (organic fertilizer into Fertilizer I).
        var madeInto = checks
            .Where(check => check.Supply.IsFertilizerOnly && check.Supply.MadeInto.Count > 0)
            .ToDictionary(check => check.Supply.Product.Id.Value,
                check => (IReadOnlyCollection<string>)check.Supply.MadeInto.Select(product => product.Id.Value).ToList());
        var holding = new HashSet<string>(checks.Where(check => check.Holds).Select(check => check.Supply.Product.Id.Value));
        ISet<string> covered = EndUseRules.Covered(madeInto, holding);

        var worst = VitalsLevel.Ok;
        // Worst first, then the soonest run-out: "Mechanical Parts 40, empty in ~13 min · Diesel 400, holds".
        var why = new List<(VitalsLevel Level, double Minutes, string Text)>();
        var runOuts = new List<VitalsRunOut>();
        foreach (SupplyCheck check in checks)
        {
            VitalsLevel level = check.Level;
            string state = check.State;
            VitalsRunOut runOut = check.RunOut;
            if (covered.Contains(check.Supply.Product.Id.Value) && !check.Holds)
            {
                string ends = string.Join(", ", check.Supply.MadeInto.Select(product => product.Strings.Name.TranslatedString));
                level = VitalsLevel.Ok;
                runOut = null;
                state += $" (made into {ends}, which {(check.Supply.MadeInto.Count > 1 ? "hold" : "holds")})";
            }

            if (runOut is not null)
            {
                runOuts.Add(runOut);
            }

            worst = Worse(worst, level);
            VitalsLevel order = runOut is not null ? Worse(level, runOut.Level) : level;
            double minutes = runOut?.RealMinutesLeft ?? double.MaxValue;
            string stock = check.Balance.Stored > 0 ? $" {Format(check.Balance.Stored)}" : "";
            why.Add((order, minutes, $"{check.Supply.Product.Strings.Name.TranslatedString}{stock}, {state}"));
        }

        var row = new VitalsRow("SUPPLIES", worst, $"{why.Count} products that power, vehicles, maintenance and farms run on",
            JoinOr(why.OrderByDescending(w => w.Level).ThenBy(w => w.Minutes).Select(w => w.Text).ToList(), "nothing found to check", " · "));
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

        if (_population.WorkersWithheld > 0)
        {
            return new VitalsRow("WORKERS", VitalsLevel.Critical, status,
                $"{_population.WorkersWithheld} withheld: people are starving and hold back up to 30% of workers");
        }

        if (free < 0)
        {
            return new VitalsRow("WORKERS", VitalsLevel.Critical, status,
                "buildings without workers stop; pause the least needed ones or add housing");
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

        // The game's own months of food per settlement, as real minutes, but only while food is eaten faster than it
        // is made: the game's figure assumes nothing more is made. The settlement that runs out first counts.
        List<FoodBalance> foods = Foods();
        double eaten = foods.Sum(food => food.Eaten);
        double made = foods.Where(food => food.Eaten > 0).Sum(food => food.Average);
        bool several = _settlements.Count(settlement => settlement.Population > 0) > 1;
        VitalsRunOut foodLeft = RunOutRules.Worst(_settlements
            .Where(settlement => settlement.Population > 0)
            .Select(settlement => RunOutRules.Food(several ? $"food in settlement {settlement.Id}" : "food",
                settlement.MonthsOfFood, eaten, made, _clock)));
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

        // One food running out only costs its group's health bonus (-4%) when no other food of that group keeps up;
        // people eat its share from the rest. A watch, never a spiral by itself.
        foreach (FoodBalance food in foods.Where(food => IsShort(food) && _clock.LevelOf(food.RealMinutesLeft, VitalsLevel.Watch) != VitalsLevel.Ok))
        {
            bool covered = foods.Any(other => other.Category == food.Category && other.Product != food.Product
                && !IsShort(other) && other.Average > 0.01);
            string line = $"{food.Name} made {Format(food.Average)}/month on average, eaten {Format(food.Eaten)}/month: " +
                $"{Format(food.Stored)} stored lasts {LastsFor(food)}";
            if (covered)
            {
                why.Add($"{line} (other {GroupName(food.Category)} foods keep up: no bonus lost)");
            }
            else
            {
                level = Worse(level, VitalsLevel.Watch);
                why.Add($"{line} (the only {GroupName(food.Category)} food that is made: -4% health on the days it is out)");
            }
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

    /// <summary>Free housing (housing − people) heading for 0; worth fixing, not a spiral, so no worse than watch.</summary>
    private VitalsRow Housing() => RunOutRules.Apply(HousingNow(), LevelRunOut("free housing", "people", _population.FreeHousing,
        Minus(Series("people.housing"), Series("people.population")), 0, "0 free", VitalsLevel.Watch));

    private VitalsRow HousingNow()
    {
        string status = $"{_population.Population} people, housing {_population.HousingCapacity}, {_population.FreeHousing} free";
        if (_population.Homeless > 0)
        {
            return new VitalsRow("HOUSING", VitalsLevel.Watch, status,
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
            .Where(farm => !farm.Paused)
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
                double average = farmAverage > 0 ? farmAverage : balance.YearMade;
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
                    MonthsLeft = food.PerMonth > average + 0.01 ? Math.Round(stored / (food.PerMonth - average), 2) : null,
                };
                line.RealMinutesLeft = line.MonthsLeft is double left ? Math.Round(_clock.RealMinutes(left), 1) : null;
                line.Verdict = VerdictOf(line);
                _foods.Add(line);
            }
        }

        return _foods;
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

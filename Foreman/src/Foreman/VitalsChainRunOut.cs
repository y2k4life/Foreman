using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Maintenance;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.Recipes;
using Mafi.Core.Products;

namespace Foreman;

/// <summary>
/// The run-out from the makers' state now (<see cref="ChainRules"/>, "can make now", agreed 2026-12-22): each stock's
/// makers as they are, two links deep, the weakest input setting the pace; then hysteresis (<see cref="LevelMemory"/>):
/// worse at once, better only after it held for the lead time. Today's trend rule stays for a stock nothing visible
/// makes.
/// </summary>
internal sealed partial class VitalsReport
{
    /// <summary>Game months from a fix to food being back: a crop has to grow.</summary>
    private const double FoodLeadMonths = 6;

    /// <summary>Game months from a fix to fuel, maintenance or a supply being back: unpause, a building.</summary>
    private const double ShortLeadMonths = 1;

    /// <summary>Game months from an empty maintenance pool to breakdowns: buildings hold their own points.</summary>
    private const double MaintenanceHarmMonths = 6;

    private LevelMemory _memory;
    private int _gameDay;

    // What the chain run-out was given on this read, by key, when recording (the /vitals/inputs route).
    private Dictionary<string, VitalsStockInputs> _recorded;

    /// <summary>Keeps what the chain run-out is given, for <see cref="Recorded"/>.</summary>
    public VitalsReport WithRecording()
    {
        _recorded = new Dictionary<string, VitalsStockInputs>();
        return this;
    }

    /// <summary>What the chain run-out was given on this read, with the levels given and shown; empty unless recording.</summary>
    public List<VitalsStockInputs> Recorded => _recorded?.Values.ToList() ?? new List<VitalsStockInputs>();

    /// <summary><see cref="ChainRules.Stock"/>, recording what it was given when recording.</summary>
    private VitalsRunOut ChainStock(string key, string measure, string unit, double stored, double capacity, List<double> used,
        List<ChainMaker> makers, double leadMonths, double harmAfterMonths, VitalsLevel max = VitalsLevel.Critical, List<double> storedMonths = null)
    {
        VitalsRunOut runOut = ChainRules.Stock(measure, unit, stored, capacity, used, makers, leadMonths, harmAfterMonths, _clock, max, storedMonths);
        if (_recorded is not null)
        {
            _recorded[key] = ChainRecord.Of(key, measure, unit, stored, capacity, used, makers, leadMonths, harmAfterMonths, max, storedMonths, runOut);
        }

        return runOut;
    }

    /// <summary>Keeps the levels across reads for hysteresis; <paramref name="gameDay"/> is days since the game started.</summary>
    public VitalsReport WithMemory(LevelMemory memory, int gameDay)
    {
        _memory = memory;
        _gameDay = gameDay;
        return this;
    }

    /// <summary>
    /// A stored supply's run-out from its makers now; today's trend rule when nothing visible makes it. Held by the
    /// hysteresis per product and cap.
    /// </summary>
    private VitalsRunOut SupplyRunOut(ProductProto product, string measure, double stored, ProductMonths months, VitalsLevel max)
    {
        List<ChainMaker> makers = ChainMakersFor(product, 1, new Dictionary<ProductProto, ChainInput>());
        // Nothing uses it now: it holds (the chain rule with no makers says so, from the use alone).
        VitalsRunOut runOut = makers.Count > 0 || ChainRules.NotUsedNow(months.Used)
            ? ChainStock($"supply.{product.Id.Value}.{max}", measure, "units", stored, double.MaxValue, months.Used, makers, ShortLeadMonths, 0, max, months.Stored)
            : StockRunOut(measure, "units", stored, months.Made, months.Used, months.Stored, max);
        return Held($"supply.{product.Id.Value}.{max}", runOut, ShortLeadMonths);
    }

    /// <summary>A maintenance tier's run-out from its depots now; harm comes 6 game months after the pool is empty.</summary>
    private VitalsRunOut MaintenanceChainRunOut(MaintenanceKind kind, string measure, List<double> made, List<double> used, List<double> stored)
    {
        List<ChainMaker> makers = _protos is not null && _protos.TryGetProto(new Mafi.Core.Prototypes.Proto.ID(kind.Product), out ProductProto product)
            ? ChainMakersFor(product, 1, new Dictionary<ProductProto, ChainInput>())
            : new List<ChainMaker>();
        if (makers.Count == 0 && kind.Capacity > 0 && kind.Stored >= kind.Capacity * 0.9)
        {
            return null;
        }

        VitalsRunOut runOut = makers.Count > 0
            ? ChainStock($"maintenance.{kind.Product}", measure, "units", kind.Stored, kind.Capacity > 0 ? kind.Capacity : double.MaxValue, used, makers,
                ShortLeadMonths, MaintenanceHarmMonths, storedMonths: stored)
            : StockRunOut(measure, "units", kind.Stored, made, used, stored);
        return Held($"maintenance.{kind.Product}", runOut, ShortLeadMonths);
    }

    /// <summary>
    /// All food in months of food from the farms and food makers now (each food's makers scaled by the months of food a
    /// unit gives); Critical now when every food market is paused (the food in storage does not reach anyone).
    /// </summary>
    private VitalsRunOut FoodChainRunOut(List<(FoodBalance Food, ProductMonths Months, double PerUnit)> foods, double now,
        List<double> made, List<double> used, List<double> stored)
    {
        (int markets, int open) = FoodMarkets();
        if (markets > 0 && open == 0)
        {
            return Held("food", new VitalsRunOut
            {
                Measure = "food",
                Unit = "months of food",
                Now = now,
                Line = "eaten",
                State = "now",
                MaxLevel = VitalsLevel.Critical,
                Level = VitalsLevel.Critical,
                GameMonthsLeft = 0,
                RealMinutesLeft = 0,
                Text = $"food: every food market is paused ({markets}): nobody can get the food in storage",
            }, FoodLeadMonths);
        }

        var inputs = new Dictionary<ProductProto, ChainInput>();
        List<ChainMaker> makers = foods
            .SelectMany(food => ChainMakersFor(_foodProducts[food.Food.Product], food.PerUnit, inputs))
            .ToList();
        VitalsRunOut runOut = makers.Count > 0
            ? ChainStock("food", "food", "months of food", now, double.MaxValue, used, makers, FoodLeadMonths, 0)
            : StockRunOut("food", "months of food", now, made, used, stored);
        return Held("food", runOut, FoodLeadMonths);
    }

    /// <summary>The food markets built, and how many of them are not paused.</summary>
    private (int Markets, int Open) FoodMarkets()
    {
        List<SettlementFoodModule> markets = _entities.GetAllEntitiesOfType<SettlementFoodModule>().Where(market => market.IsConstructed).ToList();
        return (markets.Count, markets.Count(market => !market.IsPaused));
    }

    /// <summary>
    /// The makers of a product as the chain rule takes them: full rate × <paramref name="scale"/> (months of food a unit
    /// gives, 1 for the rest), their state now and, for machines, the stored inputs of their recipe. Inputs are shared
    /// through <paramref name="inputs"/>, so makers on the same input draw on the same stock.
    /// </summary>
    private List<ChainMaker> ChainMakersFor(ProductProto product, double scale, Dictionary<ProductProto, ChainInput> inputs)
    {
        var makers = new List<ChainMaker>();
        double madeLastMonth = BalanceOf(product).LastMonthMade;
        foreach ((MakerState state, MachineRecipeBinding? binding, bool rainFed, bool observed) in MakerEntries(product))
        {
            var uses = new List<ChainUse>();
            double outputs = binding?.Recipe.AllOutputs.AsEnumerable().Where(o => o.Product == product).Sum(o => o.Quantity.Value) ?? 0;
            if (outputs > 0)
            {
                foreach (RecipeInput input in binding.Value.Recipe.AllInputs.AsEnumerable())
                {
                    if (!input.Product.IsStorable || input.Product.Id.Value == "Product_Water")
                    {
                        continue;
                    }

                    double perUnit = input.Quantity.Value / outputs;
                    if (InputOf(input.Product, madeLastMonth * perUnit, inputs) is ChainInput chainInput)
                    {
                        uses.Add(new ChainUse(chainInput, perUnit / scale));
                    }
                }
            }

            makers.Add(new ChainMaker(state.Name, ChainStateOf(state, rainFed), state.PerMonthAtFull * scale, rainFed, uses, observed, state.WorkedShare));
        }

        return makers;
    }

    /// <summary>
    /// An input as the next link (one judgment per chain): its stock, what its own makers can make now, what its other
    /// users take (what it was used for last month, less what these makers drew), and, up to
    /// <see cref="ChainRules.MaxDepth"/> links, what its makers run on in turn. Makers short of an input that is
    /// followed count at full rate: that input limits them. Null when nothing visible makes it (bought, shipped in):
    /// its supply is not known, so it does not limit. A product already being followed (a loop) is not followed again.
    /// </summary>
    private ChainInput InputOf(ProductProto product, double drawnLastMonth, Dictionary<ProductProto, ChainInput> inputs, int depth = 1)
    {
        if (inputs.TryGetValue(product, out ChainInput known))
        {
            return known;
        }

        // Marks it as being followed: a loop back to it finds null and stops.
        inputs[product] = null;
        List<(MakerState State, MachineRecipeBinding? Binding, bool RainFed, bool Observed)> makers = MakerEntries(product);
        ChainInput input = null;
        if (makers.Count > 0)
        {
            ProductBalance balance = BalanceOf(product);
            var uses = new List<ChainUse>();
            if (depth < ChainRules.MaxDepth)
            {
                foreach ((MachineRecipeBinding binding, double outputs) in makers
                    .Where(maker => maker.Binding.HasValue && ChainStateOf(maker.State, maker.RainFed) != ChainMakerState.Stopped)
                    .Select(maker => (maker.Binding.Value, maker.Binding.Value.Recipe.AllOutputs.AsEnumerable().Where(o => o.Product == product).Sum(o => o.Quantity.Value)))
                    .Where(entry => entry.Item2 > 0)
                    .GroupBy(entry => entry.Item1.Recipe)
                    .Select(group => group.First()))
                {
                    foreach (RecipeInput recipeInput in binding.Recipe.AllInputs.AsEnumerable())
                    {
                        if (!recipeInput.Product.IsStorable || recipeInput.Product.Id.Value == "Product_Water" || uses.Any(use => use.Input.Name == recipeInput.Product.Strings.Name.TranslatedString))
                        {
                            continue;
                        }

                        double perUnit = recipeInput.Quantity.Value / outputs;
                        if (InputOf(recipeInput.Product, balance.LastMonthMade * perUnit, inputs, depth + 1) is ChainInput next)
                        {
                            uses.Add(new ChainUse(next, perUnit));
                        }
                    }
                }
            }

            // Short of an input that is followed: that input limits them, so they count at full rate.
            double canMake = makers
                .Where(maker => ChainStateOf(maker.State, maker.RainFed) == ChainMakerState.Making
                    || (uses.Count > 0 && ChainStateOf(maker.State, maker.RainFed) == ChainMakerState.Starved && !maker.RainFed))
                .Sum(maker => maker.State.PerMonthAtFull);
            double others = Math.Max(0, balance.LastMonthUsed - drawnLastMonth);
            input = new ChainInput(product.Strings.Name.TranslatedString, balance.Stored, canMake, others, uses);
        }

        inputs[product] = input;
        return input;
    }

    /// <summary>
    /// Making (working, or full of the very product: a backlog), stopped (paused, broken, no workers, out of water, a
    /// by-product with nowhere to go, ...) or starved. A rain-fed farm out of water is waiting for rain, not stopped:
    /// it counts as an uncertain maker.
    /// </summary>
    private static ChainMakerState ChainStateOf(MakerState maker, bool rainFed)
    {
        if (rainFed && !maker.Paused && maker.State == "NotEnoughWater")
        {
            return ChainMakerState.Making;
        }

        if (FixRules.IsStopped(maker.State, maker.Paused))
        {
            return ChainMakerState.Stopped;
        }

        return maker.State == "NotEnoughInput" ? ChainMakerState.Starved : ChainMakerState.Making;
    }

    /// <summary>The run-out at the level the hysteresis holds it at; the text says so when it holds it higher.</summary>
    private VitalsRunOut Held(string key, VitalsRunOut runOut, double leadMonths)
    {
        if (runOut is null || _memory is null)
        {
            return runOut;
        }

        VitalsLevel held = _memory.Hold(key, runOut.Level, _gameDay, leadMonths);
        if (_recorded is not null && _recorded.TryGetValue(key, out VitalsStockInputs record))
        {
            record.Shown = held;
        }

        if (held > runOut.Level)
        {
            runOut.Text += $"; kept at {held.ToString().ToLowerInvariant()} until it is better for {leadMonths:0} game month{(leadMonths == 1 ? "" : "s")}";
            runOut.Level = held;
        }

        return runOut;
    }
}

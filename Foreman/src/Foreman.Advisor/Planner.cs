using System.Globalization;
using System.Text;
using Foreman.Application.Domain.Recipes;

namespace Foreman.Advisor;

/// <summary>
/// Plans a production chain: for a target product and rate, picks a producer for every product
/// (user choice, else a default heuristic), and walks inputs back to raw resources.
/// By-products are used greedily to cover later demand for the same product.
/// With a save's data (<see cref="GameData.WithState"/>) the rates include its multipliers, and recipes the save
/// has not unlocked are used only when nothing unlocked makes the product; each one is marked with the research it needs.
/// </summary>
public sealed class Planner
{
    private const double EPS = 1e-6;
    private const int MaxSteps = 5000;

    /// <summary>Added per building-minute of a locked producer: far above any real route, so it only wins when nothing unlocked works.</summary>
    private const double LockedPenalty = 1e5;

    private readonly GameData _data;
    private readonly Dictionary<string, string> _choices;
    private readonly HashSet<string> _stopAt;
    private readonly bool _includePower;
    private readonly bool _useUnlocks;

    private readonly Dictionary<string, double> _cost = new(StringComparer.OrdinalIgnoreCase);
    private int _steps;
    private readonly Dictionary<string, double> _deferred = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _surplus = [];
    private readonly Dictionary<string, double> _machines = [];
    private readonly Dictionary<string, double> _raw = [];
    private readonly Dictionary<string, (string chosen, List<string> alternatives, string reason)> _decisions = [];
    private readonly SortedSet<string> _warnings = [];

    /// <param name="anyRecipe">Plan with every recipe as if unlocked (planning ahead); multipliers still apply.</param>
    public Planner(GameData data, IDictionary<string, string> choices, IEnumerable<string> stopAt, bool includePower, bool anyRecipe = false)
    {
        _data = data;
        _choices = new Dictionary<string, string>(choices, StringComparer.OrdinalIgnoreCase);
        _stopAt = new HashSet<string>(stopAt, StringComparer.OrdinalIgnoreCase);
        _includePower = includePower;
        _useUnlocks = data.State != null && !anyRecipe;
    }

    private bool IsLocked(Producer producer) => _data.State != null && !_data.IsUnlocked(producer);

    public string Plan(string product, double perMinute)
    {
        ComputeCosts();
        Solve(product, perMinute, NewPath());

        // Deferred demand (loops such as refinery <-> steam boiler, and electricity used by buildings,
        // including the power plants' own chain) is planned in rounds. A loop that makes more than it
        // uses shrinks every round; one that doesn't is reported instead of growing forever.
        // Amounts deferred from different places can add up, so a single bigger round is fine;
        // only a product whose deferred amount keeps growing for 3 rounds in a row is a runaway loop.
        var previous = new Dictionary<string, double>();
        var growing = new Dictionary<string, int>();
        for (int round = 0; round < 60 && _deferred.Values.Any(v => v > EPS); round++)
        {
            var batch = _deferred.Where(x => x.Value > EPS).ToList();
            _deferred.Clear();
            foreach (var (p, amount) in batch)
            {
                bool grew = previous.TryGetValue(p, out double last) && amount >= last * 0.999;
                growing[p] = grew ? growing.GetValueOrDefault(p) + 1 : 0;
                if (growing[p] >= 3)
                {
                    _raw[p] = _raw.GetValueOrDefault(p) + amount;
                    _warnings.Add(p == GameData.Electricity
                        ? $"The chosen power chain uses more electricity than it produces (e.g. an electric boiler feeding turbines); "
                            + $"{Fmt(amount)} kW left unplanned. Choose a different steam or power source."
                        : $"The loop through {p} uses more than it makes; {Fmt(amount)}{Unit(p)} left as an external input. "
                            + "Use choices or stopAt to change it.");
                    continue;
                }

                previous[p] = amount;
                Solve(p, amount, NewPath());
            }
        }

        foreach (var (p, amount) in _deferred.Where(x => x.Value > EPS))
        {
            _raw[p] = _raw.GetValueOrDefault(p) + amount;
            _warnings.Add($"Loop through {p} did not settle; {Fmt(amount)}{Unit(p)} left as an external input.");
        }

        return Format(product, perMinute);
    }

    /// <summary>
    /// Estimated cost of one unit of each product: raw resources cost 1 per unit, each producer adds 1 per
    /// building-minute (favouring faster buildings). Iterated to a fixpoint; products only obtainable
    /// through loops (e.g. scrap recycling) stay at infinity and are never picked by default.
    /// </summary>
    private void ComputeCosts()
    {
        foreach (Product p in _data.Products.Values)
        {
            // Radioactive "raw" inputs (nuclear fuels whose production isn't exported) get no cost,
            // so nuclear routes are only used when chosen explicitly.
            _cost[p.Id] = _stopAt.Contains(p.Id) ? 1.0
                : p.IsRawResource && p.Radioactivity == 0 ? 1.0
                : double.PositiveInfinity;
        }

        for (int pass = 0; pass < 100; pass++)
        {
            bool changed = false;
            foreach (Producer producer in _data.Producers.Values)
            {
                double inputCost = OverheadCost(producer);
                foreach (Quantity input in producer.Inputs)
                {
                    inputCost += input.Value * _cost.GetValueOrDefault(input.Product, double.PositiveInfinity);
                }

                if (double.IsInfinity(inputCost))
                {
                    continue;
                }

                foreach (Quantity output in producer.Outputs)
                {
                    double net = output.Value - producer.InputRate(output.Product);
                    if (net <= EPS || _stopAt.Contains(output.Product))
                    {
                        continue;
                    }

                    double cost = inputCost / net;
                    if (cost < _cost.GetValueOrDefault(output.Product, double.PositiveInfinity) - 1e-9)
                    {
                        _cost[output.Product] = cost;
                        changed = true;
                    }
                }
            }

            if (!changed)
            {
                break;
            }
        }
    }

    private void Solve(string p, double amount, HashSet<string> path)
    {
        if (amount <= EPS)
        {
            return;
        }

        if (++_steps > MaxSteps)
        {
            if (_steps == MaxSteps + 1)
            {
                _warnings.Add($"Stopped after {MaxSteps} steps; the plan is incomplete.");
            }

            return;
        }

        double fromSurplus = Math.Min(amount, _surplus.GetValueOrDefault(p));
        if (fromSurplus > 0)
        {
            _surplus[p] -= fromSurplus;
            amount -= fromSurplus;
            if (amount <= EPS)
            {
                return;
            }
        }

        Producer? producer = _stopAt.Contains(p) ? null : Choose(p);
        if (producer == null)
        {
            _raw[p] = _raw.GetValueOrDefault(p) + amount;
            return;
        }

        double machines = amount / (producer.OutputRate(p) - producer.InputRate(p));
        _machines[producer.Key] = _machines.GetValueOrDefault(producer.Key) + machines;
        foreach (Quantity output in producer.Outputs.Where(o => o.Product != p))
        {
            _surplus[output.Product] = _surplus.GetValueOrDefault(output.Product) + output.Value * machines;
        }

        path.Add(p);
        foreach (Quantity input in producer.Inputs.Where(i => i.Product != p))
        {
            double inputAmount = input.Value * machines;
            if (path.Contains(input.Product))
            {
                Defer(input.Product, inputAmount);   // a loop: plan it in a later round
            }
            else
            {
                Solve(input.Product, inputAmount, path);
            }
        }

        if (_includePower && producer.ElectricityKw > 0)
        {
            Defer(GameData.Electricity, producer.ElectricityKw * machines);
        }

        path.Remove(p);
    }

    private void Defer(string product, double amount)
    {
        _deferred[product] = _deferred.GetValueOrDefault(product) + amount;
    }

    private static HashSet<string> NewPath() => new(StringComparer.OrdinalIgnoreCase);

    private Producer? Choose(string product)
    {
        if (_choices.TryGetValue(product, out string? key))
        {
            if (_data.Producers.TryGetValue(key, out Producer? chosen) && chosen.OutputRate(product) > chosen.InputRate(product))
            {
                Remember(product, chosen, "your choice");
                return chosen;
            }

            _warnings.Add($"Choice '{key}' does not produce {product}; using the default instead.");
        }

        Producer? best = _data.ProducersOf.GetValueOrDefault(product, [])
            .Where(x => x.OutputRate(product) > x.InputRate(product))
            .Select(x => (producer: x, cost: ProducerCost(x, product)))
            .Where(x => !double.IsInfinity(x.cost))
            .OrderBy(x => x.cost)
            .ThenBy(x => x.producer.Key, StringComparer.Ordinal)
            .Select(x => x.producer)
            .FirstOrDefault();
        if (best == null)
        {
            if (_data.ProducersOf.ContainsKey(product))
            {
                _warnings.Add($"{product} has no default route (only through recycling loops or nuclear fuel); "
                    + "treated as an external input. Use choices to pick a producer.");
            }

            return null;
        }

        Remember(product, best, _useUnlocks && IsLocked(best)
            ? "nothing unlocked makes it; lowest estimated cost among locked"
            : _useUnlocks ? "lowest estimated cost among unlocked" : "lowest estimated cost");
        return best;
    }

    /// <summary>
    /// Per-building cost: 1 per building-minute plus electricity. Nuclear reactors are never a default
    /// (their fuel chain isn't fully exported); they're used only when chosen.
    /// </summary>
    private double OverheadCost(Producer producer)
    {
        if (_data.Buildings.GetValueOrDefault(producer.Building)?.Kind == "NuclearReactorProto")
        {
            return double.PositiveInfinity;
        }

        return 1.0 + PowerCost(producer) + (_useUnlocks && IsLocked(producer) ? LockedPenalty : 0);
    }

    /// <summary>
    /// Cost of the electricity a producer uses. Until a finite electricity cost is known it counts as
    /// expensive, so routes that run on electricity (e.g. the electric boiler) can't make electricity look cheap.
    /// </summary>
    private double PowerCost(Producer producer)
    {
        if (producer.ElectricityKw <= 0)
        {
            return 0;
        }

        double kwCost = _cost.GetValueOrDefault(GameData.Electricity, double.PositiveInfinity);
        return producer.ElectricityKw * (double.IsInfinity(kwCost) ? 1.0 : kwCost);
    }

    private double ProducerCost(Producer producer, string product)
    {
        double cost = OverheadCost(producer);
        foreach (Quantity input in producer.Inputs)
        {
            cost += input.Value * _cost.GetValueOrDefault(input.Product, double.PositiveInfinity);
        }

        return cost / (producer.OutputRate(product) - producer.InputRate(product));
    }

    private void Remember(string product, Producer chosen, string reason)
    {
        if (_decisions.ContainsKey(product))
        {
            return;
        }

        List<string> alternatives = _data.ProducersOf.GetValueOrDefault(product, [])
            .Where(x => x.Key != chosen.Key && x.OutputRate(product) > x.InputRate(product))
            .Select(x => IsLocked(x) ? x.Key + " (locked)" : x.Key)
            .ToList();
        _decisions[product] = (chosen.Key, alternatives, reason);
    }

    private string Format(string product, double perMinute)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Plan: {Fmt(perMinute)}{Unit(product)} {_data.ProductName(product)} ({product})");
        sb.AppendLine("Rates are per minute (1 game month = 1 minute); power is in kW.");
        if (_data.State != null)
        {
            Multipliers m = _data.Multipliers;
            sb.AppendLine($"For the loaded save: crop yield {Fmt(m.FarmYieldPct)}%, crop water {Fmt(m.FarmWaterConsumptionPct)}%, "
                + $"maintenance use {Fmt(m.MaintenanceConsumptionPct)}%, depot output {Fmt(m.MaintenanceProductionPct)}%; "
                + (_useUnlocks
                    ? "unlocked recipes first (anyRecipe=true plans with every recipe)."
                    : "every recipe allowed, unlocked or not."));
        }

        sb.AppendLine();
        sb.AppendLine("Buildings (exact count -> built):");
        var research = new SortedSet<string>(StringComparer.Ordinal);
        double electricity = 0;
        double electricityBuilt = 0;
        double computing = 0;
        int workers = 0;
        var maintenance = new Dictionary<string, double>();
        var buildCosts = new Dictionary<string, double>();
        foreach ((string key, double count) in _machines.OrderBy(x => x.Key))
        {
            Producer p = _data.Producers[key];
            int built = (int)Math.Ceiling(count - EPS);
            Building? b = _data.Buildings.GetValueOrDefault(p.Building);
            string missing = _data.MissingResearch(p);
            if (missing.Length > 0)
            {
                research.Add(missing);
            }

            sb.AppendLine($"  {key}  x{Fmt(count)} -> {built}   [{Describe(p, count)}]" + (missing.Length > 0 ? $"  LOCKED: needs {missing}" : ""));
            electricity += p.ElectricityKw * count;
            electricityBuilt += p.ElectricityKw * built;
            computing += p.Computing * built;
            workers += p.Workers * built;
            if (b != null)
            {
                if (b.MaintenanceProduct != null)
                {
                    maintenance[b.MaintenanceProduct] = maintenance.GetValueOrDefault(b.MaintenanceProduct) + _data.MaintenancePerMonth(b) * built;
                }

                foreach (ProductQuantity c in b.BuildCosts)
                {
                    buildCosts[c.Product] = buildCosts.GetValueOrDefault(c.Product) + c.Quantity * built;
                }
            }
        }

        if (research.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Not unlocked in this save yet (research_path shows the way there):");
            foreach (string r in research)
            {
                sb.AppendLine("  " + r);
            }
        }

        Section(sb, "Raw / external inputs", _raw);
        Section(sb, "By-products left over (need a sink, storage or export)", _surplus);

        sb.AppendLine();
        sb.AppendLine("Totals:");
        sb.AppendLine($"  Electricity used by buildings: {Fmt(electricity)} kW at exact counts, {Fmt(electricityBuilt)} kW with built counts"
            + (_includePower ? " (included in the plan above)" : " (not planned; pass includePower=true to add generators)"));
        sb.AppendLine($"  Workers: {workers}");
        if (computing > 0)
        {
            sb.AppendLine($"  Computing: {Fmt(computing)}");
        }

        if (maintenance.Count > 0)
        {
            sb.AppendLine("  Maintenance per minute: " + string.Join(", ", maintenance.Select(x => $"{_data.ProductName(x.Key)} {Fmt(x.Value)}")));
        }

        if (buildCosts.Count > 0)
        {
            sb.AppendLine("  Build costs: " + string.Join(", ", buildCosts.OrderByDescending(x => x.Value).Select(x => $"{_data.ProductName(x.Key)} {Fmt(x.Value)}")));
        }

        var withAlternatives = _decisions.Where(x => x.Value.alternatives.Count > 0).ToList();
        if (withAlternatives.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Recipe choices (override with choices=\"Product_X=Building:Recipe; ...\"):");
            foreach (var (p, d) in withAlternatives)
            {
                sb.AppendLine($"  {p} -> {d.chosen} ({d.reason}); alternatives: {string.Join(", ", d.alternatives)}");
            }
        }

        foreach (string w in _warnings)
        {
            sb.AppendLine("WARNING: " + w);
        }

        return sb.ToString();
    }

    private string Describe(Producer p, double count)
    {
        string ins = string.Join(", ", p.Inputs.Select(q => $"{_data.ProductName(q.Product)} {Fmt(q.Value * count)}{Unit(q.Product)}"));
        string outs = string.Join(", ", p.Outputs.Select(q => $"{_data.ProductName(q.Product)} {Fmt(q.Value * count)}{Unit(q.Product)}"));
        return $"{ins} -> {outs}";
    }

    private void Section(StringBuilder sb, string title, Dictionary<string, double> values)
    {
        var items = values.Where(x => x.Value > EPS).OrderByDescending(x => x.Value).ToList();
        if (items.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.AppendLine(title + ":");
        foreach (var (p, v) in items)
        {
            sb.AppendLine($"  {_data.ProductName(p)} ({p}): {Fmt(v)}{Unit(p)}");
        }
    }

    private string Unit(string product) => _data.IsPower(product) ? " kW" : "/min";

    public static string Fmt(double v) => Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture);
}

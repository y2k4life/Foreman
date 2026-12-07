using System.Text;
using Foreman.Application.Domain.Recipes;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Checks a fixed set of buildings instead of planning a chain.
///
/// 1. Running (push): every building runs as fast as its inputs allow. A product that is short is shared
///    out proportionally between its consumers, and the slow-down carries on downstream. Products nobody
///    in the list makes come from outside: unlimited unless a supply cap is given.
/// 2. Needed (pull): how much of that running time is actually used. A product's need is what the listed
///    buildings consume plus the given demand. A building's main (first) output with no consumer and no
///    demand counts as stored, so all of it is wanted. By-products never create need on their own.
/// The gap between the two is spare capacity: buildings you could idle, remove, or not build yet.
/// </summary>
public sealed class CapacityCheck
{
    private const double EPS = 1e-9;

    public sealed class Group(Producer producer, double count)
    {
        public Producer Producer { get; } = producer;
        public double Count { get; } = count;
        public double Running { get; set; } = 1;
        public double Needed { get; set; } = 1;
        public string? LimitedBy { get; set; }
        public bool IsGenerator => Producer.Outputs.Any(o => o.Product == GameData.Electricity);
        public double PowerUse => Producer.ElectricityKw;
        public string PrimaryOutput => Producer.Outputs.FirstOrDefault(o => o.Value > 0)?.Product ?? "";
    }

    private readonly GameData _data;
    private readonly List<Group> _groups;
    private readonly List<(Building building, double count)> _static;
    private readonly Dictionary<string, double> _supply;
    private readonly Dictionary<string, double> _demand;
    private readonly bool _powerInternal;

    public CapacityCheck(GameData data, List<Group> groups, List<(Building, double)> staticBuildings,
        Dictionary<string, double> supply, Dictionary<string, double> demand)
    {
        _data = data;
        _groups = groups;
        _static = staticBuildings;
        _supply = supply;
        _demand = demand;
        // Electricity is only balanced when the list has generators or a supply for it; otherwise it is
        // just reported as needed from outside.
        _powerInternal = groups.Any(g => g.IsGenerator) || supply.ContainsKey(GameData.Electricity);
    }

    private IEnumerable<Quantity> Inputs(Group g)
    {
        foreach (Quantity q in g.Producer.Inputs.Where(q => q.Value > 0))
        {
            yield return q;
        }

        if (_powerInternal && g.PowerUse > 0)
        {
            yield return new Quantity { Product = GameData.Electricity, Value = g.PowerUse };
        }
    }

    private HashSet<string> MadeInside() =>
        _groups.SelectMany(g => g.Producer.Outputs.Where(o => o.Value > 0).Select(o => o.Product)).ToHashSet();

    public string Run()
    {
        HashSet<string> inside = MadeInside();
        bool Limited(string p) => inside.Contains(p) || _supply.ContainsKey(p);

        // ---- running: scale down consumers of short products until nothing is short.
        for (int iter = 0; iter < 200; iter++)
        {
            bool changed = false;
            var made = Rates(g => g.Running, outputs: true);
            var used = Rates(g => g.Running, outputs: false);
            foreach (var (p, use) in used)
            {
                if (!Limited(p) || use <= EPS)
                {
                    continue;
                }

                double available = made.GetValueOrDefault(p) + _supply.GetValueOrDefault(p);
                if (use <= available * (1 + 1e-9))
                {
                    continue;
                }

                double ratio = available / use;
                foreach (Group g in _groups.Where(g => Inputs(g).Any(q => q.Product == p) && g.Running > EPS))
                {
                    g.Running *= ratio;
                    g.LimitedBy = p;
                    changed = true;
                }
            }

            if (!changed)
            {
                break;
            }
        }

        // ---- needed: pull back from consumption, demand and stored end products.
        var consumedBySomeone = _groups.SelectMany(g => Inputs(g).Select(q => q.Product)).ToHashSet();
        foreach (Group g in _groups)
        {
            g.Needed = g.Running;
        }

        for (int iter = 0; iter < 200; iter++)
        {
            var madeRunning = Rates(g => g.Running, outputs: true);
            var usedNeeded = Rates(g => g.Needed, outputs: false);
            bool changed = false;
            foreach (Group g in _groups)
            {
                if (g.Running <= EPS)
                {
                    continue;
                }

                double fraction = 0;
                foreach (Quantity o in g.Producer.Outputs.Where(o => o.Value > 0))
                {
                    double made = madeRunning.GetValueOrDefault(o.Product);
                    if (made <= EPS)
                    {
                        continue;
                    }

                    double want;
                    if (_demand.TryGetValue(o.Product, out double d))
                    {
                        want = usedNeeded.GetValueOrDefault(o.Product) + d;
                    }
                    else if (consumedBySomeone.Contains(o.Product))
                    {
                        want = usedNeeded.GetValueOrDefault(o.Product);
                    }
                    else if (o.Product == g.PrimaryOutput && !g.IsGenerator)
                    {
                        want = made; // end product: stored
                    }
                    else
                    {
                        continue; // by-product
                    }
                    // Outside supply covers its share before the buildings do.
                    want = Math.Max(0, want - (inside.Contains(o.Product) ? 0 : _supply.GetValueOrDefault(o.Product)));
                    fraction = Math.Max(fraction, Math.Min(1, want / made));
                }

                double needed = g.Running * fraction;
                if (Math.Abs(needed - g.Needed) > 1e-9)
                {
                    g.Needed = needed;
                    changed = true;
                }
            }

            if (!changed)
            {
                break;
            }
        }

        return Format(inside);
    }

    private Dictionary<string, double> Rates(Func<Group, double> load, bool outputs)
    {
        var result = new Dictionary<string, double>();
        foreach (Group g in _groups)
        {
            double f = g.Count * load(g);
            foreach (Quantity q in outputs ? g.Producer.Outputs : Inputs(g))
            {
                result[q.Product] = result.GetValueOrDefault(q.Product) + q.Value * f;
            }
        }

        return result;
    }

    private string Format(HashSet<string> inside)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Capacity check. Rates per minute (1 game month = 1 minute), power in kW.");
        sb.AppendLine("running = how busy the inputs let it be; needed = how much of that is actually used.");
        sb.AppendLine();
        sb.AppendLine("Buildings:");
        foreach (Group g in _groups)
        {
            double neededCount = g.Count * g.Needed;
            int keep = (int)Math.Ceiling(neededCount - 1e-6);
            string spare = g.Count - keep >= 1 ? $"; {Fmt(g.Count - keep)} spare" : "";
            string limit = g.Running < 0.999 && g.LimitedBy != null ? $"; short of {_data.ProductName(g.LimitedBy)}" : "";
            string missing = _data.MissingResearch(g.Producer);
            sb.AppendLine($"  {Fmt(g.Count)} x {g.Producer.Key}: running {Pct(g.Running)}, needed {Pct(g.Needed)} "
                + $"(= {Fmt(neededCount)} of {Fmt(g.Count)} built{spare}{limit})"
                + (missing.Length > 0 ? $"; LOCKED: needs {missing}" : ""));
        }

        foreach (var (b, count) in _static)
        {
            sb.AppendLine($"  {Fmt(count)} x {b.Id}: no recipe, counted in totals only");
        }

        var madeRun = Rates(g => g.Running, outputs: true);
        var usedRun = Rates(g => g.Running, outputs: false);
        var madeNeed = Rates(g => g.Needed, outputs: true);
        var usedNeed = Rates(g => g.Needed, outputs: false);
        var products = madeRun.Keys.Concat(usedRun.Keys).Concat(_demand.Keys).Concat(_supply.Keys)
            .Where(p => p != GameData.Electricity || _powerInternal).Distinct()
            .OrderBy(p => inside.Contains(p) ? 1 : 0).ThenBy(p => _data.ProductName(p)).ToList();

        var outside = new List<string>();
        var flows = new List<string>();
        var leftover = new List<string>();
        foreach (string p in products)
        {
            double made = madeRun.GetValueOrDefault(p), used = usedRun.GetValueOrDefault(p);
            double demand = _demand.GetValueOrDefault(p), supply = _supply.GetValueOrDefault(p);
            string name = _data.ProductName(p), u = _data.IsPower(p) ? " kW" : "";
            if (!inside.Contains(p))
            {
                string cap = _supply.ContainsKey(p) ? $" of {Fmt(supply)} supplied ({Pct(supply > 0 ? used / supply : 0)})" : "";
                outside.Add($"  {name}: {Fmt(used)}{u}{cap}" + (demand > 0 ? $"; demand {Fmt(demand)} not covered" : ""));
                continue;
            }

            double available = made + supply - used;
            string line = $"  {name}: makes {Fmt(made)}{u}, used inside {Fmt(used)}{u}";
            if (supply > 0)
            {
                line += $", plus {Fmt(supply)} supplied";
            }

            if (_demand.ContainsKey(p))
            {
                double gap = available - demand;
                line += $", demand {Fmt(demand)} -> " + (gap >= -1e-6 ? $"{Fmt(gap)}{u} spare" : $"SHORT by {Fmt(-gap)}{u}");
                flows.Add(line);
            }
            else if (used > EPS)
            {
                string extra = available > 1e-6 ? $" -> {Fmt(available)}{u} left over" + (Storable(p) ? " (stored)" : " (not storable: makers will slow down)") : "";
                flows.Add(line + extra);
            }
            else
            {
                leftover.Add($"  {name}: {Fmt(made)}{u}" + (IsEndProduct(p) ? " (end product, to storage)" : " (by-product)"));
            }
        }

        if (flows.Count > 0)
        {
            sb.AppendLine().AppendLine("Products made and used inside:");
            flows.ForEach(x => sb.AppendLine(x));
        }

        if (leftover.Count > 0)
        {
            sb.AppendLine().AppendLine("Outputs nobody in the list uses (store, sell or add a sink):");
            leftover.ForEach(x => sb.AppendLine(x));
        }

        if (outside.Count > 0)
        {
            sb.AppendLine().AppendLine("Needed from outside (mines, farms, imports, or buildings not listed), at the running rate:");
            outside.ForEach(x => sb.AppendLine(x));
        }

        // ---- totals
        double workers = _groups.Sum(g => g.Count * g.Producer.Workers) + _static.Sum(s => s.count * s.building.Workers);
        double powerRun = _groups.Sum(g => g.Count * g.Running * g.PowerUse) + _static.Sum(s => s.count * s.building.ElectricityConsumedKw);
        double powerNeed = _groups.Sum(g => g.Count * g.Needed * g.PowerUse) + _static.Sum(s => s.count * s.building.ElectricityConsumedKw);
        var maintenance = new Dictionary<string, double>();
        void AddMaintenance(string? building, double count)
        {
            Building? b = building == null ? null : _data.Buildings.GetValueOrDefault(building);
            if (b?.MaintenanceProduct != null && b.MaintenancePerMonth > 0)
            {
                maintenance[b.MaintenanceProduct] = maintenance.GetValueOrDefault(b.MaintenanceProduct) + _data.MaintenancePerMonth(b) * count;
            }
        }

        _groups.ForEach(g => AddMaintenance(g.Producer.Building, g.Count));
        _static.ForEach(s => AddMaintenance(s.building.Id, s.count));

        sb.AppendLine().AppendLine("Totals:");
        sb.AppendLine($"  Workers: {Fmt(workers)} (assigned whether busy or not)");
        sb.AppendLine($"  Electricity used by buildings: {Fmt(powerRun)} kW running, {Fmt(powerNeed)} kW at the needed rate");
        if (_powerInternal)
        {
            sb.AppendLine($"  Electricity made by listed generators: {Fmt(madeRun.GetValueOrDefault(GameData.Electricity))} kW capacity");
        }

        foreach (var (product, amount) in maintenance)
        {
            sb.AppendLine($"  Maintenance: {_data.ProductName(product)} {Fmt(amount)}/min");
            foreach (Producer depot in _data.ProducersOf.GetValueOrDefault(product, []).Where(x => x.Key.EndsWith("Recipe")).Take(3))
            {
                double rate = depot.OutputRate(product);
                if (rate <= 0)
                {
                    continue;
                }

                double n = amount / rate;
                string ins = string.Join(", ", depot.Inputs.Select(q => $"{_data.ProductName(q.Product)} {Fmt(q.Value * n)}"));
                sb.AppendLine($"    via {depot.Key}: {Fmt(n)} depots, using {ins} per minute");
            }
        }

        sb.AppendLine($"  Housing: about {Fmt(workers)} people for the workers; use settlement_needs with that number for their food, water and goods.");
        return sb.ToString();
    }

    private bool IsEndProduct(string p) => _groups.Any(g => g.PrimaryOutput == p && !g.IsGenerator);

    private bool Storable(string p) => _data.Products.TryGetValue(p, out Product? x) && x.IsStorable;

    private static string Pct(double v) => $"{Math.Round(v * 100):0}%";
}

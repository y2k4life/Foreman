using System.Text;
using Foreman.Advisor.Extensions;
using Foreman.Application.Domain;
using Foreman.Application.Domain.Buildings;
using Foreman.Application.Domain.Game;
using Foreman.Application.Domain.Network;
using Foreman.Application.Domain.Recipes;
using Foreman.Application.Machines;
using Foreman.Application.Trends;
using Foreman.Application.Vitals;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Report on the running base built from what the game measured, not from a simulation:
/// product balances (made vs used, stock, minutes until empty), each building group's measured time split
/// (working / missing input / full output / cannot work), and a diagnosis that combines the two with the
/// recipe data: overbuilt (output piling up), logistics (backed up while the product runs short, or starved
/// while the input is in stock), real shortage (an input that is itself running out), and spare capacity.
/// </summary>
internal sealed class BaseCheck
{
    private const double Starved = 20;
    private const double BackedUp = 20;
    private const double CannotWork = 10;

    /// <summary>A shortfall whose stock lasts longer than this (10 hours) is a slow drift, not a countdown.</summary>
    private const double DriftMinutes = 600;

    private readonly GameData _data;
    private readonly Dictionary<string, Balance> _balance = [];
    private readonly List<Group> _groups = [];
    private readonly List<(Building Building, int Count)> _others = [];
    private readonly List<string> _notes = [];
    private readonly string _yearLabel;
    private readonly double _yearScale;

    /// <param name="buildings">The mod's /api/v1/mod/foreman/buildings answer.</param>
    /// <param name="stats">/products/stats with the produced, consumed, stored and producedByImport series.</param>
    /// <param name="year">The longer period (lastYear, or thisYear early in the game).</param>
    /// <param name="yearLabel">Its name for the report.</param>
    /// <param name="yearScale">Turns its totals into per-minute rates (1 / months in it).</param>
    public BaseCheck(GameData data, BuildingsResponse buildings, ProductStatsResponse stats, Period year, string yearLabel, double yearScale)
    {
        _data = data;
        _yearLabel = yearLabel;
        _yearScale = yearScale;
        foreach (var (id, series) in stats.Products)
        {
            _balance[id] = new Balance
            {
                Made = series.Get("produced", Period.LastMonth),
                Used = series.Get("consumed", Period.LastMonth),
                YearMade = series.Get("produced", year) * yearScale,
                YearUsed = series.Get("consumed", year) * yearScale,
                Stored = series.Level("stored"),
                YearImported = series.Get("producedByImport", year) * yearScale,
            };
        }

        foreach (MachineGroup machines in buildings.Machines)
        {
            var recipes = machines.Recipes.Where(recipe => recipe.Length > 0).ToList();
            var producers = new List<Producer>();
            foreach (string recipe in recipes)
            {
                if (data.Producers.TryGetValue($"{machines.Building}:{recipe}", out Producer? producer))
                {
                    producers.Add(producer);
                }
                else
                {
                    _notes.Add($"{machines.Building}:{recipe} is not in the exported recipe data.");
                }
            }

            Productivity? month = machines.LastMonth;
            _groups.Add(new Group
            {
                Building = machines.Building,
                Name = machines.Name,
                Recipes = recipes,
                Count = machines.Count,
                Active = machines.Constructed - machines.Paused,
                Working = month?.Working ?? 0,
                MissingInput = month?.MissingInput ?? 0,
                FullOutput = month?.FullOutput ?? 0,
                CannotWork = month?.CannotWork ?? 0,
                Paused = month?.Paused ?? 0,
                HasMonth = month != null,
                Producers = producers,
                // Smoke stacks and dumps: everything they put out is pollution.
                IsSink = producers.Count > 0 && producers.All(producer => producer.Outputs.All(output => output.Product.Contains("Pollut"))),
            });
        }

        foreach (OtherGroup other in buildings.Others)
        {
            if (data.Buildings.TryGetValue(other.Building, out Building? building))
            {
                _others.Add((building, other.Constructed));
            }
        }
    }

    /// <summary>
    /// ImportCovered: an imported product that is short by the numbers (a month without a ship load) while it is in
    /// stock and nothing that uses it waited on input: not a shortage.
    /// </summary>
    private enum ShortKind
    {
        None,
        RunningOut,
        Delivery,
        Drift,
        ImportCovered,
    }

    /// <summary>Optional /products/sources answer for the products that run out, over the year: who makes and uses them.</summary>
    public ProductSourcesResponse? Sources { get; set; }

    /// <summary>Optional connection network (mod route /api/v1/mod/foreman/network), to name the storage behind a problem.</summary>
    public Network? Network { get; set; }

    /// <summary>
    /// Optional /api/v1/products/history at month resolution (one point per game minute) with produced, consumed and
    /// stored. With it the stock's fitted line decides: a short product whose stock holds is not running out, an
    /// uneven one whose stock falls steadily is, and the countdown follows the line.
    /// </summary>
    public ProductHistoryResponse? History { get; set; }

    /// <summary>The speed the game runs at (from the vitals route), for real minutes; 1 without it.</summary>
    public double Speed { get; set; } = 1;

    /// <summary>Game months as "~N game months (~M real min at Sx)", the way the vitals rows give time.</summary>
    private string Left(double gameMonths) =>
        $"~{Fmt(gameMonths)} game months ({RunOutRules.FormatMinutes(RunOutClock.At(Speed).RealMinutes(gameMonths))} at {RunOutRules.FormatSpeed(Speed)})";

    /// <summary>Uneven products whose stock falls in a steady line: listed as running out, not as uneven.</summary>
    private readonly HashSet<string> _promoted = [];

    /// <summary>The products RUNNING OUT printed: the building lines call only these "running out".</summary>
    private readonly HashSet<string> _runningOut = [];

    private readonly Dictionary<string, Trend?> _trends = [];

    private Trend? TrendOf(string id)
    {
        if (!_trends.TryGetValue(id, out Trend? t))
        {
            _trends[id] = t = History?.TrendOf(id);
        }

        return t;
    }

    /// <summary>
    /// Soonest the trend empties the stock: its forecast, or the not yet confirmed recent shift when that is sooner;
    /// null when neither empties it.
    /// </summary>
    private double? TrendMinutes(string id, double stored)
    {
        Trend? t = TrendOf(id);
        var both = new[] { t?.MonthsToEmpty(stored), t?.WarningMonthsToEmpty(stored) }.OfType<double>().ToList();
        return both.Count > 0 ? both.Min() : null;
    }

    /// <summary>The trend (or a recent shift) empties the stock within the drift horizon.</summary>
    private bool TrendEmpties(string id, double stored) => TrendMinutes(id, stored) is double t && t < DriftMinutes;

    /// <summary>
    /// The trend does not empty the stock within the drift horizon, and neither does a recent shift (not when the
    /// last change is too recent).
    /// </summary>
    private bool TrendHolds(string id, double stored) =>
        TrendOf(id) is { Recent: false } && !(TrendMinutes(id, stored) is double m && m < DriftMinutes);

    /// <summary>Minutes left: from the trend (or a sooner recent shift) when there is one, else from the year's shortfall.</summary>
    private (double minutes, bool fromTrend) MinutesLeft(string id, Balance b) =>
        TrendMinutes(id, b.Stored) is double t ? (t, true) : (b.Stored / -b.YearNet, false);

    private string TrendLine(string id, double stored) => TrendOf(id)?.Describe(stored) ?? "";

    /// <summary>Products that run out or are short on delivery (not slow drifts); the caller fetches their sources.</summary>
    public IEnumerable<string> ShortProducts => _balance.Where(x => Storable(x.Key) && Kind(x.Key, x.Value) is ShortKind.RunningOut or ShortKind.Delivery)
        .Select(x => x.Key);

    private bool Storable(string id) => _data.Products.TryGetValue(id, out Product? p) && p.IsStorable && !p.IsPower;

    private Balance GetBalance(string id) => _balance.GetValueOrDefault(id) ?? Balance.None;

    /// <summary>Stored and net use per minute over the year of each product that runs out, for the farm comparison.</summary>
    public Dictionary<string, (double stored, double perMinute)> ShortRates =>
        ShortProducts.ToDictionary(id => id, id => (GetBalance(id).Stored, -GetBalance(id).YearNet));

    /// <summary>Most the listed buildings could make per minute (machines split evenly over their recipes).</summary>
    private double MaxRate(string product) => _groups.Sum(g => g.Producers.Count == 0 ? 0
        : g.Producers.Sum(p => p.OutputRate(product)) * g.Active / g.Producers.Count);

    private IEnumerable<Group> Makers(string product) => _groups.Where(g => g.Producers.Any(p => p.OutputRate(product) > 0));

    /// <summary>
    /// Some of its makers sat with their output full: they could make more, so a shortfall is about moving the
    /// product (or a stock that is just being drawn down from full), not about supply.
    /// </summary>
    private bool MakersWaiting(string product) => Makers(product).Any(g => g.Active > 0 && g.FullOutput >= BackedUp);

    /// <summary>Running building groups that take this product as an input.</summary>
    private IEnumerable<Group> Users(string product) => _groups.Where(g => !g.IsSink && g.Active > 0
        && g.Producers.Any(p => p.Inputs.Any(i => i.Product == product)));

    /// <summary>
    /// An imported product in stock whose users all ran last month without waiting on input: the shortfall is only
    /// the gap between ship loads.
    /// </summary>
    private bool ImportKeepingUp(string id, Balance b)
    {
        if (!b.Imported || b.Stored <= 0)
        {
            return false;
        }

        var users = Users(id).ToList();
        return users.Count > 0 && users.All(g => g.HasMonth && g.MissingInput < Starved);
    }

    /// <summary>How a short product is reported: real countdown, delivery problem, slow drift, or an import between loads.</summary>
    private ShortKind Kind(string id, Balance b)
    {
        if (!b.Short)
        {
            return ShortKind.None;
        }

        if (b.Stored <= 0)
        {
            return ShortKind.RunningOut;
        }

        if (b.Imported)
        {
            return ImportKeepingUp(id, b) ? ShortKind.ImportCovered : ShortKind.RunningOut;
        }

        if (MakersWaiting(id))
        {
            return ShortKind.Delivery;
        }

        return b.Stored / -b.YearNet >= DriftMinutes ? ShortKind.Drift : ShortKind.RunningOut;
    }

    public string Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Base check from the running game: last month against {_yearLabel}. Rates per minute (1 game month = 1 minute).");
        sb.AppendLine("A product counts as running out when it was short in both, or short in one with its stock falling in a "
            + "steady line (the trend). Ship deliveries, harvests and mining come "
            + "in batches, so one month alone is not a trend. No countdown when its makers wait on full output (they can make "
            + $"more) or when the stock lasts {Fmt(DriftMinutes / 60)}+ hours.");
        RunningOut(sb);
        Uneven(sb);
        PilingUp(sb);
        Buildings(sb);
        Totals(sb);
        _notes.Distinct().ToList().ForEach(x => sb.AppendLine("NOTE: " + x));
        return sb.ToString();
    }

    /// <summary>
    /// RUNNING OUT's heading: both ways onto the list, since a product short in only one period whose trend empties the
    /// stock is listed too (Construction Parts, +0.75/min over lastYear, found 2026-12-18); each such line says so.
    /// </summary>
    internal static string RunningOutHeading(string yearLabel) =>
        $"RUNNING OUT (the stock empties: used more than made last month and {yearLabel}, or in one of them with the stock "
        + "falling steadily at the trend; and something downstream would run short), soonest first:";

    private void RunningOut(StringBuilder sb)
    {
        // Minutes left from the year's shortfall: the steadier rate. Imports arrive in loads, so no countdown for them.
        var shortByTotals = _balance.Where(x => Storable(x.Key) && Kind(x.Key, x.Value) == ShortKind.RunningOut).ToList();
        // The trend over the last minutes overrules the two totals: a stock that holds is not running out ...
        var holding = shortByTotals.Where(x => !x.Value.Imported && x.Value.Stored > 0 && TrendHolds(x.Key, x.Value.Stored)).ToList();
        // ... and an uneven product whose trend empties the stock is.
        foreach (var (id, b) in _balance.Where(x => Storable(x.Key) && x.Value.Uneven && x.Value.Stored > 0 && !MakersWaiting(x.Key)))
        {
            if (TrendEmpties(id, b.Stored))
            {
                _promoted.Add(id);
            }
        }

        var all = shortByTotals.Except(holding).Concat(_balance.Where(x => _promoted.Contains(x.Key)))
            .Select(x => (id: x.Key, b: x.Value, minutes: MinutesLeft(x.Key, x.Value).minutes, down: CheckDownstream(x.Key, x.Value)))
            .OrderBy(x => x.b.Imported).ThenBy(x => x.minutes).ToList();
        var items = all.Where(x => x.down?.Buffered != true).ToList();
        _runningOut.UnionWith(items.Select(x => x.id));
        var buffered = all.Where(x => x.down?.Buffered == true).Select(x => (x.id, x.b, x.minutes, note: x.down!.Note)).ToList();
        sb.AppendLine().AppendLine(RunningOutHeading(_yearLabel));
        if (items.Count == 0)
        {
            sb.AppendLine("  nothing");
        }

        foreach (var (id, b, minutes, down) in items)
        {
            string left = b.Stored <= 0 ? "EMPTY now"
                : b.Imported ? "arrives by cargo ship in loads: run check_imports for the delivery cycle"
                : MinutesLeft(id, b).fromTrend ? $"{Left(minutes)} left at the trend (see the trend line)"
                : $"{Left(minutes)} left at the {_yearLabel} rate";
            sb.AppendLine($"  {_data.ProductName(id)}: {_yearLabel} made {Fmt(b.YearMade)}, used {Fmt(b.YearUsed)} -> {Fmt(b.YearNet)}/min "
                + $"(last month {Fmt(b.Net)}/min); stored {Fmt(b.Stored)}, {left}");
            if (_promoted.Contains(id))
            {
                sb.AppendLine($"    short in only one of last month and {_yearLabel}, but the trend empties the stock: not just batch timing");
            }

            string trend = TrendLine(id, b.Stored);
            if (trend.Length > 0)
            {
                sb.AppendLine("    " + trend);
            }

            sb.AppendLine("    " + WhyShort(id, b));
            if (down != null)
            {
                sb.AppendLine("    after it runs out: " + down.Note);
            }

            string flows = SourcesLine(id);
            if (flows.Length > 0)
            {
                sb.AppendLine("    " + flows);
            }
        }

        if (holding.Count > 0)
        {
            sb.AppendLine().AppendLine("SHORT BY THE TOTALS, BUT THE TREND HOLDS (at the recent trend the stock lasts "
                + $"{Fmt(DriftMinutes / 60)}+ hours or does not run out):");
            foreach (var (id, b) in holding)
            {
                sb.AppendLine($"  {_data.ProductName(id)}: {_yearLabel} {Fmt(b.YearNet)}/min, last month {Fmt(b.Net)}/min, stored {Fmt(b.Stored)}. "
                    + TrendLine(id, b.Stored));
            }
        }

        if (buffered.Count > 0)
        {
            sb.AppendLine().AppendLine("SHORT BUT BUFFERED (only machines use it; once its stock is gone they pause sometimes, but what "
                + $"they make is not taken from storage, still keeps up, or its stock lasts {Fmt(DriftMinutes / 60)}+ hours):");
            foreach (var (id, b, minutes, note) in buffered)
            {
                sb.AppendLine($"  {_data.ProductName(id)}: {_yearLabel} {Fmt(b.YearNet)}/min, stored {Fmt(b.Stored)} ({Left(minutes)}). "
                    + $"After that: {note}");
            }
        }

        var delivery = _balance.Where(x => Storable(x.Key) && Kind(x.Key, x.Value) == ShortKind.Delivery).ToList();
        if (delivery.Count > 0)
        {
            sb.AppendLine().AppendLine("SHORT BUT ITS MAKERS WAIT ON FULL OUTPUT (more can be made: a delivery or storage issue, no countdown):");
            foreach (var (id, b) in delivery)
            {
                sb.AppendLine($"  {_data.ProductName(id)}: {_yearLabel} {Fmt(b.YearNet)}/min, last month {Fmt(b.Net)}/min; stored {Fmt(b.Stored)}");
                sb.AppendLine("    " + WhyShort(id, b));
            }
        }

        var drift = _balance.Where(x => Storable(x.Key) && Kind(x.Key, x.Value) == ShortKind.Drift)
            .Select(x => $"{_data.ProductName(x.Key)} ({Fmt(x.Value.YearNet)}/min, stored {Fmt(x.Value.Stored)})").ToList();
        if (drift.Count > 0)
        {
            sb.AppendLine().AppendLine($"SLOW DRIFT (short, but the stock lasts {Fmt(DriftMinutes / 60)}+ hours): {string.Join(", ", drift)}");
        }

        var covered = _balance.Where(x => Storable(x.Key) && Kind(x.Key, x.Value) == ShortKind.ImportCovered)
            .Select(x => $"{_data.ProductName(x.Key)} (stored {Fmt(x.Value.Stored)}; "
                + string.Join(", ", Users(x.Key).Select(g => $"{g.Name} {Fmt(g.Working)}% working, {Fmt(g.MissingInput)}% missing input")) + ")")
            .ToList();
        if (covered.Count > 0)
        {
            sb.AppendLine().AppendLine("IMPORTS BETWEEN SHIP LOADS (short by the monthly numbers, but in stock and nothing that uses it "
                + $"waited on input: not a shortage; check_imports for the delivery cycle): {string.Join(", ", covered)}");
        }
    }

    /// <summary>
    /// Use per minute over the year by anything other than a machine recipe (construction, maintenance, settlements,
    /// vehicles), from the game's sources; null when the sources are not available.
    /// </summary>
    private double? DirectUse(string id)
    {
        if (Sources?.Products.GetValueOrDefault(id) is not { } sources)
        {
            return null;
        }

        return sources.Consumed.Rows.Where(row => row.Type != "recipe").Sum(row => row.Quantity * _yearScale);
    }

    /// <summary>
    /// Whether a product that runs out only slows the machines that use it. Once its stock is gone they get only
    /// what is made, so they slow by made / used. Follows non-storable products (molten metal, steam) to the next
    /// storable one and checks that each product at the end would still be made at least as fast as it is used, or is
    /// not used at all. An end product that is taken from storage faster than it would then be made gets a countdown:
    /// this product's minutes left plus the end stock over the new shortfall. Buffered when every end product is
    /// unused, still keeps up, or lasts past the drift horizon. Null when the product has a direct use (construction,
    /// settlements), when it feeds power, or when it is unknown: then the product's own countdown is what matters.
    /// </summary>
    private Downstream? CheckDownstream(string id, Balance b)
    {
        if (b.Imported || b.YearUsed <= 0.01 || DirectUse(id) is not double direct || direct > 0.01)
        {
            return null;
        }

        double factor = Math.Clamp(b.YearMade / b.YearUsed, 0, 1);
        var users = Users(id).ToList();
        if (users.Count == 0)
        {
            return null;
        }

        var lost = new Dictionary<string, double>();
        var seen = new HashSet<Group>(users, ReferenceEqualityComparer.Instance);
        var queue = new Queue<Group>(users);
        while (queue.Count > 0)
        {
            Group g = queue.Dequeue();
            if (g.Producers.Count == 0)
            {
                continue;
            }

            foreach (string p in g.Producers.SelectMany(x => x.Outputs.Take(1)).Select(o => o.Product).Distinct())
            {
                if (_data.Products.TryGetValue(p, out Product? product) && product.IsPower)
                {
                    return null; // Electricity or mechanical power: a shortfall is felt everywhere.
                }

                if (!Storable(p))
                {
                    foreach (Group next in Users(p).Where(seen.Add))
                    {
                        queue.Enqueue(next);
                    }

                    continue;
                }

                double rate = g.Producers.Sum(x => x.OutputRate(p)) * g.Effective / g.Producers.Count;
                lost[p] = lost.GetValueOrDefault(p) + rate * (1 - factor);
            }
        }

        if (lost.Count == 0)
        {
            return null;
        }
        // Minutes until this product's own stock is gone; the end storages only start falling faster after that.
        double untilEmpty = b.Stored / -b.YearNet;
        var notes = new List<string>();
        bool ok = true;
        foreach (var (p, loss) in lost)
        {
            Balance e = GetBalance(p);
            string name = _data.ProductName(p);
            // Both sides over the year: last month alone can be one batch (a ship fuelling at a cargo depot) and
            // would set a one-off spike against a yearly average.
            double used = e.YearUsed;
            double after = e.YearMade - loss;
            if (used <= 0.01)
            {
                notes.Add($"{name} is not taken from storage (stored {Fmt(e.Stored)}): it cannot run out");
            }
            else if (after >= used - 0.01)
            {
                notes.Add($"{name} would still be made at ~{Fmt(after)}/min for {Fmt(used)} used (stored {Fmt(e.Stored)})");
            }
            else
            {
                // The end storage is drawn down: how long its stock lasts once this product is gone.
                double minutes = untilEmpty + e.Stored / (used - after);
                ok &= minutes >= DriftMinutes;
                notes.Add($"{name} would fall by {Fmt(used - after)}/min ({Fmt(after)} made for {Fmt(used)} used): its {Fmt(e.Stored)} "
                    + $"in stock lasts {Left(minutes)} from now" + (minutes >= DriftMinutes ? " (slow drift)" : " <- RUNS OUT"));
            }
        }

        return new Downstream { Buffered = ok, Note = string.Join("; ", notes) };
    }

    private string WhyShort(string id, Balance b)
    {
        var groups = Makers(id).ToList();
        if (groups.Count == 0)
        {
            return "No machine makes it: it comes from mines, farms, pumps or trade (farm harvests are seasonal, check the farms).";
        }

        double max = MaxRate(id);
        var reasons = new List<string>();
        foreach (Group g in groups)
        {
            if (g.Active == 0)
            {
                reasons.Add($"{g.Name}: all {g.Count} paused or not built");
                continue;
            }

            if (g.FullOutput >= BackedUp)
            {
                var full = FullOutputStorages(g);
                reasons.Add(full.Count > 0
                    ? $"{g.Name} is {Fmt(g.FullOutput)}% output-full because its storage is full ({FullStoragesText(full)})"
                    : $"{g.Name} is {Fmt(g.FullOutput)}% output-full although {_data.ProductName(id)} runs short: "
                        + "its output is not being moved away (belts, storage, trucks)" + ByProducts(g));
            }

            if (g.MissingInput >= Starved)
            {
                reasons.Add($"{g.Name} is {Fmt(g.MissingInput)}% missing input ({InputStatus(g)})");
            }

            if (g.CannotWork >= CannotWork)
            {
                reasons.Add($"{g.Name} cannot work {Fmt(g.CannotWork)}% of the time (power, workers or maintenance)");
            }
        }

        string capacity = groups.All(g => g.Active == 0) ? "All its makers are paused or not built. "
            : max > b.YearMade + 0.01
            ? $"Its buildings can make up to {Fmt(max)}/min, now {Fmt(b.YearMade)}. "
            : $"Its buildings are at their limit ({Fmt(max)}/min): add or upgrade one. ";
        return capacity + (reasons.Count > 0 ? string.Join("; ", reasons) + "." : "");
    }

    /// <summary>A machine also stops when any by-product backs up.</summary>
    private string ByProducts(Group g)
    {
        var extra = g.Producers.SelectMany(p => p.Outputs.Skip(1)).Select(o => o.Product)
            .Where(p => !p.Contains("Pollut")).Distinct().Select(_data.ProductName).ToList();
        return extra.Count > 0 ? $", or a by-product backs up ({string.Join(", ", extra)}: check it has a sink)" : "";
    }

    /// <summary>"made by ...; used by ..." from the game's sources, biggest first.</summary>
    private string SourcesLine(string id)
    {
        if (Sources is not { } response || response.Products.GetValueOrDefault(id) is not { } sources)
        {
            return "";
        }

        string made = Rows(sources.Produced);
        string used = Rows(sources.Consumed);
        return $"made by: {(made.Length > 0 ? made : "-")}; used by: {(used.Length > 0 ? used : "-")}";

        string Rows(SourcesSide side) => string.Join(", ", side.Rows.Take(5).Select(row =>
        {
            string what = row.Type switch
            {
                "recipe" => Name(row.Machine),
                "entity" => Name(row.Entity),
                var type => type,
            };
            return $"{what} {Fmt(row.Quantity * _yearScale)}";
        }));

        string Name(string? key) => string.IsNullOrEmpty(key) ? "" : response.Names.GetValueOrDefault(key) is { Length: > 0 } name ? name : _data.ProductName(key);
    }

    /// <summary>
    /// A building input's word, as RUNNING OUT judged it: "running out" only when it is listed there, so a product short
    /// by the totals whose trend holds (Water with its tanks full, seen 2026-12-27) is "in stock", not "running out".
    /// </summary>
    internal static string InputState(double stored, bool isShort, bool runningOut) =>
        stored <= 0 && isShort ? "EMPTY" : runningOut ? "running out" : stored <= 0 ? "none stored" : "in stock";

    private string InputStatus(Group g)
    {
        var inputs = g.Producers.SelectMany(p => p.Inputs).Select(i => i.Product).Where(Storable).Distinct().ToList();
        var parts = inputs.Select(i =>
        {
            Balance b = GetBalance(i);
            string state = InputState(b.Stored, b.Short, _runningOut.Contains(i));
            return $"{_data.ProductName(i)} {state}, stored {Fmt(b.Stored)}";
        }).ToList();
        // Inputs that cannot be stored (molten metal, steam) come straight from the machine before it.
        var direct = g.Producers.SelectMany(p => p.Inputs).Select(i => i.Product).Where(i => !Storable(i)).Distinct()
            .Select(_data.ProductName).ToList();
        if (direct.Count > 0)
        {
            parts.Add($"{string.Join(", ", direct)} comes straight from the machines before it, so they are not sending enough");
        }

        bool allInStock = inputs.All(i => InputState(GetBalance(i).Stored, GetBalance(i).Short, _runningOut.Contains(i)) == "in stock");
        return string.Join(", ", parts) + (allInStock && inputs.Count > 0 && direct.Count == 0 ? "; inputs are in stock, so delivery to the building is the problem" : "");
    }

    /// <summary>
    /// For each balancer that feeds this group's machines: whether they get first pick (priority), come second after
    /// the prioritized buildings, or share equally. A shared storage behind a balancer is not a competition when
    /// the priority is set.
    /// </summary>
    private IEnumerable<string> BalancerNotes(Group g)
    {
        if (Network == null)
        {
            yield break;
        }

        var mine = Network.MachinesOf(g.Building, g.Recipes).Select(n => n.Id).ToHashSet();
        foreach (BalancerInfo b in Network.Balancers)
        {
            var feeding = b.Ports.Where(p => p.IsOutput && p.Ends.Any(t => mine.Contains(t.Id))).ToList();
            if (feeding.Count == 0)
            {
                continue;
            }

            var source = string.Join(" + ", b.Ports.Where(p => !p.IsOutput).SelectMany(p => p.Ends)
                .Select(t => Network.Nodes.GetValueOrDefault(t.Id)?.Label).OfType<string>().Distinct());
            var priorityOthers = b.Ports.Where(p => p.IsOutput && p.Priority && !feeding.Contains(p)).SelectMany(p => p.Ends)
                .Where(t => !mine.Contains(t.Id)).Select(t => Network.Nodes.GetValueOrDefault(t.Id)?.Label).OfType<string>().Distinct().ToList();
            string where = $"{b.Label}" + (source.Length > 0 ? $" (from {source})" : "");
            string note = feeding.Any(p => p.Priority) ? $"gets FIRST pick at balancer {where}"
                : priorityOthers.Count > 0 ? $"is SECOND in line at balancer {where}, after {string.Join(", ", priorityOthers)}"
                : $"shares equally at balancer {where}";
            yield return "input: " + note + (b.Paused ? "; the balancer is PAUSED" : "");
        }
    }

    /// <summary>Storages this group sends its products to that are full (95% or more).</summary>
    private List<NetworkNodeInfo> FullOutputStorages(Group g)
    {
        if (Network == null)
        {
            return [];
        }

        var products = g.Producers.SelectMany(p => p.Outputs).Select(o => o.Product).ToHashSet();
        return Network.MachinesOf(g.Building, g.Recipes).SelectMany(Network.Downstream).Distinct()
            .Where(n => n.IsStorage && n.FillPct >= 95 && n.Product != null && products.Contains(n.Product)).ToList();
    }

    /// <summary>"Copper storage (51) feeds Assembly III (48)" for each full storage, or "trucks only" when it feeds nothing.</summary>
    private string FullStoragesText(List<NetworkNodeInfo> full) => string.Join("; ", full.Select(s =>
    {
        var onward = Network!.Downstream(s).Select(n => n.Label).ToList();
        string placed = Network.PlacedNote(s, downstream: true);
        return $"{s.Label} full, feeds {(onward.Count > 0 ? string.Join(", ", onward) : placed.Length > 0 ? $"nothing yet ({placed}): trucks only until then" : "nothing connected: trucks only")}";
    }));

    /// <summary>Short in only one of last month and the year: no countdown, just what each period says.</summary>
    private void Uneven(StringBuilder sb)
    {
        // Only what would matter if it kept up: the short period's rate empties the stock within the drift horizon,
        // and its makers are not just waiting on full output.
        var items = _balance.Where(x => Storable(x.Key) && x.Value.Uneven && x.Value.Stored > 0 && !MakersWaiting(x.Key)
                && !_promoted.Contains(x.Key)
                && x.Value.Stored / -(x.Value.MonthShort ? x.Value.Net : x.Value.YearNet) < DriftMinutes)
            .OrderBy(x => x.Value.MonthShort ? 0 : 1).ToList();
        if (items.Count == 0)
        {
            return;
        }

        sb.AppendLine().AppendLine($"UNEVEN (short last month or over {_yearLabel}, not both: not a trend yet):");
        foreach (var (id, b) in items)
        {
            string why = b.MonthShort
                ? b.Imported ? "short last month, enough over the year: cargo ship loads, run check_imports for the delivery cycle"
                    : "short last month, enough over the year: batch timing (harvest, mining, deliveries) or a recent change"
                : "short over the year, enough last month: recovering, or a recent change";
            string trend = TrendLine(id, b.Stored);
            sb.AppendLine($"  {_data.ProductName(id)}: last month {Fmt(b.Net)}/min, {_yearLabel} {Fmt(b.YearNet)}/min; stored {Fmt(b.Stored)}. {why}"
                + (trend.Length > 0 ? $". {trend}" : ""));
        }
    }

    private void PilingUp(StringBuilder sb)
    {
        var items = _balance.Where(x => Storable(x.Key) && x.Value.Growing)
            .OrderByDescending(x => x.Value.YearNet).ToList();
        sb.AppendLine().AppendLine($"PILING UP (made more than used, last month and {_yearLabel}):");
        if (items.Count == 0)
        {
            sb.AppendLine("  nothing");
        }

        foreach (var (id, b) in items)
        {
            sb.AppendLine($"  {_data.ProductName(id)}: +{Fmt(b.YearNet)}/min over {_yearLabel} (last month +{Fmt(b.Net)}), stored {Fmt(b.Stored)}");
        }
    }

    private void Buildings(StringBuilder sb)
    {
        sb.AppendLine().AppendLine("BUILDINGS (last full month: working / missing input / full output / cannot work; effective = active x working):");
        foreach (Group g in _groups.OrderBy(x => x.IsSink).ThenBy(x => x.Name))
        {
            string recipes = g.Recipes.Count > 0 ? string.Join(", ", g.Recipes) : "no recipe";
            string head = $"  {g.Count} x {g.Name} [{recipes}]";
            if (g.Active < g.Count)
            {
                head += $" ({g.Count - g.Active} paused or not built)";
            }

            if (!g.HasMonth)
            {
                sb.AppendLine(head + ": no full month measured yet");
                continue;
            }

            if (MachineTime.PausedThroughout(g.Paused))
            {
                sb.AppendLine(head + ": paused all last month");
                continue;
            }

            head += $": {Fmt(g.Working)}/{Fmt(g.MissingInput)}/{Fmt(g.FullOutput)}/{Fmt(g.CannotWork)}%"
                + (g.Paused > 0 ? $" of the time not paused ({MachineTimeExtensions.PausedNote(g.Paused)})" : "")
                + $", effective {Fmt(g.Effective)}";
            if (g.IsSink)
            {
                sb.AppendLine(head + " (disposal; idle is normal)");
                continue;
            }

            sb.AppendLine(head + Diagnose(g));
        }
    }

    private string Diagnose(Group g)
    {
        // Paused by the player: the measured time says nothing about supply or logistics.
        if (g.Active == 0)
        {
            return "\n      -> all paused or not built: no diagnosis";
        }

        var outputs = g.Producers.SelectMany(p => p.Outputs.Take(1)).Select(o => o.Product).Where(Storable).Distinct().ToList();
        var findings = new List<string>();
        int needed = (int)Math.Ceiling(g.Effective - 0.05);
        int spare = g.Active - Math.Max(needed, 1);
        if (g.FullOutput >= BackedUp)
        {
            var shortOutputs = outputs.Where(o => GetBalance(o).Short).ToList();
            var full = FullOutputStorages(g);
            if (full.Count > 0)
            {
                findings.Add("STORAGE FULL: it waits until its storage is used. " + FullStoragesText(full)
                    + ". Fine if that is on purpose; if something else needs it, move it on (belt, pipe or trucks)");
            }
            else if (shortOutputs.Count > 0)
            {
                findings.Add($"LOGISTICS: output full while {string.Join(", ", shortOutputs.Select(_data.ProductName))} runs short; "
                    + "its output is not moved away" + ByProducts(g));
            }
            else
            {
                findings.Add("OVERBUILT: output piles up" + (spare > 0 ? $"; {spare} could be paused" : "; could run slower"));
            }

            string where = Connections(g, downstream: true);
            if (where.Length > 0)
            {
                findings.Add("output goes to: " + where);
            }
        }

        if (g.MissingInput >= Starved)
        {
            findings.Add($"STARVED: {InputStatus(g)}");
            string where = Connections(g, downstream: false);
            if (where.Length > 0)
            {
                findings.Add("input comes from: " + where);
            }
        }

        if (g.CannotWork >= CannotWork)
        {
            findings.Add("CAN'T WORK: power, workers or maintenance");
        }

        findings.AddRange(BalancerNotes(g));
        if (findings.Count == 0 && spare > 0 && g.Working < 70)
        {
            findings.Add($"{spare} spare");
        }

        return findings.Count > 0 ? "\n      -> " + string.Join("\n      -> ", findings) : "";
    }

    /// <summary>
    /// The storages and machines this group's machines send to (or take from), with full / empty storages flagged.
    /// Empty when the network is not available.
    /// </summary>
    private string Connections(Group g, bool downstream)
    {
        if (Network == null)
        {
            return "";
        }

        var machines = Network.MachinesOf(g.Building, g.Recipes).ToList();
        if (machines.Count == 0)
        {
            return "";
        }

        var linked = machines.SelectMany(m => downstream ? Network.Downstream(m) : Network.Upstream(m)).Distinct().ToList();
        var notLinked = machines.Where(m => !(downstream ? Network.Downstream(m) : Network.Upstream(m)).Any()).ToList();
        var waiting = notLinked.Where(m => Network.PlacedNote(m, downstream).Length > 0).ToList();
        int unconnected = notLinked.Count - waiting.Count;
        var parts = linked.Select(n => Network.Describe(n, _data)
            + (n.IsStorage && n.FillPct >= 95 ? " <- FULL" : n.IsStorage && n.Stored == 0 ? " <- EMPTY" : "")).ToList();
        if (unconnected > 0)
        {
            parts.Add($"{unconnected} of {machines.Count} not connected {(downstream ? "onward" : "to a supply")}: trucks only");
        }

        foreach (NetworkNodeInfo m in waiting)
        {
            parts.Add($"{m.Label} {Network.PlacedNote(m, downstream)} (trucks only until it is)");
        }

        return string.Join("; ", parts);
    }

    private void Totals(StringBuilder sb)
    {
        double workers = 0;
        double powerMax = 0;
        double powerNow = 0;
        foreach (Group g in _groups)
        {
            Building? b = _data.Buildings.GetValueOrDefault(g.Building);
            workers += (b?.Workers ?? 0) * g.Count;
            double kw = g.Producers.Count > 0 ? g.Producers.Average(p => p.ElectricityKw) : b?.ElectricityConsumedKw ?? 0;
            powerMax += kw * g.Active;
            powerNow += kw * g.Effective;
        }

        foreach (var (b, count) in _others)
        {
            workers += b.Workers * count;
            powerMax += b.ElectricityConsumedKw * count;
            powerNow += b.ElectricityConsumedKw * count;
        }

        sb.AppendLine().AppendLine("TOTALS (from the recipe data, for the buildings above):");
        sb.AppendLine($"  Workers: about {Fmt(workers)} (paused buildings free theirs)");
        sb.AppendLine($"  Electricity: about {Fmt(powerNow)} kW at the measured working time, {Fmt(powerMax)} kW if everything ran flat out");
    }

    /// <summary>What happens downstream once a product that only machines use runs out.</summary>
    private sealed class Downstream
    {
        /// <summary>Only slows the machines that use it: nothing downstream runs out within the drift horizon.</summary>
        public bool Buffered { get; init; }

        public string Note { get; init; } = "";
    }

    /// <summary>
    /// One product's balance over last month and over the longer period (the last year, or this year before a full
    /// year has passed). Ship deliveries, harvests and excavator trips come in batches, so one month alone can show
    /// a shortfall (or a surplus) that the year does not. Rates per minute.
    /// </summary>
    private sealed class Balance
    {
        public static Balance None { get; } = new Balance();

        public double Made { get; init; }

        public double Used { get; init; }

        public double YearMade { get; init; }

        public double YearUsed { get; init; }

        public double Stored { get; init; }

        public double YearImported { get; init; }

        public double Net => Made - Used;

        public double YearNet => YearMade - YearUsed;

        public bool MonthShort => Used > Made + 0.01;

        public bool YearShort => YearUsed > YearMade + 0.01;

        /// <summary>Short last month and over the year: a real shortfall.</summary>
        public bool Short => MonthShort && YearShort;

        /// <summary>Short in only one of the two: batch timing, or a change that is too recent to judge.</summary>
        public bool Uneven => MonthShort != YearShort;

        public bool Growing => Made > Used + 0.01 && YearMade > YearUsed + 0.01;

        public bool Imported => YearImported > 0.01;
    }

    /// <summary>The machines of one building type running the same recipes, with last month's time split in %.</summary>
    private sealed class Group
    {
        public string Building { get; init; } = "";

        public string Name { get; init; } = "";

        public List<string> Recipes { get; init; } = [];

        public int Count { get; init; }

        /// <summary>Built and not paused.</summary>
        public int Active { get; init; }

        public double Working { get; init; }

        public double MissingInput { get; init; }

        public double FullOutput { get; init; }

        public double CannotWork { get; init; }

        /// <summary>Time paused last month, % of the month, averaged over the machines; the states are of the rest.</summary>
        public double Paused { get; init; }

        /// <summary>The game has a full month of measurements for it.</summary>
        public bool HasMonth { get; init; }

        public List<Producer> Producers { get; init; } = [];

        /// <summary>Disposal buildings (smoke stacks, dumps): only non-storable outputs, idle is normal.</summary>
        public bool IsSink { get; init; }

        public double Effective => Active * Working / 100;
    }
}

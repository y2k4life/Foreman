using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Recipes;
using Foreman.Application.Domain.Game;
using Foreman.Advisor.Extensions;
using Foreman.Application.Domain;
using Foreman.Application.Domain.Buildings;
using Foreman.Application.Domain.Network;
using Foreman.Application.Trends;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>Tools that read the running game (see <see cref="LiveClient"/>).</summary>
[McpServerToolType]
public static class LiveTools
{
    /// <summary>
    /// Game minutes of history check_base reads. The trend is fitted only from the last change on, so this leaves room
    /// for enough minutes after a recent change.
    /// </summary>
    private const int TrendMinutes = 48;

    private static readonly LiveClient s_client = new LiveClient();

    private static readonly string[] s_breakdownSeries =
    [
        "producedByBuildings", "producedByMining", "producedByRecycling", "producedBySettlements", "producedByImport",
        "consumedByConstruction", "consumedByMaintenance", "consumedBySettlements", "consumedByResearch", "consumedByFarms",
        "consumedByExport", "consumedAsFuel", "dumped",
    ];

    [McpServerTool(Name = "live_status"), Description(
        "Is the game reachable? Shows the game date, pause state and speed of the running Captain of Industry game, " +
        "and whether the Foreman route is there. Call this first if other live_ tools fail.")]
    public static async Task<string> LiveStatus()
    {
        try
        {
            GameInfo info = await s_client.GetAsync<GameInfo>("/api/v1/game-info");
            string mod;
            try
            {
                await s_client.GetAsync<BuildingsResponse>("/api/v1/mod/foreman/buildings");
                mod = "Foreman route: OK";
            }
            catch (LiveException ex)
            {
                mod = "Foreman route: NOT available. " + ex.Message;
            }

            return $"Game reachable at {s_client.BaseUrl}: date {info.Date}, paused {info.IsPaused}, speed {info.Speed}.\n{mod}";
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_buildings"), Description(
        "Buildings in the running game: machines grouped by building and recipe with counts, current states and measured " +
        "productivity (last full month and last year: working, missing input, full output, cannot work), flagging starved, " +
        "backed-up and broken groups; plus counts of all other buildings.")]
    public static async Task<string> LiveBuildings(DataStore store,
        [Description("List every machine instead of groups")] bool detail = false)
    {
        try
        {
            BuildingsResponse buildings = await s_client.GetAsync<BuildingsResponse>("/api/v1/mod/foreman/buildings" + (detail ? "?detail=true" : ""));
            var text = new StringBuilder();
            text.AppendLine("Machines (count, recipes, last full month: working / missing input / full output / cannot work):");
            foreach (MachineGroup group in buildings.Machines)
            {
                text.AppendLine("  " + GroupLine(group));
            }

            text.AppendLine("Other buildings:");
            foreach (OtherGroup other in buildings.Others)
            {
                text.AppendLine($"  {other.Count} x {other.Name} ({other.Building})" + (other.Constructed < other.Count ? $", {other.Constructed} constructed" : ""));
            }

            if (detail)
            {
                text.AppendLine("Every machine:");
                foreach (MachineInfo machine in buildings.Detail ?? [])
                {
                    text.AppendLine($"  {machine.Name} ({machine.Id}) [{string.Join(",", machine.Recipes)}] {machine.State} {ProductivityText(machine.LastMonth)}");
                }
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_products"), Description(
        "Product statistics from the running game: amount stored, produced and consumed in a period, with the breakdown " +
        "(by buildings, mining, settlements, maintenance, construction, ...). Rates are per game month = per minute.")]
    public static async Task<string> LiveProducts(DataStore store,
        [Description("Optional comma-separated product IDs or names; default all products with any activity")] string? products = null,
        [Description("thisMonth, lastMonth (default), thisYear, lastYear or lifetime")] string period = "lastMonth")
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        if (!TryParsePeriod(period, out Period selected, out string? periodError))
        {
            return periodError;
        }

        try
        {
            string ids = ResolveIds(data, products, out string? error);
            if (error != null)
            {
                return error;
            }

            ProductStatsResponse stats = await s_client.GetAsync<ProductStatsResponse>("/api/v1/products/stats?series="
                + string.Join(",", new[] { "stored", "produced", "consumed" }.Concat(s_breakdownSeries)) + ids);
            double? months = await MonthsInAsync(selected);
            double scale = months.HasValue ? 1 / months.Value : 1;
            var text = new StringBuilder();
            text.AppendLine(months.HasValue
                ? $"Products, {period}, per minute (1 game month = 1 minute){(months.Value != 1 ? $"; averaged over {Fmt(months.Value)} months" : "")}. Stored is the amount now."
                : $"Products, {period}: totals, not per minute. Stored is the amount now.");
            foreach (var (id, series) in stats.Products.OrderBy(entry => data.ProductName(entry.Key)))
            {
                double stored = series.Level("stored");
                double made = series.Get("produced", selected) * scale;
                double used = series.Get("consumed", selected) * scale;
                if (ids.Length == 0 && stored == 0 && made == 0 && used == 0)
                {
                    continue;
                }

                string madeParts = Parts("produced");
                string usedParts = Parts("consumed");
                text.AppendLine($"  {data.ProductName(id)}: stored {Fmt(stored)}; made {Fmt(made)}{(madeParts.Length > 0 ? $" ({madeParts})" : "")}; "
                    + $"used {Fmt(used)}{(usedParts.Length > 0 ? $" ({usedParts})" : "")}");

                string Parts(string prefix) => string.Join(", ", s_breakdownSeries
                    .Where(name => name.StartsWith(prefix) || (prefix == "consumed" && name == "dumped"))
                    .Select(name => (Name: name, Value: series.Get(name, selected) * scale))
                    .Where(part => part.Value != 0)
                    .Select(part => $"{ShortName(part.Name)} {Fmt(part.Value)}"));
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_sources"), Description(
        "Where a product comes from and goes to in the running game: every recipe, building, import, fuel and construction " +
        "row with its quantity in the period.")]
    public static async Task<string> LiveSources(DataStore store,
        [Description("Product ID or name, e.g. 'Product_MechanicalParts' or 'Steel'")] string product,
        [Description("thisMonth, lastMonth (default), thisYear, lastYear or lifetime")] string period = "lastMonth")
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        Product? wanted = data.FindProduct(product);
        if (wanted == null)
        {
            return $"Unknown product '{product}'. Try the search tool.";
        }

        if (!TryParsePeriod(period, out Period selected, out string? periodError))
        {
            return periodError;
        }

        try
        {
            ProductSourcesResponse response = await s_client.GetAsync<ProductSourcesResponse>(
                $"/api/v1/products/sources?ids={Uri.EscapeDataString(wanted.Id)}&period={selected.QueryName}");
            double? months = await MonthsInAsync(selected);
            double scale = months.HasValue ? 1 / months.Value : 1;
            string unit = months.HasValue ? "per minute" : "totals";
            var text = new StringBuilder();
            foreach (var (id, sources) in response.Products)
            {
                text.AppendLine($"{data.ProductName(id)}, {period}, {unit}:");
                foreach (var (name, side) in new[] { ("produced", sources.Produced), ("consumed", sources.Consumed) })
                {
                    text.AppendLine($"  {name}: {Fmt(side.Total * scale)}");
                    foreach (SourceRow row in side.Rows)
                    {
                        string what = row.Type switch
                        {
                            "recipe" => $"{Name(row.Machine)} - {Name(row.Recipe)}",
                            "entity" => Name(row.Entity),
                            var type => type,
                        };
                        text.AppendLine($"    {Fmt(row.Quantity * scale)}  {what}");
                    }
                }
            }

            return text.Length > 0 ? text.ToString() : $"No data for {wanted.Id}.";

            string Name(string? id) => string.IsNullOrEmpty(id) ? ""
                : response.Names.GetValueOrDefault(id) is { Length: > 0 } name ? name
                : data.ProductName(id);
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "check_base"), Description(
        "Check the running game's base from what the game measured: what is running out (short both last month and over " +
        "the last year, with minutes left and why), what was short in only one of the two (batch timing, not a trend), " +
        "what is piling up, and for every building group its measured working / missing input / full output time with a " +
        "diagnosis: OVERBUILT (could be paused), LOGISTICS (output not moved away, or input in stock but not delivered), " +
        "STARVED (which input is short), CAN'T WORK; plus workers and electricity, the game's alerts, maintenance and " +
        "Unity trend, the farms for crops that are running out (next harvest against stock) and the main ship. " +
        "It starts with a VITALS table: the things that start a death spiral (power, maintenance, fuel, workers, " +
        "food, health, Unity, housing, needs, waste), always the same rows, each CRITICAL / WATCH / OK from what is happening now and from when it runs out at its trend, " +
        "in real minutes at the game's measured speed (WATCH under 60, CRITICAL under 30). " +
        "A line in trouble ends with 'MAP: <url>', the dashboard's map with those buildings lit: give it to the player as a link. " +
        "Use this for 'check my base'. Report the VITALS rows in the order given, with their verdicts, before the details; " +
        "check_settlement has the food, health and Unity detail.")]
    public static async Task<string> CheckBase(DataStore store)
    {
        try
        {
            BuildingsResponse buildings = await s_client.GetAsync<BuildingsResponse>("/api/v1/mod/foreman/buildings");
            ProductStatsResponse stats = await s_client.GetAsync<ProductStatsResponse>("/api/v1/products/stats?series=produced,consumed,stored,producedByImport");
            // The year to compare with: last year, or this year so far while the game is in its first year.
            bool hasLastYear = stats.Products.Values.Any(series => series.Get("consumed", Period.LastYear) > 0);
            Period year = hasLastYear ? Period.LastYear : Period.ThisYear;
            double months = await MonthsInAsync(year) ?? 12;
            NetworkResponse? network = await s_client.TryGetAsync<NetworkResponse>("/api/v1/mod/foreman/network");
            GameData data = await store.GetAsync();
            var check = new BaseCheck(data, buildings, stats, year, year.QueryName, 1 / months)
            {
                // Without the network (an older mod) check_base still works, without naming storages.
                Network = network != null ? new Network(network) : null,
                History = await TryHistoryAsync(null, TrendMinutes),
            };
            VitalsCheck vitals = await VitalsCheck.LoadAsync();
            check.Speed = vitals.SpeedUsed;
            var shortIds = check.ShortProducts.ToList();
            if (shortIds.Count > 0)
            {
                check.Sources = await s_client.GetAsync<ProductSourcesResponse>(
                    $"/api/v1/products/sources?period={year.QueryName}&ids=" + Uri.EscapeDataString(string.Join(",", shortIds)));
            }

            return vitals.Table() + "\n" + check.Run() + await BaseTools.SummaryAsync(data, shortIds, check.ShortRates);
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "check_settlement"), Description(
        "Check the people side of the running game: the same VITALS table as check_base (power, maintenance, fuel, workers, " +
        "food, health, Unity, housing, settlement needs, waste; each with " +
        "CRITICAL / WATCH / OK from now and from its run-out in real minutes), then every food's demand against its average production by food group, " +
        "health by cause (pollution included) and Unity by source. Use this for 'how are my people / food / health / " +
        "Unity'. Report the VITALS rows in the order given, with their verdicts, before anything else.")]
    public static async Task<string> CheckSettlement(DataStore store)
    {
        VitalsCheck vitals = await VitalsCheck.LoadAsync();
        return vitals.Table() + "\n" + vitals.FoodDetail() + "\n" + vitals.HealthDetail();
    }

    [McpServerTool(Name = "live_trend"), Description(
        "Trend of products in the running game from their per-minute history (1 game month = 1 minute): made, used, " +
        "made − used and stored for each minute; the last change in made − used (when something was built, paused or " +
        "upgraded); the trend since then (Theil–Sen slope, mean level, slope counted only when it is at least twice its " +
        "standard error); and when the stock runs out if it keeps going (the slope projected no further ahead than the " +
        "minutes behind it). Use it to tell a real trend from batches (ship loads, harvests).")]
    public static async Task<string> LiveTrend(DataStore store,
        [Description("Comma-separated product IDs or names, e.g. 'Steel, Iron ore'")] string products,
        [Description("Game minutes of history, 8 to 120 (default 48)")] int minutes = 48)
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        string ids = ResolveIds(data, products, out string? error);
        if (error != null)
        {
            return error;
        }

        if (ids.Length == 0)
        {
            return "Give one or more products.";
        }

        minutes = Math.Clamp(minutes, Trend.MinPoints, 120);
        try
        {
            ProductHistoryResponse history = await s_client.GetAsync<ProductHistoryResponse>(
                $"/api/v1/products/history?resolution=month&count={minutes}&series=produced,consumed,stored" + ids);
            ProductStatsResponse stats = await s_client.GetAsync<ProductStatsResponse>("/api/v1/products/stats?series=stored,producedByImport" + ids);
            var text = new StringBuilder();
            text.AppendLine($"Per-minute history, oldest first (history starts {history.Start}, now {history.Date}); the minute in progress is left out.");
            foreach (string id in history.Products.Keys)
            {
                List<double> made = history.Points(id, "produced");
                List<double> used = history.Points(id, "consumed");
                List<double> stored = history.Points(id, "stored");
                List<double> net = history.NetPoints(id);
                IReadOnlyDictionary<string, ProductStat> series = stats.Of(id);
                double storedNow = series.Level("stored");
                text.AppendLine().AppendLine($"{data.ProductName(id)} (stored now {Fmt(storedNow)}):");
                text.AppendLine("  made:   " + string.Join(" ", made.Select(Fmt)));
                text.AppendLine("  used:   " + string.Join(" ", used.Select(Fmt)));
                text.AppendLine("  net:    " + string.Join(" ", net.Select(Fmt)));
                text.AppendLine("  stored: " + string.Join(" ", stored.Select(Fmt)));
                Trend? trend = Trend.OfFlows(made, used, stored);
                text.AppendLine("  " + (trend == null
                    ? $"too few minutes for a trend ({net.Count}, need {Trend.MinPoints})"
                    : trend.Describe(storedNow) + $" (slope {Fmt(trend.Slope)} ± {Fmt(trend.SlopeError)})"));
                if (series.Get("producedByImport", Period.LastYear) > 0 || series.Get("producedByImport", Period.ThisYear) > 0)
                {
                    text.AppendLine("  NOTE: it arrives by cargo ship in loads. Unless the minutes above cover whole delivery cycles, the "
                        + "average is tilted by where the window cuts a cycle; check_imports gives the cycle and when the next load is due.");
                }
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_storages"), Description(
        "Every storage in the running game: product, amount, capacity and % full, what feeds it and what it feeds " +
        "(machines and other storages, through belts, pipes, lifts and balancers), or 'trucks only' when nothing is connected.")]
    public static async Task<string> LiveStorages(DataStore store,
        [Description("Optional product ID or name to show only storages holding it")] string? product = null)
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        string? only = null;
        if (!string.IsNullOrWhiteSpace(product))
        {
            only = data.FindProduct(product)?.Id;
            if (only == null)
            {
                return $"Unknown product '{product}'. Try the search tool.";
            }
        }

        try
        {
            Network net = await LoadNetworkAsync();
            var storages = net.Nodes.Values.Where(node => node.IsStorage && (only == null || node.Product == only))
                .OrderBy(node => node.Product == null ? "~" : data.ProductName(node.Product))
                .ThenBy(node => node.Id)
                .ToList();
            var text = new StringBuilder();
            text.AppendLine($"Storages ({storages.Count}):");
            foreach (NetworkNodeInfo storage in storages)
            {
                text.AppendLine("  " + net.Describe(storage, data)
                    + (storage.FillPct >= 95 ? "  <- FULL" : storage.Stored == 0 && storage.Product != null ? "  <- EMPTY" : ""));
                AppendLinks(text, net, data, storage);
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_balancers"), Description(
        "Balancers in the running game: what each one takes in from and sends out to (the buildings at the ends of " +
        "its belts or pipes), which ports have priority, forced even splits, and whether it is paused.")]
    public static async Task<string> LiveBalancers(DataStore store,
        [Description("Optional product ID or name: only balancers touching buildings that make, use or store it")] string? product = null)
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        try
        {
            Network net = await LoadNetworkAsync();
            IEnumerable<BalancerInfo> list = net.Balancers;
            if (!string.IsNullOrWhiteSpace(product))
            {
                Product? wanted = data.FindProduct(product);
                if (wanted == null)
                {
                    return $"Unknown product '{product}'. Try the search tool.";
                }

                var ids = net.Nodes.Values
                    .Where(node => node.IsStorage ? node.Product == wanted.Id : RunsRecipeWith(data, node, producer => producer.OutputRate(wanted.Id) > 0 || producer.InputRate(wanted.Id) > 0))
                    .Select(node => node.Id)
                    .ToHashSet();
                list = net.BalancersTouching(ids);
            }

            var all = list.OrderBy(balancer => balancer.Id).ToList();
            if (all.Count == 0)
            {
                return net.Balancers.Count == 0 && net.Nodes.Count > 0
                    ? "No balancers found. If you have some, the game is running an older version of the mod: restart the game."
                    : "No balancers found.";
            }

            var text = new StringBuilder();
            text.AppendLine($"Balancers ({all.Count}): in from ...; out to ... (PRIORITY marks prioritized ports)");
            foreach (BalancerInfo balancer in all)
            {
                text.AppendLine("  " + net.DescribeBalancer(balancer));
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_flow"), Description(
        "Trace a product's path through the running base, from source to end: every machine that makes or uses it and " +
        "every storage holding it, with what each one feeds and is fed by, and the full chains from makers to users.")]
    public static async Task<string> LiveFlow(DataStore store,
        [Description("Product ID or name, e.g. 'Mechanical Parts' or 'Product_Copper'")] string product)
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        Product? wanted = data.FindProduct(product);
        if (wanted == null)
        {
            return $"Unknown product '{product}'. Try the search tool.";
        }

        try
        {
            Network net = await LoadNetworkAsync();
            var relevant = net.Nodes.Values.Where(node => Makes(node) || Uses(node) || Holds(node)).ToHashSet();

            var text = new StringBuilder();
            text.AppendLine($"Flow of {wanted.Name} ({relevant.Count} buildings):");
            foreach (var (title, filter) in new (string, Func<NetworkNodeInfo, bool>)[] { ("Made by", Makes), ("Stored in", Holds), ("Used by", Uses) })
            {
                var list = relevant.Where(filter).OrderBy(node => node.Id).ToList();
                if (list.Count == 0)
                {
                    text.AppendLine($"{title}: none" + (title == "Made by" ? " (it comes from mines, farms, pumps or trade, delivered by trucks)" : ""));
                    continue;
                }

                text.AppendLine($"{title}:");
                foreach (NetworkNodeInfo node in list)
                {
                    text.AppendLine("  " + net.Describe(node, data));
                    AppendLinks(text, net, data, node);
                }
            }

            var ids = relevant.Select(node => node.Id).ToHashSet();
            var balancers = net.BalancersTouching(ids).OrderBy(balancer => balancer.Id).ToList();
            if (balancers.Count > 0)
            {
                text.AppendLine("Balancers on these lines:");
                foreach (BalancerInfo balancer in balancers)
                {
                    text.AppendLine("  " + net.DescribeBalancer(balancer));
                }
            }

            // Chains from each maker downstream until a user (or a dead end), through relevant buildings only.
            text.AppendLine("Paths (maker -> ... -> user; '[trucks]' where a building is not connected onward):");
            int paths = 0;
            foreach (NetworkNodeInfo start in relevant.Where(Makes).OrderBy(node => node.Id))
            {
                foreach (List<NetworkNodeInfo?> path in Walk(net, start, relevant, Uses))
                {
                    text.AppendLine("  " + string.Join(" -> ", path.Select(node => node == null ? "[trucks]" : net.Describe(node, data))));
                    if (++paths >= 40)
                    {
                        text.AppendLine("  ... (more paths not shown)");
                        return text.ToString();
                    }
                }
            }

            if (paths == 0)
            {
                text.AppendLine("  none");
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }

        bool Makes(NetworkNodeInfo node) => node.IsMachine && RunsRecipeWith(data, node, producer => producer.OutputRate(wanted.Id) > 0);

        bool Uses(NetworkNodeInfo node) => node.IsMachine && RunsRecipeWith(data, node, producer => producer.InputRate(wanted.Id) > 0);

        bool Holds(NetworkNodeInfo node) => node.IsStorage && node.Product == wanted.Id;
    }

    /// <summary>Per-minute made and used of some products (all when null), or null when the game does not answer.</summary>
    private static Task<ProductHistoryResponse?> TryHistoryAsync(IEnumerable<string>? ids, int minutes)
    {
        string only = ids == null ? "" : "&ids=" + Uri.EscapeDataString(string.Join(",", ids));
        return s_client.TryGetAsync<ProductHistoryResponse>($"/api/v1/products/history?resolution=month&count={minutes}&series=produced,consumed,stored" + only);
    }

    private static async Task<Network> LoadNetworkAsync() =>
        new Network(await s_client.GetAsync<NetworkResponse>("/api/v1/mod/foreman/network"));

    /// <summary>One of the machine's recipes matches, by the exported recipe data.</summary>
    private static bool RunsRecipeWith(GameData data, NetworkNodeInfo node, Func<Producer, bool> match) =>
        (node.Recipes ?? []).Any(recipe => data.Producers.TryGetValue($"{node.Building}:{recipe}", out Producer? producer) && match(producer));

    private static IEnumerable<List<NetworkNodeInfo?>> Walk(Network net, NetworkNodeInfo start, HashSet<NetworkNodeInfo> relevant, Func<NetworkNodeInfo, bool> isEnd)
    {
        var stack = new Stack<List<NetworkNodeInfo?>>();
        stack.Push([start]);
        while (stack.Count > 0)
        {
            List<NetworkNodeInfo?> path = stack.Pop();
            NetworkNodeInfo last = path[^1]!;
            var next = net.Downstream(last).Where(node => relevant.Contains(node) && !path.Contains(node)).ToList();
            if (path.Count > 1 && isEnd(last))
            {
                yield return path;
                continue;
            }

            if (next.Count == 0 || path.Count > 8)
            {
                yield return [.. path, null];
                continue;
            }

            foreach (NetworkNodeInfo node in next)
            {
                stack.Push([.. path, node]);
            }
        }
    }

    private static void AppendLinks(StringBuilder text, Network net, GameData data, NetworkNodeInfo node)
    {
        if (!node.HasLinks)
        {
            text.AppendLine("      not connected to belts or pipes: trucks only");
            return;
        }

        var from = net.Upstream(node).ToList();
        if (from.Count > 0)
        {
            text.AppendLine("      fed by: " + string.Join("; ", from.Select(other => net.Describe(other, data))));
        }

        var to = net.Downstream(node).ToList();
        if (to.Count > 0)
        {
            text.AppendLine("      feeds: " + string.Join("; ", to.Select(other => net.Describe(other, data))));
        }

        foreach (string placed in new[] { net.PlacedNote(node, downstream: false), net.PlacedNote(node, downstream: true) }.Where(note => note.Length > 0))
        {
            text.AppendLine("      " + placed);
        }

        if (!node.IsBuilt)
        {
            text.AppendLine("      the building itself is placed, not built yet");
        }
    }

    /// <summary>
    /// Game months in a period, to turn the game's period totals into per-minute rates. A game month is 30 days.
    /// Null for lifetime (totals are shown instead).
    /// </summary>
    private static async Task<double?> MonthsInAsync(Period period)
    {
        switch (period)
        {
            case Period.LastMonth:
                return 1;
            case Period.LastYear:
                return 12;
            case Period.Lifetime:
                return null;
        }

        string[] date = (await s_client.GetAsync<GameInfo>("/api/v1/game-info")).Date.Split('-');
        double month = date.Length == 3 && double.TryParse(date[1], out double monthOfYear) ? monthOfYear : 1;
        double day = date.Length == 3 && double.TryParse(date[2], out double dayOfMonth) ? dayOfMonth : 1;
        return period == Period.ThisMonth ? Math.Max(day / 30, 1.0 / 30) : Math.Max(month - 1 + day / 30, 1.0 / 30);
    }

    private static bool TryParsePeriod(string text, out Period period, [System.Diagnostics.CodeAnalysis.NotNullWhen(false)] out string? error)
    {
        if (Enum.TryParse(text, ignoreCase: true, out period) && Enum.IsDefined(period))
        {
            error = null;
            return true;
        }

        error = $"Unknown period '{text}'. Use one of: {string.Join(", ", Enum.GetValues<Period>().Select(value => value.QueryName))}.";
        return false;
    }

    private static string GroupLine(MachineGroup group)
    {
        string recipes = string.Join(", ", group.Recipes);
        string states = string.Join(", ", group.States.Select(state => $"{state.Key} {state.Value}"));
        var flags = new List<string>();
        if (group.LastMonth is { } month)
        {
            if (month.MissingInput >= 20)
            {
                flags.Add("STARVED");
            }

            if (month.FullOutput >= 20)
            {
                flags.Add("BACKED UP");
            }

            if (month.CannotWork >= 10)
            {
                flags.Add("CAN'T WORK (power, workers, maintenance?)");
            }
        }

        return $"{group.Count} x {group.Name} ({group.Building}) [{(recipes.Length > 0 ? recipes : "no recipe")}]: "
            + ProductivityText(group.LastMonth)
            + $"; now {states}"
            + (group.Constructed < group.Count ? $"; {group.Count - group.Constructed} not constructed" : "")
            + (group.Paused > 0 ? $"; {group.Paused} paused" : "")
            + (flags.Count > 0 ? "  <- " + string.Join(", ", flags) : "");
    }

    private static string ProductivityText(Productivity? productivity) => productivity switch
    {
        null => "no full month yet",
        { PausedThroughout: true } => "paused all month",
        { } month => $"{Fmt(month.Working)}% / {Fmt(month.MissingInput)}% / {Fmt(month.FullOutput)}% / {Fmt(month.CannotWork)}%"
            + (month.Paused > 0 ? $" of the time not paused ({MachineTimeExtensions.PausedNote(month.Paused)})" : ""),
    };

    private static string ShortName(string series) => series
        .Replace("producedBy", "").Replace("consumedBy", "").Replace("consumedAs", "as ").ToLowerInvariant();

    /// <summary>"&amp;ids=..." for the products named, "" for none; an error when a name is not known.</summary>
    private static string ResolveIds(GameData data, string? products, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(products))
        {
            return "";
        }

        var ids = new List<string>();
        foreach (string name in products.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            Product? product = data.FindProduct(name);
            if (product == null)
            {
                error = $"Unknown product '{name}'. Try the search tool.";
                return "";
            }

            ids.Add(product.Id);
        }

        return "&ids=" + Uri.EscapeDataString(string.Join(",", ids));
    }
}

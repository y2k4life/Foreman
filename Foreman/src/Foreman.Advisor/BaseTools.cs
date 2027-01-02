using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Alerts;
using Foreman.Application.Domain.Farms;
using Foreman.Application.Domain.Maintenance;
using Foreman.Application.Domain.Research;
using Foreman.Application.Domain.Unity;
using Foreman.Application.Domain.Wells;
using Foreman.Application.Domain.World;
using ModelContextProtocol.Server;
using Foreman.Application.World;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Live tools over the Foreman routes for maintenance, Unity, the game's alerts, crop farms and the world map
/// with the main ship. Rates per game month = per minute. <see cref="SummaryAsync"/> adds the short version of each
/// to check_base.
/// </summary>
[McpServerToolType]
public static class BaseTools
{
    private static readonly LiveClient s_client = new LiveClient();

    [McpServerTool(Name = "live_maintenance"), Description(
        "Maintenance in the running game, per kind (Maintenance I, II...): what all buildings and vehicles need per minute " +
        "now and at most, what was produced and consumed last month, stored and buffer size, minutes left if it is " +
        "falling, each maintenance depot's output, and the biggest consumers by building type.")]
    public static async Task<string> LiveMaintenance()
    {
        try
        {
            MaintenanceResponse maintenance = await s_client.GetAsync<MaintenanceResponse>("/api/v1/mod/foreman/maintenance");
            double depotsNow = maintenance.Depots.Where(depot => !depot.Paused).Sum(depot => depot.PerMonthNow);
            var text = new StringBuilder();
            text.AppendLine("Maintenance, per minute (1 game month = 1 minute):");
            foreach (MaintenanceKind kind in maintenance.Kinds)
            {
                text.AppendLine($"  {kind.Name}: needed now {Fmt(kind.NeededPerMonth)}/min (at most {Fmt(kind.NeededMaxPerMonth)}); "
                    + $"last month made {Fmt(kind.ProducedLastMonth)}, used {Fmt(kind.ConsumedLastMonth)}; "
                    + $"stored {Fmt(kind.Stored)}/{Fmt(kind.Capacity)}, change last month {Fmt(kind.ChangeLastMonth)}");
                double net = kind.ProducedLastMonth - kind.ConsumedLastMonth;
                if (net < -0.01 && kind.Stored > 0)
                {
                    text.AppendLine($"    FALLING: {Fmt(-net)}/min more used than made; the buffer lasts about {Fmt(kind.Stored / -net)} min.");
                }

                if (depotsNow > 0 && kind.NeededPerMonth > depotsNow * 1.001)
                {
                    text.AppendLine($"    SHORT: depots make {Fmt(depotsNow)}/min now, {Fmt(kind.NeededPerMonth - depotsNow)}/min less than needed.");
                }

                var consumers = kind.Consumers.Take(8).Select(consumer => $"{consumer.Count} x {consumer.Name} {Fmt(consumer.DemandPerMonth)}").ToList();
                if (consumers.Count > 0)
                {
                    text.AppendLine("    biggest users (per minute): " + string.Join("; ", consumers));
                }
            }

            text.AppendLine("Depots:");
            foreach (MaintenanceDepotInfo depot in maintenance.Depots)
            {
                text.AppendLine($"  {Labels.Of(depot.Title, depot.Name, depot.Id)}: {Fmt(depot.PerMonthNow)}/min now, {depot.State}"
                    + (depot.Boosted ? ", BOOSTED" : "") + (depot.Paused ? ", PAUSED" : ""));
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_unity"), Description(
        "Unity in the running game: stored and cap, change last month (and what it could be), and generated and spent " +
        "last month by category (settlements, boosts, world mines and oil rigs, research...). Use before boosting or " +
        "repairing a world mine, which costs Unity every month.")]
    public static async Task<string> LiveUnity()
    {
        try
        {
            UnityResponse unity = await s_client.GetAsync<UnityResponse>("/api/v1/mod/foreman/unity");
            if (!unity.Available)
            {
                return "Unity is not available in this game.";
            }

            double change = unity.ChangeLastMonth;
            var text = new StringBuilder();
            text.AppendLine($"Unity: {Fmt(unity.Stored)} of {Fmt(unity.Cap)}; last month {(change >= 0 ? "+" : "")}{Fmt(change)} "
                + $"(could be {Fmt(unity.PossibleChangeLastMonth)}).");
            text.AppendLine("  Generated last month: " + string.Join("; ", unity.Generated.Select(category => $"{category.Name} {Fmt(category.LastMonth)}")));
            text.AppendLine("  Spent last month: " + string.Join("; ", unity.Consumed.Select(category => $"{category.Name} {Fmt(category.LastMonth)}")));
            if (change < 0 && unity.Stored > 0)
            {
                text.AppendLine($"  FALLING: at this rate it runs out in about {Fmt(unity.Stored / -change)} min.");
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_alerts"), Description(
        "The game's active notifications (the alerts panel): critical first, then warnings, grouped by kind with the " +
        "buildings or vehicles they are about.")]
    public static async Task<string> LiveAlerts()
    {
        try
        {
            AlertsResponse response = await s_client.GetAsync<AlertsResponse>("/api/v1/mod/foreman/alerts");
            if (response.Alerts.Count == 0)
            {
                return "No active alerts.";
            }

            var text = new StringBuilder();
            text.AppendLine($"Active alerts ({response.Alerts.Count}):");
            foreach (IGrouping<(string Style, string Message), AlertInfo> group in response.Alerts.GroupBy(alert => (alert.Style, alert.Message)))
            {
                var about = group.Select(alert => alert.About).OfType<string>().Where(name => name.Length > 0).Distinct().ToList();
                text.AppendLine($"  [{group.Key.Style}] {group.Key.Message}" + (group.Count() > 1 ? $" (x{group.Count()})" : "")
                    + (about.Count > 0 ? ": " + string.Join(", ", about.Take(6)) + (about.Count > 6 ? $", +{about.Count - 6} more" : "") : ""));
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_farms"), Description(
        "Crop farms in the running game: state, what grows now, growth %, minutes to harvest and harvest estimate, " +
        "whether it lacks water or will dry out, fertility against its target, the crop rotation, average yield per year " +
        "and harvested crops waiting to be picked up. Use for 'when are the potatoes coming'.")]
    public static async Task<string> LiveFarms(DataStore store)
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        try
        {
            FarmsResponse response = await s_client.GetAsync<FarmsResponse>("/api/v1/mod/foreman/farms");
            if (response.Farms.Count == 0)
            {
                return "No crop farms built.";
            }

            var text = new StringBuilder();
            text.AppendLine($"Crop farms ({response.Farms.Count}); times in minutes (1 game month = 1 minute):");
            foreach (FarmInfo farm in response.Farms)
            {
                text.AppendLine("  " + FarmLine(farm, data));
                var rotation = farm.Rotation.Select(crop => string.IsNullOrEmpty(crop) ? "(empty)" : crop.Replace("Crop_", "")).ToList();
                text.AppendLine($"      rotation: {string.Join(" -> ", rotation)} (slot {farm.RotationIndex + 1}, {Fmt(farm.RotationMonths)} min round)"
                    + $"; water {Fmt(farm.SoilWater)}/{Fmt(farm.SoilWaterCapacity)}, needs {Fmt(farm.WaterNeedPerMonth)}/min"
                    + $"; fertility {farm.Fertility}%" + (farm.FertilityTarget > 0 ? $" (target {farm.FertilityTarget}%)" : ""));
                var yield = farm.YieldPerYear.Select(amount => $"{data.ProductName(amount.Product)} {Fmt(amount.Quantity / 12.0)}/min").ToList();
                if (yield.Count > 0)
                {
                    text.AppendLine("      average yield: " + string.Join("; ", yield));
                }
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_world"), Description(
        "World map and main ship in the running game. The ship: status, where it is, HP, fuel, crew, battle score, " +
        "weapons and parts. Locations: explored or not, what is there (mine / oil rig with product, output and Unity " +
        "cost, cargo ship wreck, settlement), repair cost, a known enemy's battle score against the ship's, and the " +
        "round trip from home. Hidden locations only say what kind of site they hold. 'product' filters to one product.")]
    public static async Task<string> LiveWorld(DataStore store,
        [Description("Optional product ID or name: only locations with a mine or oil rig for it")] string? product = null)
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
            WorldResponse world = await s_client.GetAsync<WorldResponse>("/api/v1/mod/foreman/world");
            var text = new StringBuilder();
            MainShipInfo? ship = world.Ship;
            double myScore = ship?.BattleScore ?? 0;
            double scoreNow = ship == null ? 0 : BattleRules.ScoreNow(myScore, ship.Hp, ship.MaxHp);
            if (ship != null)
            {
                text.AppendLine($"MAIN SHIP {ship.Title}: {ship.Status}"
                    + (ship.AtHome ? " (at home)" : ship.LocationId is int location ? $" (at location {location})" : " (travelling)"));
                text.AppendLine($"  HP {Fmt(ship.Hp)}/{Fmt(ship.MaxHp)} (needs {Fmt(ship.MinOperableHp)} to sail); "
                    + $"fuel {Fmt(ship.Fuel)}/{Fmt(ship.FuelCapacity)} {data.ProductName(ship.FuelProduct ?? "")}; "
                    + $"crew {Fmt(ship.CrewRequired)}{(ship.HasCrew ? "" : " - NOT ENOUGH CREW")}; battle score {Fmt(myScore)}"
                    + (scoreNow < myScore ? $" at full HP, about {Fmt(scoreNow)} with the damage" : ""));
                var weapons = ship.Weapons.Select(weapon => $"{weapon.Name} (dmg {weapon.Damage}, range {weapon.Range})").ToList();
                text.AppendLine("  weapons: " + (weapons.Count > 0 ? string.Join("; ", weapons) : "none"));
                text.AppendLine("  parts: " + string.Join(", ", ship.Parts));
            }
            else
            {
                text.AppendLine("No main ship yet (repair the shipyard ship first).");
            }

            var locations = world.Locations.Where(location => location.State != "Hidden" && location.Id != world.HomeId).ToList();
            var hidden = world.Locations.Where(location => location.State == "Hidden").ToList();
            if (only != null)
            {
                locations = locations.Where(location => location.Site?.Product == only).ToList();
                hidden = hidden.Where(location => location.Site?.Product == only).ToList();
            }

            text.AppendLine($"LOCATIONS you can see ({locations.Count}):");
            foreach (LocationInfo location in locations.OrderBy(location => location.RoundTrip?.Months ?? 999))
            {
                text.AppendLine("  " + LocationLine(location, data, ship));
            }

            if (hidden.Count > 0)
            {
                var kinds = hidden.Select(location => location.Site).OfType<SiteInfo>()
                    .GroupBy(site => SiteKind(site, data)).Select(group => $"{group.Count()} x {group.Key}").ToList();
                text.AppendLine($"NOT REVEALED YET: {hidden.Count} locations" + (kinds.Count > 0 ? $", holding {string.Join(", ", kinds)}" : "")
                    + ". Explore nearby locations with the main ship to reveal them.");
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "live_wells"), Description(
        "Underground reserves under the well pumps in the running game (groundwater, crude oil): amount, capacity and % " +
        "full, which pumps draw from each, how much they drew last month, and for groundwater the refill from rain this " +
        "year with the years left if the reserve is falling. Also the weather now and next, this year's rain, and the pump " +
        "speed when groundwater runs out. Needs the Foreman mod with the wells route.")]
    public static async Task<string> LiveWells(DataStore store)
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        WellsResponse? wells = await s_client.TryGetAsync<WellsResponse>("/api/v1/mod/foreman/wells");
        if (wells == null)
        {
            return "The wells route is not available: rebuild and enable the Foreman mod (it needs /api/v1/mod/foreman/wells), then restart the game.";
        }

        var text = new StringBuilder();
        if (wells.Weather is { } weather)
        {
            text.AppendLine($"Weather: {weather.Current} now (rain {weather.RainIntensity}%), next {weather.Next}; this year's rain {weather.RainThisYear}% "
                + "(sum over the 24 fortnights: rain counts 50%, heavy rain 100%).");
        }

        if (wells.DepletedPumpSpeed is int speed)
        {
            text.AppendLine(speed > 0
                ? $"An empty groundwater reserve slows its pumps to {Fmt(speed)}% (difficulty setting), with a small emergency trickle."
                : "An empty groundwater reserve stops its pumps until it rains (difficulty setting).");
        }

        text.AppendLine("Groundwater refills on rainy days by 0.185% of capacity per day times the rain intensity. Crude oil reserves never refill.");
        foreach (ReserveInfo reserve in wells.Reserves)
        {
            text.AppendLine("  " + ReserveLine(new ReserveSummary(reserve), data));
            text.AppendLine("      pumps: " + string.Join(", ", reserve.Pumps.Select(pump => Labels.Of(pump.Title, pump.Name, pump.Id)
                + (pump.Paused ? " paused" : pump.WorkingLastMonth is double working ? $" {Fmt(working)}% working" : ""))));
        }

        return text.ToString();
    }

    /// <summary>
    /// Short lines for check_base: critical alerts, maintenance and Unity trend, farms for crops that are running out,
    /// and the main ship. Each part is skipped quietly when its route is missing (older mod).
    /// </summary>
    internal static async Task<string> SummaryAsync(GameData data, IReadOnlyCollection<string> shortProducts,
        IReadOnlyDictionary<string, (double Stored, double PerMinute)> shortRates)
    {
        var text = new StringBuilder();
        if (await s_client.TryGetAsync<AlertsResponse>("/api/v1/mod/foreman/alerts") is { } alerts)
        {
            var serious = alerts.Alerts.Where(alert => alert.Style is "Critical" or "Warning")
                .GroupBy(alert => (alert.Style, alert.Message)).ToList();
            if (serious.Count > 0)
            {
                text.AppendLine("GAME ALERTS:");
                foreach (IGrouping<(string Style, string Message), AlertInfo> group in serious.Take(10))
                {
                    text.AppendLine($"  [{group.Key.Style}] {group.Key.Message}{(group.Count() > 1 ? $" (x{group.Count()})" : "")}");
                }
            }
        }

        // Population, power, maintenance and Unity are rows of the VITALS table at the top of check_base.
        if (await s_client.TryGetAsync<ResearchResponse>("/api/v1/mod/foreman/research?nodes=false") is { } research)
        {
            text.AppendLine(ResearchTools.SummaryLine(research));
        }

        if (shortProducts.Count > 0 && await s_client.TryGetAsync<FarmsResponse>("/api/v1/mod/foreman/farms") is { } farms)
        {
            foreach (string id in shortProducts)
            {
                string name = data.ProductName(id);
                var growing = farms.Farms.Where(farm => farm.Crop?.Product == id).ToList();
                bool inRotation = farms.Farms.Any(farm => farm.Rotation.Any(crop =>
                    !string.IsNullOrEmpty(crop) && name.Replace(" ", "").Contains(crop.Replace("Crop_", ""), StringComparison.OrdinalIgnoreCase)));
                if (growing.Count == 0 && !inRotation)
                {
                    continue;
                }

                text.AppendLine($"FARMS for {name}:" + (growing.Count == 0 ? " none growing it right now (it is later in a rotation)" : ""));
                foreach (FarmInfo farm in growing)
                {
                    text.AppendLine("  " + FarmLine(farm, data));
                }

                if (growing.Count > 0 && shortRates.TryGetValue(id, out var rate) && rate.PerMinute > 0)
                {
                    double lasts = rate.Stored / rate.PerMinute;
                    double next = growing.Min(farm => farm.Crop!.MonthsToHarvest);
                    text.AppendLine(lasts >= next
                        ? $"  OK: the {Fmt(rate.Stored)} stored lasts about {Fmt(lasts)} min, the next harvest is in about {Fmt(next)} min."
                        : $"  GAP: the {Fmt(rate.Stored)} stored lasts about {Fmt(lasts)} min, but the next harvest is in about {Fmt(next)} min.");
                }
            }
        }

        // Reserves: only the ones worth a line (low, falling, or crude oil that never refills).
        if (await s_client.TryGetAsync<WellsResponse>("/api/v1/mod/foreman/wells") is { } wells)
        {
            var reserves = wells.Reserves.Select(reserve => new ReserveSummary(reserve)).ToList();
            var notable = reserves.Where(reserve => reserve.Running > 0
                && (reserve.PercentFull < 50 || reserve.YearsLeft is < 50 || (!reserve.Refills && reserve.DrawPerMonth > 0))).ToList();
            text.AppendLine(notable.Count == 0
                ? $"WELLS: {reserves.Count} reserves, all holding (groundwater refilled by rain at least as fast as it is pumped)"
                : "WELLS:");
            foreach (ReserveSummary reserve in notable)
            {
                text.AppendLine("  " + ReserveLine(reserve, data));
            }
        }

        if (await s_client.TryGetAsync<WorldResponse>("/api/v1/mod/foreman/world") is { Ship: { } ship })
        {
            text.AppendLine($"MAIN SHIP: {ship.Status}; HP {Fmt(ship.Hp)}/{Fmt(ship.MaxHp)}, "
                + $"fuel {Fmt(ship.Fuel)}/{Fmt(ship.FuelCapacity)}, battle score {Fmt(ship.BattleScore)}");
        }

        return text.Length > 0 ? "\n" + text : "";
    }

    private static string FarmLine(FarmInfo farm, GameData data)
    {
        CropInfo? crop = farm.Crop;
        string growing = crop == null
            ? "nothing growing"
            : $"{(!string.IsNullOrEmpty(crop.Product) ? data.ProductName(crop.Product) : crop.Name)} {crop.Growth}% grown, "
                + $"harvest in about {Fmt(crop.MonthsToHarvest)} min, ~{Fmt(crop.HarvestEstimate)} expected"
                + (crop.MissingWater ? $", MISSING WATER for {crop.DaysMissingWater} days" : "")
                + (crop.WillDrySoon ? " - WILL DRY OUT SOON" : "");
        var waiting = farm.Waiting.Select(amount => $"{data.ProductName(amount.Product)} {Fmt(amount.Quantity)}").ToList();
        return $"{Labels.Of(farm.Title, farm.Name, farm.Id)}: {farm.State}{(farm.Paused ? ", PAUSED" : "")}; {growing}"
            + (waiting.Count > 0 ? $"; waiting for pickup: {string.Join(", ", waiting)}" : "");
    }

    private static string SiteKind(SiteInfo site, GameData data) => site.Kind switch
    {
        "mine" => $"{site.Name} ({data.ProductName(site.Product ?? "")})",
        "cargoShipWreck" => "cargo ship wreck",
        "settlement" => "settlement",
        _ => site.Name,
    };

    private static string OddsText(BattleOdds odds, MainShipInfo? ship) => odds switch
    {
        BattleOdds.Win => "you should win",
        BattleOdds.Risky => "close, risky",
        BattleOdds.Stronger => "STRONGER THAN YOUR SHIP",
        BattleOdds.NoWeapons => "YOUR SHIP HAS NO WEAPONS",
        _ => $"YOUR SHIP CANNOT SAIL: repair it to {Fmt(ship?.MinOperableHp ?? 0)} HP first",
    };

    private static string LocationLine(LocationInfo location, GameData data, MainShipInfo? ship)
    {
        var parts = new List<string> { $"{location.Name} ({location.Id}) [{location.State}]" };
        if (location.Site is { } site)
        {
            string what = SiteKind(site, data);
            if (site.Kind == "mine")
            {
                what += $", {Fmt(site.PerMonth ?? 0)}/min at level {site.Level ?? 0}, {Fmt(site.UnityPerMonth ?? 0)} Unity/min";
            }

            if (site.Repaired is bool repaired)
            {
                what += repaired ? ", REPAIRED"
                    : site.BeingRepaired == true ? $", being repaired {site.RepairProgress ?? 0}%"
                    : ", not repaired";
            }

            var cost = (site.RepairCost ?? []).Select(amount => $"{Fmt(amount.Quantity)} {data.ProductName(amount.Product)}").ToList();
            if (cost.Count > 0 && site.Repaired != true)
            {
                what += $" (repair: {string.Join(", ", cost)})";
            }

            parts.Add(what);
        }

        if (location.Enemy is { } enemy)
        {
            if (enemy.Known)
            {
                double score = enemy.BattleScore ?? 0;
                double myScore = ship?.BattleScore ?? 0;
                BattleVerdict v = BattleRules.VerdictOf(myScore, ship?.Hp ?? 0, ship?.MaxHp ?? 0, ship?.MinOperableHp ?? 0, score);
                string verdict = " - " + OddsText(v.Odds, ship);
                if (v.RepairChangesIt)
                {
                    verdict += $"; repaired: {OddsText(v.Repaired, ship)}";
                }

                string yours = v.ScoreNow < myScore ? $"{Fmt(myScore)} at full HP, about {Fmt(v.ScoreNow)} at {Fmt(v.HpPercent)} % HP" : Fmt(myScore);
                parts.Add($"ENEMY: battle score {Fmt(score)} vs yours {yours}, {Fmt(enemy.Ships ?? 0)} ships, {Fmt(enemy.Hp ?? 0)} HP{verdict}");
            }
            else
            {
                parts.Add("ENEMY: present, strength unknown");
            }
        }

        if (location.HasLoot == true)
        {
            parts.Add("has loot");
        }

        if (location.RoundTrip is { } trip)
        {
            parts.Add($"round trip {Fmt(trip.Months)} min, {Fmt(trip.Fuel)} fuel");
        }

        return string.Join("; ", parts);
    }

    private static string ReserveLine(ReserveSummary reserve, GameData data)
    {
        string head = $"{data.ProductName(reserve.Product)} reserve: {Fmt(reserve.Quantity)}/{Fmt(reserve.Capacity)} ({reserve.PercentFull}%), "
            + $"{reserve.Running} of {reserve.Pumps} pumps running, drawing about {Fmt(reserve.DrawPerMonth)}/min";
        string trend = !reserve.Refills
            ? reserve.DrawPerMonth > 0 ? $"; never refills: lasts about {Fmt(reserve.Quantity / reserve.DrawPerMonth / 12)} years at this draw" : "; never refills"
            : reserve.YearsLeft is double years
                ? $"; rain puts back {Fmt(reserve.RefillThisYear)} this year against {Fmt(reserve.DrawPerMonth * 12)} drawn: "
                    + $"falls {Fmt(reserve.NetLossPerYear)}/year, about {Fmt(years)} years left"
                : $"; rain puts back {Fmt(reserve.RefillThisYear)} this year against {Fmt(reserve.DrawPerMonth * 12)} drawn: holds or refills";
        return head + trend;
    }

    /// <summary>One underground reserve with what its running pumps draw and what rain puts back this year.</summary>
    private sealed class ReserveSummary
    {
        public ReserveSummary(ReserveInfo reserve)
        {
            var running = reserve.Pumps.Where(pump => pump.Constructed && !pump.Paused).ToList();
            Product = reserve.Product;
            Quantity = reserve.Quantity;
            Capacity = reserve.Capacity;
            PercentFull = reserve.PercentFull;
            Refills = reserve.RefillsFromRain;
            RefillThisYear = reserve.RefillThisYear ?? 0;
            // Only running pumps draw: a paused one still reports last month.
            DrawPerMonth = running.Sum(pump => pump.DrawPerMonth ?? 0);
            Pumps = reserve.Pumps.Count;
            Running = running.Count;
        }

        public string Product { get; }

        public double Quantity { get; }

        public double Capacity { get; }

        public int PercentFull { get; }

        public bool Refills { get; }

        public double RefillThisYear { get; }

        public double DrawPerMonth { get; }

        public int Pumps { get; }

        public int Running { get; }

        /// <summary>Net loss per year (draw minus this year's rain refill); not positive when it holds or grows.</summary>
        public double NetLossPerYear => DrawPerMonth * 12 - RefillThisYear;

        public double? YearsLeft => NetLossPerYear > 0.01 ? Quantity / NetLossPerYear : null;
    }
}

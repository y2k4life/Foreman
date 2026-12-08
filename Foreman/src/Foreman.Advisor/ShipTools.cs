using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Game;
using Foreman.Advisor.Extensions;
using Foreman.Application.Domain.Network;
using Foreman.Application.Domain.Ships;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Cargo ships, cargo depots and world map mines / oil rigs from the Foreman /api/v1/mod/foreman/ships route, and the
/// import check: is what the ships bring in enough for what the base uses, and does island storage cover the wait
/// between deliveries. Rates are per game month = per minute.
/// </summary>
[McpServerToolType]
public static class ShipTools
{
    private static readonly LiveClient s_client = new LiveClient();

    [McpServerTool(Name = "live_ships"), Description(
        "Cargo ships, cargo depots and world map mines / oil rigs in the running game: each ship's depot, job (mine or oil " +
        "rig import, contract, none), status, whether it is at sea, round trip time, cargo on board and fuel; each depot's " +
        "ship, modules and fuel; each mine's product, rate per minute, stock and reserve. Needs the Foreman mod.")]
    public static async Task<string> LiveShips(DataStore store)
    {
        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        try
        {
            ShipsResponse fleet = await LoadFleetAsync();
            var text = new StringBuilder();
            text.AppendLine("Times in minutes (1 game month = 1 minute), rates per minute.");
            text.AppendLine($"CARGO SHIPS ({fleet.Ships.Count}):");
            foreach (ShipInfo ship in fleet.Ships)
            {
                string where = ship.AtWorld
                    ? "at sea / world map" + (ship.WorldMonthsLeft is double left ? $", {Fmt(left)} min left there" : "")
                    : ship.Docked ? "docked" : "sailing near the island";
                string job = ship.Job switch
                {
                    "worldCargo" => "imports from mines / oil rigs",
                    "contract" => $"contract {ship.Contract}",
                    _ => "no depot, no job",
                };
                text.AppendLine($"  {ship.Label}: {job}{(ship.DepotId is int depot ? $", depot {depot}" : "")}; {where}; status: {ship.Status}"
                    + (ship.Paused ? "; PAUSED" : ""));
                text.AppendLine($"      round trip: {(ship.RoundTripMonths is double trip ? Fmt(trip) + " min" : "not known until its first trip")}"
                    + (ship.FuelSaver ? " (fuel saver on)" : "")
                    + $"; fuel {Fmt(ship.Fuel.Quantity)}/{Fmt(ship.Fuel.Capacity)} {(ship.Fuel.Product != null ? data.ProductName(ship.Fuel.Product) : "")}"
                    + (ship.Fuel.PerJourney is int perJourney ? $", {Fmt(perJourney)} per round trip" : ""));
                if (ship.Cargo.Count > 0)
                {
                    text.AppendLine("      hold: " + string.Join("; ", ship.Cargo.Select(cargo =>
                        $"{(cargo.Product != null ? data.ProductName(cargo.Product) : "unassigned")} {Fmt(cargo.Quantity)}/{Fmt(cargo.Capacity)}")));
                }
            }

            text.AppendLine($"CARGO DEPOTS ({fleet.Depots.Count}):");
            foreach (DepotInfo depot in fleet.Depots)
            {
                text.AppendLine($"  {depot.Label}: {(depot.Constructed ? "" : "NOT BUILT YET; ")}ship {(depot.ShipId is int shipId ? shipId.ToString() : "none")}; "
                    + $"{depot.Modules}/{depot.Slots} module slots used; {(depot.Contract != null ? $"contract {depot.Contract}" : "imports from mines / oil rigs")}; "
                    + $"fuel {Fmt(depot.Fuel.Quantity)}/{Fmt(depot.Fuel.Capacity)} {(depot.Fuel.Product != null ? data.ProductName(depot.Fuel.Product) : "")}");
            }

            var owned = fleet.Mines.Where(mine => mine.Repaired).ToList();
            text.AppendLine($"WORLD MINES AND OIL RIGS you own ({owned.Count}, {fleet.Mines.Count - owned.Count} more not repaired):");
            foreach (MineInfo mine in owned)
            {
                text.AppendLine($"  {mine.Label}: {data.ProductName(mine.Product)} {Fmt(mine.PerMonth)}/min (level {mine.Level}, step {mine.ProductionStep}/{mine.MaxProductionSteps}); "
                    + $"state {mine.State}{(mine.Paused ? ", PAUSED" : "")}{(mine.PenaltyPercent > 0 ? $", -{Fmt(mine.PenaltyPercent)}% for low Unity" : "")}; "
                    + $"stock {Fmt(mine.Stock)}/{Fmt(mine.StockCapacity)}; reserve {(mine.ReserveLeft is int reserve ? Fmt(reserve) : "unlimited")}");
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    [McpServerTool(Name = "check_imports"), Description(
        "Is what the cargo ships import enough? For each product the ships haul from world mines / oil rigs: what the " +
        "base uses, what the ships can bring (hold / round trip), what the mines produce, the time between deliveries, " +
        "and whether island storage (cargo depot modules plus connected storages) lasts until the next delivery. " +
        "'extraShips' adds hypothetical ships like the existing ones (another depot) to see if that fixes a shortfall.")]
    public static async Task<string> CheckImports(DataStore store,
        [Description("Optional product ID or name; default every product the ships import")] string? product = null,
        [Description("Hypothetical extra ships (one per extra depot) with the same hold and round trip as the current ones")] int extraShips = 0,
        [Description("Optional use per minute to plan for, instead of what the base used last month")] double? usePerMinute = null)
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
            ShipsResponse fleet = await LoadFleetAsync();
            var importers = fleet.Ships.Where(ship => ship.Job == "worldCargo" && !ship.Paused).ToList();
            var products = importers.SelectMany(ship => ship.Cargo).Select(cargo => cargo.Product).OfType<string>()
                .Where(id => only == null || id == only).Distinct().ToList();
            if (products.Count == 0)
            {
                return only != null
                    ? $"No cargo ship imports {data.ProductName(only)}: no depot set to import from mines / oil rigs has a module for it."
                    : "No cargo ship imports anything from mines / oil rigs. " + await LiveShips(store);
            }

            ProductStatsResponse stats = await s_client.GetAsync<ProductStatsResponse>(
                "/api/v1/products/stats?series=stored,consumed,producedByImport&ids=" + Uri.EscapeDataString(string.Join(",", products)));
            NetworkResponse? network = await s_client.TryGetAsync<NetworkResponse>("/api/v1/mod/foreman/network");
            Network? net = network != null ? new Network(network) : null;

            var text = new StringBuilder();
            text.AppendLine("Rates per minute (1 game month = 1 minute). A ship on a mine or oil rig only leaves the depot when the "
                + "mines have enough to fill its hold, so deliveries are full loads.");
            foreach (string id in products)
            {
                string name = data.ProductName(id);
                IReadOnlyDictionary<string, ProductStat> series = stats.Of(id);
                double stored = series.Level("stored");
                double used = usePerMinute ?? series.Get("consumed", Period.LastMonth);
                var ships = importers.Where(ship => ship.Hold(id) > 0).ToList();
                var mines = fleet.Mines.Where(mine => mine.Product == id && mine.Producing).ToList();
                double mineRate = mines.Sum(mine => mine.PerMonth);
                var timed = ships.Where(ship => ship.RoundTripMonths is > 0).ToList();
                double averageHold = ships.Average(ship => ship.Hold(id));
                double? averageTrip = timed.Count > 0 ? timed.Average(ship => ship.RoundTripMonths!.Value) : null;

                // Island storage: everything connected that holds this product, including the depot modules.
                var tanks = net?.Nodes.Values.Where(node => node.IsStorage && node.Product == id).ToList() ?? [];
                double islandCapacity = tanks.Sum(node => node.StorageCapacity);
                double islandNow = tanks.Sum(node => node.Stored);

                text.AppendLine();
                text.AppendLine(name.ToUpperInvariant());
                text.AppendLine($"  Use: {Fmt(used)}/min{(usePerMinute.HasValue ? " (as given)" : " (last month)")}; stored now {Fmt(stored)}"
                    + (tanks.Count > 0 ? $"; island storage {Fmt(islandNow)}/{Fmt(islandCapacity)} in {tanks.Count} tanks/modules" : ""));
                text.AppendLine($"  Mines / oil rigs: {Fmt(mineRate)}/min from {mines.Count} "
                    + $"({string.Join("; ", mines.Select(mine => $"{mine.Label} {Fmt(mine.PerMonth)}/min, stock {Fmt(mine.Stock)}/{Fmt(mine.StockCapacity)}"))})");
                foreach (ShipInfo ship in ships)
                {
                    text.AppendLine($"  {ship.Label}: hold {Fmt(ship.Hold(id))}, round trip {(ship.RoundTripMonths is double trip ? Fmt(trip) + " min" : "unknown (no trip yet)")}"
                        + (ship.RoundTripMonths is > 0 ? $" -> up to {Fmt(ship.Hold(id) / ship.RoundTripMonths!.Value)}/min" : "")
                        + $"; now: {ship.Status}{(ship.AtWorld && ship.WorldMonthsLeft is double left ? $" ({Fmt(left)} min left on the world map)" : "")}");
                }

                if (averageTrip == null)
                {
                    text.AppendLine("  Can't work out the ship rate yet: no ship on this product has finished a trip. Ask again after one.");
                    continue;
                }

                var supply = new ImportSupply
                {
                    Used = used,
                    Stored = stored,
                    IslandCapacity = islandCapacity,
                    MineRate = mineRate,
                    Hold = averageHold,
                    RoundTrip = averageTrip.Value,
                };
                Analyse(text, supply, ships.Count, "NOW");
                if (extraShips > 0)
                {
                    Analyse(text, supply, ships.Count + extraShips, $"WITH {extraShips} MORE SHIP{(extraShips > 1 ? "S" : "")} (another depot each)");
                }
                else if (ships.Count == 1)
                {
                    Analyse(text, supply, 2, "IF A SECOND SHIP (DEPOT) HAULED IT");
                }
            }

            // Fuel for the importing ships, from their depots. A ship sails once per round trip at most, and no more
            // often than its share of the mine output fills its hold.
            foreach (ShipInfo ship in importers.Where(ship => ship.Fuel.PerJourney is > 0 && ship.RoundTripMonths is > 0))
            {
                DepotInfo? depot = fleet.Depots.FirstOrDefault(depot => depot.Id == ship.DepotId);
                var sharing = importers.Where(other => other.Cargo.Any(cargo => cargo.Product != null && ship.Hold(cargo.Product) > 0)).ToList();
                double mineFill = ship.Cargo.Select(cargo => cargo.Product).OfType<string>().Distinct()
                    .Select(id =>
                    {
                        double rate = fleet.Mines.Where(mine => mine.Product == id && mine.Producing).Sum(mine => mine.PerMonth);
                        double holds = sharing.Sum(other => other.Hold(id));
                        return rate > 0 ? holds / rate : double.PositiveInfinity;
                    })
                    .DefaultIfEmpty(0)
                    .Min();
                double roundTrip = ship.RoundTripMonths!.Value;
                double cycle = Math.Max(roundTrip, double.IsFinite(mineFill) ? mineFill : roundTrip);
                double perJourney = ship.Fuel.PerJourney!.Value;
                text.AppendLine();
                text.AppendLine($"Fuel, {ship.Label}: {Fmt(perJourney)} {(ship.Fuel.Product != null ? data.ProductName(ship.Fuel.Product) : "")} per round trip, "
                    + $"a trip about every {Fmt(cycle)} min = about {Fmt(perJourney / cycle)}/min; on board {Fmt(ship.Fuel.Quantity)}/{Fmt(ship.Fuel.Capacity)}"
                    + (depot != null ? $", depot tank {Fmt(depot.Fuel.Quantity)}/{Fmt(depot.Fuel.Capacity)}" : "")
                    + (ship.Fuel.Quantity < perJourney ? "  <- NOT ENOUGH FOR THE NEXT TRIP" : ""));
            }

            return text.ToString();
        }
        catch (LiveException ex)
        {
            return ex.Message;
        }
    }

    internal static Task<ShipsResponse> LoadFleetAsync() => s_client.GetAsync<ShipsResponse>("/api/v1/mod/foreman/ships");

    /// <summary>
    /// Average supply and wait between deliveries for a number of ships of the given hold and round trip on mines
    /// making <see cref="ImportSupply.MineRate"/>. A ship leaves only with a full hold, so deliveries per minute are
    /// limited both by the ships (ships / round trip) and by the mines (mine rate / hold). Island storage has to last
    /// from one delivery to the next.
    /// </summary>
    private static void Analyse(StringBuilder text, ImportSupply supply, int ships, string title)
    {
        double shipDeliveries = ships / supply.RoundTrip;
        double mineDeliveries = supply.Hold > 0 ? supply.MineRate / supply.Hold : 0;
        double deliveries = Math.Min(shipDeliveries, mineDeliveries);
        double average = deliveries * supply.Hold;
        bool shipLimited = shipDeliveries <= mineDeliveries;
        string limit = shipLimited ? "the ships (hold / round trip)" : "the mines / oil rigs (ships wait to fill up)";
        if (deliveries <= 0)
        {
            text.AppendLine($"  {title}: no deliveries: {(supply.MineRate <= 0 ? "no owned, running mine or oil rig makes it" : "no ship hold for it")}.");
            return;
        }

        double gap = 1 / deliveries;
        double needed = supply.Used * gap;

        text.AppendLine($"  {title}: {ships} ship{(ships > 1 ? "s" : "")} bring {Fmt(average)}/min on average, limited by {limit}; "
            + $"a load of {Fmt(supply.Hold)} about every {Fmt(gap)} min.");
        if (average + 1e-6 < supply.Used)
        {
            double runOut = supply.Used - average > 0 ? supply.Stored / (supply.Used - average) : double.PositiveInfinity;
            text.AppendLine($"    NOT ENOUGH: {Fmt(supply.Used - average)}/min short; the {Fmt(supply.Stored)} stored lasts about {Fmt(runOut)} min. "
                + (shipLimited ? "More ships (depots) or faster trips would help." : "More ships won't help: upgrade or add mines / oil rigs, or use less."));
        }
        else
        {
            text.AppendLine($"    Enough on average ({Fmt(average - supply.Used)}/min spare).");
        }

        if (supply.Used > 0 && supply.IslandCapacity > 0)
        {
            text.AppendLine(needed <= supply.IslandCapacity
                ? $"    Storage OK: between deliveries the base uses about {Fmt(needed)}, island storage holds {Fmt(supply.IslandCapacity)}."
                : $"    STORAGE TOO SMALL: between deliveries the base uses about {Fmt(needed)}, island storage holds only {Fmt(supply.IslandCapacity)}, "
                    + $"so it runs dry for about {Fmt((needed - supply.IslandCapacity) / supply.Used)} min each cycle. Add about {Fmt(needed - supply.IslandCapacity)} of storage"
                    + (shipLimited ? ", or more ships." : ", or more mine / oil rig output (more ships won't shorten the wait)."));
        }

        if (supply.Hold > supply.IslandCapacity && supply.IslandCapacity > 0)
        {
            text.AppendLine($"    Note: a full load ({Fmt(supply.Hold)}) is more than island storage ({Fmt(supply.IslandCapacity)}), so the ship waits at the depot "
                + "until there is room, which makes the round trip longer.");
        }
    }

    /// <summary>What one imported product needs and what its ships and mines can bring.</summary>
    private sealed class ImportSupply
    {
        /// <summary>Use per minute.</summary>
        public double Used { get; init; }

        public double Stored { get; init; }

        /// <summary>Storage on the island that holds it, depot modules included.</summary>
        public double IslandCapacity { get; init; }

        /// <summary>What the owned, running mines make per minute.</summary>
        public double MineRate { get; init; }

        /// <summary>Average hold per ship.</summary>
        public double Hold { get; init; }

        /// <summary>Average round trip in minutes.</summary>
        public double RoundTrip { get; init; }
    }
}

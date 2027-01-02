using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.World;
using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core;
using Mafi.Core.Economy;
using Mafi.Core.Entities;
using Mafi.Core.Fleet;
using Mafi.Core.UiState;
using Mafi.Core.WebApi;
using Mafi.Core.World;
using Mafi.Core.World.Entities;

namespace Foreman;

/// <summary>
/// Read-only route with the world map and the main ship. Locations the player has revealed come with what is there
/// (mine, oil rig, cargo ship wreck, settlement), repair cost, a known enemy's strength and the round trip from home.
/// Hidden locations only say what kind of site they hold, so the player knows something is still to be found.
/// Times are in game months (1 month = 1 minute at normal speed).
/// </summary>
internal sealed class WorldApi
{
    private readonly Option<WorldMapManager> _worldMap;
    private readonly Option<TravelingFleetManager> _fleet;

    public WorldApi(Option<WorldMapManager> worldMap, Option<TravelingFleetManager> fleet)
    {
        _worldMap = worldMap;
        _fleet = fleet;
    }

    private static double Round(double v) => Math.Round(v, 2);

    [WebRoute("/api/v1/mod/foreman/world", WebRouteStage.Sim, "GET",
        "Foreman: the main ship (status, location, HP, fuel, crew, battle score, weapons and parts) and world map " +
        "locations: explored state, what is there (mine / oil rig with product and output, cargo ship wreck, settlement), " +
        "repair cost and progress, a known enemy's battle score and HP, and the round trip from home (months, fuel).")]
    private WebRouteResponse World(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        var response = new WorldResponse();
        if (_fleet.HasValue && _fleet.Value.HasFleet)
        {
            response.Ship = DescribeShip(_fleet.Value.TravelingFleet);
        }

        if (_worldMap.HasValue)
        {
            WorldMap map = _worldMap.Value.Map;
            response.HomeId = map.HomeLocation.Id.Value;
            foreach (WorldMapLocation loc in map.Locations.OrderBy(l => l.Id.Value))
            {
                response.Locations.Add(DescribeLocation(loc));
            }
        }

        return RouteJson.Response(response, timer);
    }

    private static MainShipInfo DescribeShip(BattleShip ship)
    {
        FleetEntity fleet = ship.FleetEntity;
        return new MainShipInfo
        {
            Id = ship.Id.Value,
            Title = ship.GetTitle(),
            Status = ship.GetShipStatus(out StateForUi _).Value,
            LocationId = ship.CurrentLocationId?.Value,
            AtHome = ship.IsAtHomeCell,
            AtWorld = ship.IsAtWorld,
            Docked = ship.IsDocked,
            InBattle = ship.InBattle,
            Exploring = ship.IsExploring,
            ExplorationProgress = ship.IsExploring ? ship.ExplorationProgress.ToIntPercentRounded() : (int?)null,
            Hp = ship.CurrentHp,
            MaxHp = ship.MaxHp,
            MinOperableHp = ship.MinOperableHp,
            Fuel = ship.FuelBuffer.Quantity.Value,
            FuelCapacity = ship.FuelBuffer.Capacity.Value,
            FuelProduct = ship.FuelBuffer.Product?.Id.Value,
            CrewRequired = ship.CrewRequired,
            HasCrew = ship.HasAllRequiredCrew,
            BattleScore = ship.BattleFleet.GetBattleScore(),
            Weapons = fleet.Weapons.AsEnumerable().Select(w => new WeaponInfo
            {
                Part = w.Proto.Id.Value,
                Name = w.Proto.Strings.Name.TranslatedString,
                Damage = w.Damage,
                Range = w.Range,
                AvgDamagePer10Rounds = w.AvgDamagePer10Rounds,
            }).ToList(),
            Parts = fleet.Slots.AsEnumerable()
                .Where(s => s.ExistingPart.HasValue)
                .Select(s => s.ExistingPart.Value.Id.Value).ToList(),
            Cargo = ship.Cargo.Where(kv => kv.Value.Quantity.IsPositive)
                .Select(kv => new Amount { Product = kv.Key.Id.Value, Quantity = kv.Value.Quantity.Value }).ToList(),
        };
    }

    /// <summary>
    /// A location as the game's own world map shows it, nothing more, so Foreman never scouts for the player
    /// (<c>WorldMapWindow.setLocationIcon</c>, 0.8.9): a hidden location is only there; an unexplored one shows its site
    /// once radar has scanned it, and loot only as a treasure on a scanned one; an enemy once it is known.
    /// </summary>
    private LocationInfo DescribeLocation(WorldMapLocation loc)
    {
        var info = new LocationInfo
        {
            Id = loc.Id.Value,
            State = loc.State.ToString(),
        };
        if (loc.State == WorldMapLocationState.Hidden)
        {
            return info;
        }

        info.Name = loc.Name;
        bool explored = loc.State == WorldMapLocationState.Explored;
        bool siteKnown = explored || loc.IsScannedByRadar;
        if (siteKnown && loc.Entity.HasValue)
        {
            info.Site = DescribeSite(loc.Entity.Value);
        }
        else if (siteKnown && loc.EntityProto.HasValue)
        {
            info.Site = new SiteInfo { Kind = "other", Name = loc.EntityProto.Value.Strings.Name.TranslatedString };
        }

        if (loc.Enemy.HasValue && (loc.IsEnemyKnown || explored))
        {
            info.Enemy = new EnemyInfo { Known = true, BattleScore = loc.Enemy.Value.GetBattleScore(), Hp = loc.Enemy.Value.GetHpSum(), Ships = loc.Enemy.Value.Entities.Count };
        }

        info.HasLoot = loc.Loot.HasValue && (explored || (loc.IsScannedByRadar && loc.Loot.Value.IsTreasure));
        if (_fleet.HasValue && _fleet.Value.ComputeRoundtripPathAndCosts(loc.Id, out int distance, out RelGameDate duration, out Quantity fuel))
        {
            info.RoundTrip = new TripInfo { Distance = distance, Months = Round(duration.TotalDays / 30.0), Fuel = fuel.Value };
        }

        return info;
    }

    private static SiteInfo DescribeSite(IWorldMapEntity entity)
    {
        var site = new SiteInfo
        {
            Id = entity.Id.Value,
            Name = entity.Prototype.Strings.Name.TranslatedString,
            Kind = entity is WorldMapMine ? "mine" : entity is WorldMapCargoShipWreck ? "cargoShipWreck" : entity is WorldMapVillage ? "settlement" : "other",
        };
        if (entity is WorldMapMine mine)
        {
            site.Product = mine.Product.Id.Value;
        }

        site.Title = entity.GetTitle();
        if (entity is WorldMapRepairableEntity repairable)
        {
            site.Repaired = repairable.IsRepaired;
            site.BeingRepaired = repairable.IsBeingRepaired;
            if (repairable.ConstructionProgress.HasValue)
            {
                site.RepairProgress = repairable.ConstructionProgress.Value.Progress.ToIntPercentRounded();
            }

            if (!repairable.IsRepaired)
            {
                site.RepairCost = Cost(repairable.CostToRepair);
            }
        }

        if (entity is WorldMapMine m)
        {
            site.Level = m.Level;
            double perRun = m.GetProducedWithBonus(Math.Max(m.ProductionStep, 1)).Value.ToDouble();
            site.PerMonth = Round(perRun * Duration.OneMonth.Ticks / m.Prototype.ProductionDuration.Ticks);
            site.UnityPerMonth = Round(m.MaxMonthlyUnityConsumed.Value.ToDouble());
        }

        return site;
    }

    private static List<Amount> Cost(AssetValue value)
    {
        var list = new List<Amount>();
        foreach (ProductQuantity p in value.Products)
        {
            list.Add(new Amount { Product = p.Product.Id.Value, Quantity = p.Quantity.Value });
        }

        return list;
    }
}

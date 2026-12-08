using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Foreman.Application.Domain.Ships;
using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Cargo;
using Mafi.Core.Buildings.Cargo.Ships;
using Mafi.Core.Buildings.Cargo.Ships.Modules;
using Mafi.Core.Entities;
using Mafi.Core.UiState;
using Mafi.Core.Utils;
using Mafi.Core.WebApi;
using Mafi.Core.World;
using Mafi.Core.World.Entities;

namespace Foreman;

/// <summary>
/// Read-only route with the cargo ships, the cargo depots they belong to, and the world map mines and oil rigs
/// they haul from. Times are in game months (1 month = 1 minute at normal speed), rates per month.
/// </summary>
internal sealed class ShipsApi
{
    // The ship's time left on the world map is private; read it if this game version still has the field.
    private static readonly FieldInfo s_worldTimerField =
        typeof(CargoShipV2).GetField("m_worldTimer", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly IEntitiesManager _entities;
    private readonly Option<WorldMapManager> _worldMap;

    public ShipsApi(IEntitiesManager entities, Option<WorldMapManager> worldMap)
    {
        _entities = entities;
        _worldMap = worldMap;
    }

    [WebRoute("/api/v1/mod/foreman/ships", WebRouteStage.Sim, "GET",
        "Foreman: cargo ships (depot, job, status, where they are, round trip time, cargo on board, fuel), cargo " +
        "depots (ship, contract, fuel), and world map mines and oil rigs (product, rate per month, stock, reserve left). " +
        "Times are in game months, rates per month. A ship on a mine or oil rig only departs when it can fill its hold.")]
    private WebRouteResponse Ships(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        var response = new ShipsResponse
        {
            Ships = _entities.GetAllEntitiesOfType<CargoShipV2>().Select(DescribeShip).OrderBy(x => x.Id).ToList(),
            Depots = _entities.GetAllEntitiesOfType<CargoDepot>().Select(DescribeDepot).OrderBy(x => x.Id).ToList(),
            Mines = _worldMap.HasValue
                ? _worldMap.Value.Mines.AsEnumerable().Select(DescribeMine).OrderBy(x => x.Id).ToList()
                : new List<MineInfo>(),
        };
        return RouteJson.Response(response, timer);
    }

    private static ShipInfo DescribeShip(CargoShipV2 ship)
    {
        var info = new ShipInfo
        {
            Id = ship.Id.Value,
            Name = ship.Prototype.Strings.Name.TranslatedString,
            Title = ship.GetTitle(),
            Paused = ship.IsPaused,
            AtWorld = ship.IsAtWorld,
            Docked = ship.IsDocked,
            FuelSaver = ship.IsFuelReductionEnabled,
            RoundTripMonths = ship.JourneyDuration.HasValue ? Months(ship.JourneyDuration.Value) : (double?)null,
            Fuel = new FuelInfo
            {
                Product = ship.FuelProto?.Id.Value,
                Quantity = ship.FuelBuffer.Quantity.Value,
                Capacity = ship.FuelBuffer.Capacity.Value,
            },
        };
        if (ship.AssignedDepot.HasValue)
        {
            CargoDepot depot = ship.AssignedDepot.Value;
            info.DepotId = depot.Id.Value;
            info.Job = depot.ContractAssigned.HasValue ? "contract" : "worldCargo";
            info.Contract = depot.ContractAssigned.HasValue ? depot.ContractAssigned.Value.Id.Value : null;
        }
        else
        {
            info.Job = "none";
        }

        if (ship.JobProvider != null)
        {
            info.Status = ship.JobProvider.GetShipStatus(out StateForUi _).Value;
            if (ship.JobProvider is CargoShipAssignedToDockJobProviderBase dockJob)
            {
                info.Fuel.PerJourney = dockJob.FuelPerJourneyNeeded().Value;
            }
        }

        if (ship.IsAtWorld && s_worldTimerField != null && s_worldTimerField.GetValue(ship) is TickTimer timer)
        {
            info.WorldMonthsLeft = Months(timer.Ticks);
        }

        foreach (CargoShipModule module in ship.NonEmptyModules)
        {
            info.Cargo.Add(new CargoInfo
            {
                Product = module.StoredProduct.HasValue ? module.StoredProduct.Value.Id.Value : null,
                Quantity = module.Quantity.Value,
                Capacity = module.Capacity.Value,
            });
        }

        return info;
    }

    private static DepotInfo DescribeDepot(CargoDepot depot)
    {
        return new DepotInfo
        {
            Id = depot.Id.Value,
            Name = depot.Prototype.Strings.Name.TranslatedString,
            Title = depot.GetTitle(),
            Constructed = depot.IsConstructed,
            ShipId = depot.CargoShip.HasValue ? depot.CargoShip.Value.Id.Value : (int?)null,
            Contract = depot.ContractAssigned.HasValue ? depot.ContractAssigned.Value.Id.Value : null,
            Slots = depot.SlotCount,
            Modules = depot.Modules.AsEnumerable().Count(m => m.HasValue),
            Fuel = new FuelInfo
            {
                Product = depot.FuelBuffer.Product?.Id.Value,
                Quantity = depot.FuelBuffer.Quantity.Value,
                Capacity = depot.FuelBuffer.Capacity.Value,
            },
        };
    }

    private static MineInfo DescribeMine(WorldMapMine mine)
    {
        // One production run makes ProducedProductPerStep x step (plus mining bonus) every ProductionDuration.
        double perRun = mine.GetProducedWithBonus(mine.ProductionStep).Value.ToDouble();
        double runsPerMonth = (double)Duration.OneMonth.Ticks / mine.Prototype.ProductionDuration.Ticks;
        return new MineInfo
        {
            Id = mine.Id.Value,
            Name = mine.Prototype.Strings.Name.TranslatedString,
            Title = mine.GetTitle(),
            Product = mine.Product.Id.Value,
            Repaired = mine.IsRepaired,
            Paused = mine.IsPaused,
            State = mine.CurrentState.ToString(),
            Level = mine.Level,
            ProductionStep = mine.ProductionStep,
            MaxProductionSteps = mine.MaxProductionSteps,
            PerMonth = Math.Round(perRun * runsPerMonth, 2),
            PenaltyPercent = mine.GetProductionPenalty().ToIntPercentRounded(),
            Stock = mine.Buffer.Quantity.Value,
            StockCapacity = mine.Buffer.Capacity.Value,
            ReserveLeft = mine.QuantityAvailable.HasValue ? mine.QuantityAvailable.Value.Value : (int?)null,
            UnityPerMonth = Math.Round(mine.MaxMonthlyUnityConsumed.Value.ToDouble(), 2),
        };
    }

    private static double Months(Duration d) => Math.Round((double)d.Ticks / Duration.OneMonth.Ticks, 2);
}

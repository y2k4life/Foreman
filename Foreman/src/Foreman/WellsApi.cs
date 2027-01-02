using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Wells;
using Foreman.Application.Http;
using Foreman.Application.Machines;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core;
using Mafi.Core.Entities;
using Mafi.Core.Environment;
using Mafi.Core.Factory;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.WellPumps;
using Mafi.Core.PropertiesDb;
using Mafi.Core.Terrain;
using Mafi.Core.Terrain.Generation;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route for the underground reserves that well pumps draw from (groundwater, crude oil): each reserve's
/// amount and capacity, the pumps on it, and for groundwater how much rain puts back. Rain refills groundwater
/// every rainy day by 0.185% of capacity times the rain intensity (50% rain, 100% heavy rain); crude oil reserves
/// never refill. Amounts are in units, rates per game month (30 days = 1 minute at normal speed).
/// </summary>
internal sealed class WellsApi
{
    private const string GroundwaterId = "Product_Virtual_Groundwater";

    /// <summary>Days in one weather fortnight; the year has 24 of them.</summary>
    private const int FortnightDays = 15;

    private readonly IEntitiesManager _entities;
    private readonly Option<IVirtualResourceManager> _resources;
    private readonly Option<WeatherManager> _weather;
    private readonly Option<IPropertiesDb> _properties;

    public WellsApi(IEntitiesManager entities, Option<IVirtualResourceManager> resources, Option<WeatherManager> weather,
        Option<IPropertiesDb> properties)
    {
        _entities = entities;
        _resources = resources;
        _weather = weather;
        _properties = properties;
    }

    private static double Round(double v) => Math.Round(v, 2);

    [WebRoute("/api/v1/mod/foreman/wells", WebRouteStage.Sim, "GET",
        "Foreman: underground reserves under well pumps (groundwater, crude oil): amount, capacity and % full, the " +
        "pumps on each, and for groundwater the refill from rain now and over this year; plus the weather now, next, " +
        "this year's rain, and the pump speed when a groundwater reserve is empty (difficulty setting).")]
    private WebRouteResponse Wells(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        var response = new WellsResponse();
        Percent rainNow = Percent.Zero;
        Percent rainYear = Percent.Zero;
        if (_weather.HasValue)
        {
            WeatherManager w = _weather.Value;
            rainNow = w.RainIntensity;
            rainYear = w.GetSumOfRainyFortnights();
            response.Weather = new WeatherInfo
            {
                Current = w.CurrentWeather.Strings.Name.TranslatedString,
                Next = w.NextWeather.Strings.Name.TranslatedString,
                RainIntensity = rainNow.ToIntPercentRounded(),
                RainThisYear = rainYear.ToIntPercentRounded(),
            };
        }

        if (_properties.HasValue)
        {
            response.DepletedPumpSpeed = _properties.Value.GetProperty(IdsCore.PropertyIds.GroundWaterPumpSpeedWhenDepleted).Value
                .ToIntPercentRounded();
        }

        // Pumps on the same reserve share it: find each pump's reserve the same way the game does.
        var reserves = new List<(IVirtualTerrainResource resource, ReserveInfo info)>();
        foreach (WellPump pump in _entities.GetAllEntitiesOfType<WellPump>().OrderBy(p => p.Id.Value))
        {
            var pumpInfo = new PumpInfo
            {
                Id = pump.Id.Value,
                Building = pump.Prototype.Id.Value,
                Name = pump.Prototype.Strings.Name.TranslatedString,
                Title = pump.GetTitle(),
                Constructed = pump.IsConstructed,
                Paused = pump.IsPaused,
                MaxPerMonth = Round(MaxPerMonth(pump)),
            };
            ProductivityCounterHistory history = pump.ProductivityCounterHistory;
            if (history.FullMonthlyRecordsCount > 0)
            {
                ProductivityCounterHistory.Data month = history.MonthlyRecordsBuffer[history.MonthlyRecordsBufferIndex];
                if (month.Total > 0)
                {
                    // Of the time not paused (0.8.9: a paused tick counts in no state): its draw while it runs, which
                    // the reserve's draw sums over the pumps running now.
                    pumpInfo.WorkingLastMonth = Round(100.0 * month.CategoryA / month.Total);
                    pumpInfo.DrawPerMonth = Round(pumpInfo.MaxPerMonth * month.CategoryA / month.Total);
                }

                pumpInfo.PausedLastMonth = Round(MachineTime.PausedPercent(month.Total, MachineTime.TicksPerMonth));
            }

            IVirtualTerrainResource resource = _resources.HasValue
                ? _resources.Value.RetrieveResourcesAt(pump.Prototype.MinedProduct.Product, pump.Transform.Position.Tile2i).FirstOrDefault()
                : null;
            if (resource == null)
            {
                // No reserve found: report what the pump itself says.
                response.Reserves.Add(new ReserveInfo
                {
                    Product = pump.ProductToMine.Id.Value,
                    Quantity = pump.QuantityLeftToMine.Value,
                    Capacity = pump.CapacityOfMine.Value,
                    PercentFull = PercentOf(pump.QuantityLeftToMine.Value, pump.CapacityOfMine.Value),
                    Pumps = { pumpInfo },
                });
                continue;
            }

            int index = reserves.FindIndex(r => ReferenceEquals(r.resource, resource));
            if (index < 0)
            {
                bool groundwater = resource.Product.Id.Value == GroundwaterId;
                var info = new ReserveInfo
                {
                    Product = resource.Product.Product.Id.Value,
                    Name = resource.Product.Product.Strings.Name.TranslatedString,
                    Quantity = resource.Quantity.Value,
                    Capacity = resource.Capacity.Value,
                    PercentFull = PercentOf(resource.Quantity.Value, resource.Capacity.Value),
                    Emergency = Round(resource.EmergencyQuantity.Value.ToDouble()),
                    RefillsFromRain = groundwater,
                };
                if (groundwater)
                {
                    // GroundWaterManager uses ConfiguredCapacity for the refill.
                    info.RefillPerMonthNow = GroundWaterManager.GetDailyReplenishQuantity(resource.ConfiguredCapacity, rainNow).Value * 30;
                    info.RefillThisYear = GroundWaterManager.GetDailyReplenishQuantity(resource.ConfiguredCapacity, rainYear).Value * FortnightDays;
                }

                reserves.Add((resource, info));
                response.Reserves.Add(info);
                index = reserves.Count - 1;
            }

            reserves[index].info.Pumps.Add(pumpInfo);
        }

        foreach (ReserveInfo r in response.Reserves)
        {
            // Only running pumps draw: a paused one still reports last month.
            r.DrawPerMonth = Round(r.Pumps.Where(p => p.Constructed && !p.Paused).Sum(p => p.DrawPerMonth ?? 0));
        }

        return RouteJson.Response(response, timer);
    }

    /// <summary>What the pump makes per month at full speed: its recipes' output of the mined product.</summary>
    private static double MaxPerMonth(WellPump pump)
    {
        Mafi.Core.Products.ProductProto product = pump.Prototype.MinedProduct.Product;
        double best = 0;
        foreach (Mafi.Core.Factory.Machines.MachineRecipeBinding b in pump.Prototype.RecipeBindings)
        {
            double months = b.Duration.Months.ToDouble();
            if (months <= 0)
            {
                continue;
            }

            double perCycle = b.Recipe.AllOutputs.AsEnumerable().Where(o => o.Product == product).Sum(o => o.Quantity.Value) * b.Multiplier;
            best = Math.Max(best, perCycle / months);
        }

        return best;
    }

    private static int PercentOf(int quantity, int capacity) => capacity > 0 ? (int)Math.Round(100.0 * quantity / capacity) : 0;
}

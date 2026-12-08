using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Farms;
using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Farms;
using Mafi.Core.Entities;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route with every crop farm: what grows now, how far along it is, when it is harvested and roughly how
/// much it yields, water and fertility, the crop rotation, and harvested crops waiting to be picked up.
/// Times are in game months (30 days = 1 minute at normal speed).
/// </summary>
internal sealed class FarmsApi
{
    private readonly IEntitiesManager _entities;

    public FarmsApi(IEntitiesManager entities)
    {
        _entities = entities;
    }

    private static double Round(double v) => Math.Round(v, 2);

    [WebRoute("/api/v1/mod/foreman/farms", WebRouteStage.Sim, "GET",
        "Foreman: crop farms: state, current crop with growth %, months to harvest and harvest estimate, whether it " +
        "lacks water, soil water and water need per month, fertility and its target, water in the irrigation tank and fertilizer in the farm's tank, the crop rotation, average yield " +
        "per year and harvested crops waiting in the farm.")]
    private WebRouteResponse Farms(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        return RouteJson.Response(Build(), timer);
    }

    /// <summary>The route's answer as an object; <see cref="VitalsApi"/> reads it too.</summary>
    internal FarmsResponse Build() =>
        new FarmsResponse { Farms = _entities.GetAllEntitiesOfType<Farm>().Select(Describe).OrderBy(f => f.Id).ToList() };

    private static FarmInfo Describe(Farm f)
    {
        var info = new FarmInfo
        {
            Id = f.Id.Value,
            Building = f.Prototype.Id.Value,
            Name = f.Prototype.Strings.Name.TranslatedString,
            Title = f.GetTitle(),
            Constructed = f.IsConstructed,
            Paused = f.IsPaused,
            State = f.CurrentState.ToString(),
            Irrigating = f.IsIrrigating,
            SoilWater = f.SoilWaterBuffer.Quantity.Value,
            SoilWaterCapacity = f.SoilWaterBuffer.Capacity.Value,
            WaterNeedPerMonth = Round(f.AvgWaterNeedPerMonth.Value.ToDouble()),
            Fertility = f.Fertility.ToIntPercentRounded(),
            FertilityTarget = f.FertilityTargetValue.ToIntPercentRounded(),
            FertilityNeededPerDay = Round(f.FertilityNeededPerDay.ToDouble() * 100),
            IrrigationWater = f.ImportedWaterBuffer.Quantity.Value,
            IrrigationWaterCapacity = f.ImportedWaterBuffer.Capacity.Value,
            Fertilizer = f.StoredFertilizerCount.Value,
            FertilizerCapacity = f.StoredFertilizerCapacity.Value,
            Rotation = f.Schedule.AsEnumerable().Select(c => c.HasValue ? c.Value.Id.Value : null).ToList(),
            RotationIndex = f.ActiveScheduleIndex,
            RotationMonths = Round(f.TotalRotationDurationDays / 30.0),
            YieldPerYear = f.AvgYieldPerYear.AsEnumerable()
                .Where(p => !p.Product.IsPhantomProduct() && p.Quantity.IsPositive)
                .Select(p => new ProductAmount { Product = p.Product.Id.Value, Quantity = p.Quantity.Value }).ToList(),
            Waiting = f.OutputBuffers
                .Where(b => b.Quantity.IsPositive)
                .Select(b => new ProductAmount { Product = b.Product.Id.Value, Quantity = b.Quantity.Value, Capacity = b.Capacity.Value })
                .ToList(),
        };
        if (f.CurrentCrop.HasValue)
        {
            Crop crop = f.CurrentCrop.Value;
            info.Crop = new CropInfo
            {
                Crop = crop.Prototype.Id.Value,
                Name = crop.Prototype.Strings.Name.TranslatedString,
                Product = crop.Prototype.ProductProduced.Product.IsPhantomProduct() ? null : crop.Prototype.ProductProduced.Product.Id.Value,
                Started = crop.IsStarted,
                Growth = crop.GrowthPercent.ToIntPercentRounded(),
                MonthsToHarvest = Round(crop.DaysRemaining / 30.0),
                MonthsToGrow = Round(crop.Prototype.DaysToGrow / 30.0),
                HarvestEstimate = crop.GetHarvestEstimate().Value,
                MissingWater = crop.IsMissingWater,
                DaysMissingWater = crop.DaysMissingWater,
                WillDrySoon = crop.WillDrySoon,
            };
        }

        return info;
    }
}

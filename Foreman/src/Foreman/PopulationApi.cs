using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Population;
using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Population;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route with the population and the workforce: people, homeless, housing capacity, free or missing
/// workers, workers needed and assigned per building type, and per settlement its housing, food stock with monthly
/// consumption per food, and how well each need was met last month.
/// </summary>
internal sealed class PopulationApi
{
    private readonly Option<SettlementsManager> _settlements;
    private readonly Option<WorkersManager> _workers;
    private readonly Option<PopsHealthManager> _health;

    public PopulationApi(Option<SettlementsManager> settlements, Option<WorkersManager> workers, Option<PopsHealthManager> health)
    {
        _settlements = settlements;
        _workers = workers;
        _health = health;
    }

    // Percent keeps 100% as 100000.
    private static double Pct(Percent p) => Round(p.RawValue / 1000.0);

    private static double Round(double v) => Math.Round(v, 2);

    [WebRoute("/api/v1/mod/foreman/population", WebRouteStage.Sim, "GET",
        "Foreman: population and workforce: people, homeless, housing capacity and free housing, free or missing " +
        "workers, withheld workers, workers needed and assigned per building type; per settlement: housing modules, " +
        "months of food, starving, each food's monthly consumption and stock, and each need's % met last month.")]
    private WebRouteResponse Population(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        return RouteJson.Response(Build(), timer);
    }

    /// <summary>The route's answer as an object; <see cref="VitalsApi"/> reads it too.</summary>
    internal PopulationResponse Build()
    {
        var response = new PopulationResponse();
        if (_settlements.HasValue)
        {
            SettlementsManager sm = _settlements.Value;
            response.Population = sm.GetTotalPopulation();
            response.Homeless = sm.NumberOfHomeless;
            response.HousingCapacity = sm.TotalHousingCapacity;
            response.FreeHousing = sm.FreeHousingCapacity;
            response.PopulationChangeLastMonth = sm.LastPopulationDiff;
            response.StarvedLastMonth = sm.AmountStarvedToDeathLastMonth;
            response.Starving = sm.ArePeopleStarving;
            response.MonthsOfFood = sm.MonthsOfFood;
            response.Settlements = sm.Settlements.Select(Describe).OrderBy(s => s.Id).ToList();
        }

        if (_health.HasValue)
        {
            HealthStatistics stats = _health.Value.HealthStats;
            response.Health = new HealthInfo
            {
                LastMonth = Pct(stats.HealthLastMonth),
                ThisMonth = Pct(stats.HealthThisMonth),
                Disease = _health.Value.CurrentDisease.HasValue ? _health.Value.CurrentDisease.Value.Strings.Name.TranslatedString : null,
                DiseaseMonthsLeft = _health.Value.CurrentDisease.HasValue ? _health.Value.CurrentDiseaseMonthsLeft : (int?)null,
                Causes = stats.LastMonthRecords.AsEnumerable().Select(r => new HealthCause
                {
                    Category = r.Category.Id.Value,
                    Name = r.Category.Title.TranslatedString,
                    Change = Pct(r.Change),
                    Max = Pct(r.Max),
                }).OrderBy(c => c.Change).ToList(),
            };
        }

        if (_workers.HasValue)
        {
            WorkersManager wm = _workers.Value;
            response.FreeWorkers = wm.AmountOfFreeWorkers;
            response.FreeWorkersOrMissing = wm.AmountOfFreeWorkersOrMissing;
            response.WorkersWithheld = wm.NumberOfWorkersWithheld;
            response.StarvingWithheld = _settlements.HasValue ? _settlements.Value.NumberOfStarvingPopsWithheld : 0;
            // The game reuses one cache for this enumeration, so copy it out right away.
            response.WorkersByBuilding = wm.GetWorkersStatsPerProto()
                .Select(s => new WorkersInfo
                {
                    Building = s.Proto.Id.Value,
                    Name = s.Proto.Strings.Name.TranslatedString,
                    Count = s.EntitiesTotal,
                    Needed = s.WorkersNeeded,
                    Assigned = s.WorkersAssigned,
                })
                .OrderByDescending(w => w.Needed).ThenBy(w => w.Building)
                .ToList();
            response.WorkersNeeded = response.WorkersByBuilding.Sum(w => w.Needed);
            response.WorkersAssigned = response.WorkersByBuilding.Sum(w => w.Assigned);
        }

        return response;
    }

    private static SettlementInfo Describe(Settlement s)
    {
        var housing = s.HousingModules.ToList();
        return new SettlementInfo
        {
            Id = housing.Count > 0 ? housing.Min(h => h.Id.Value) : 0,
            Population = s.Population,
            HousingCapacity = s.TotalHousingCapacity,
            FreeHousing = s.FreeHousingCapacity,
            Starving = s.ArePeopleStarving,
            StarvedLastMonth = s.AmountStarvedToDeathLastMonth,
            MonthsOfFood = s.MonthsOfFood,
            Landfill = Round(s.LandfillInSettlement.Value.ToDouble()),
            LandfillLimit = s.LandfillLimitForCurrentPopulation.Value,
            WastePenalty = Pct(s.NominalHealthPenaltyFromWasteLastDay),
            Housing = housing.Select(h => new HousingInfo
            {
                Id = h.Id.Value,
                Building = h.Prototype.Id.Value,
                Name = h.Prototype.Strings.Name.TranslatedString,
                Population = h.Population,
                Capacity = h.Prototype.Capacity,
            }).OrderBy(h => h.Id).ToList(),
            Foods = s.FoodTypesMap.Values.Select(f => new FoodInfo
            {
                Product = f.Prototype.Product.Id.Value,
                Name = f.Prototype.Product.Strings.Name.TranslatedString,
                Category = f.Category.Prototype.Id.Value,
                PerMonth = Round(f.EstimatedMonthlyConsumption.Value.ToDouble()),
                Stored = f.SupplyLeft.Value,
                Capacity = f.Capacity.Value,
                Satisfied = f.WasSatisfiedLastUpdate,
            }).OrderBy(f => f.Category).ThenBy(f => f.Product).ToList(),
            Needs = s.AllNeeds.AsEnumerable().Where(n => n.ShouldBeShown || n.IsFoodNeed).Select(n => new NeedInfo
            {
                Need = n.Proto.Id.Value,
                Name = n.Proto.Strings.Name.TranslatedString,
                MetLastMonth = n.PercentSatisfiedLastMonth.ToIntPercentRounded(),
            }).ToList(),
        };
    }
}

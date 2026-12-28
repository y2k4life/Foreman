using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Alerts;
using Foreman.Application.Domain.Maintenance;
using Foreman.Application.Domain.Unity;
using Foreman.Application.Http;
using Foreman.Application.Vitals;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Entities;
using Mafi.Core.Entities.Static;
using Mafi.Core.Maintenance;
using Mafi.Core.Notifications;
using Mafi.Core.Population;
using Mafi.Core.Products;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only routes for base-wide resources the product stats don't cover: maintenance (needed against produced,
/// buffer, depots, biggest consumers), Unity (balance, cap, income and spending by category) and the game's active
/// notifications. Rates are per game month (1 month = 1 minute at normal speed).
/// </summary>
internal sealed class EconomyApi
{
    private readonly IEntitiesManager _entities;
    private readonly Option<MaintenanceManager> _maintenance;
    private readonly Option<UpointsManager> _unity;
    private readonly Option<NotificationsManager> _notifications;

    public EconomyApi(IEntitiesManager entities, Option<MaintenanceManager> maintenance, Option<UpointsManager> unity,
        Option<NotificationsManager> notifications)
    {
        _entities = entities;
        _maintenance = maintenance;
        _unity = unity;
        _notifications = notifications;
    }

    private static double Round(double v) => Math.Round(v, 2);

    // ConsumptionLastTick.Demand is already a monthly rate (the consumers sum to MonthlyNeededMaintenance).
    private static double PerMonth(PartialQuantity perMonth) =>
        Round(perMonth.Value.ToDouble());

    [WebRoute("/api/v1/mod/foreman/maintenance", WebRouteStage.Sim, "GET",
        "Foreman: maintenance per kind (Maintenance I, II...): stored, capacity, needed per month now and at most, " +
        "produced and consumed last month, the biggest consumers by building type, and every maintenance depot's output.")]
    private WebRouteResponse Maintenance(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        return RouteJson.Response(BuildMaintenance(), timer);
    }

    /// <summary>
    /// The built building of this maintenance kind that falls under 75% of its own points first if nothing refills
    /// them (<see cref="MaintenanceWear"/>), at its full monthly cost, and in how many game months.
    /// </summary>
    private (double? Months, string Building) Wear(ProductProto product)
    {
        double? least = null;
        string building = null;
        foreach (IMaintainedEntity entity in _entities.GetAllEntitiesOfType<IMaintainedEntity>())
        {
            if (entity is IStaticEntity { IsConstructed: false })
            {
                continue;
            }

            IEntityMaintenanceProvider maintenance = entity.Maintenance;
            if (maintenance.Costs.Product != product)
            {
                continue;
            }

            MaintenanceStatus status = maintenance.Status;
            double? months = MaintenanceWear.MonthsToWear(status.MaintenancePointsCurrent.Value.ToDouble(),
                status.MaintenancePointsMax.Value.ToDouble(), maintenance.Costs.MaintenancePerMonth.Value.ToDouble());
            if (months is double m && (least is null || m < least))
            {
                least = m;
                // The building's kind, never its custom title (player text).
                building = entity.Prototype.Strings.Name.TranslatedString;
            }
        }

        return (least is double l ? Round(l) : null, building);
    }

    /// <summary>The maintenance route's answer as an object; <see cref="VitalsApi"/> reads it too.</summary>
    internal MaintenanceResponse BuildMaintenance()
    {
        var response = new MaintenanceResponse();
        if (_maintenance.HasValue)
        {
            MaintenanceManager manager = _maintenance.Value;
            foreach (IMaintenanceBufferReadonly b in manager.MaintenanceBuffers)
            {
                if (!b.ShouldShowInUi)
                {
                    continue;
                }

                (double? monthsToWear, string wearsFirst) = Wear(b.Product);
                response.Kinds.Add(new MaintenanceKind
                {
                    MonthsToWear = monthsToWear,
                    WearsFirst = wearsFirst,
                    Product = b.Product.Id.Value,
                    Name = b.Product.Strings.Name.TranslatedString,
                    Stored = b.Quantity.Value,
                    Capacity = b.Capacity.Value,
                    NeededPerMonth = Round(b.MonthlyNeededMaintenance.Value.ToDouble()),
                    NeededMaxPerMonth = Round(b.MonthlyNeededMaintenanceMax.Value.ToDouble()),
                    ChangeLastMonth = Round(b.DeltaLastMonth.Value.ToDouble()),
                    ProducedLastMonth = b.ProducedTotalStats.LastMonth.Value,
                    ConsumedLastMonth = b.ConsumedTotalStats.LastMonth.Value,
                    Consumers = manager.GetConsumptionStatsPerProto(b.Product)
                        .Where(c => c.EntitiesTotal > 0)
                        .Select(c => new MaintenanceConsumer
                        {
                            Building = c.Proto.Id.Value,
                            Name = c.Proto.Strings.Name.TranslatedString,
                            Count = c.EntitiesTotal,
                            DemandPerMonth = PerMonth(c.LastTick.Demand),
                        })
                        .OrderByDescending(c => c.DemandPerMonth).Take(15).ToList(),
                });
            }
        }

        foreach (MaintenanceDepot depot in _entities.GetAllEntitiesOfType<MaintenanceDepot>())
        {
            response.Depots.Add(new MaintenanceDepotInfo
            {
                Id = depot.Id.Value,
                Building = depot.Prototype.Id.Value,
                Name = depot.Prototype.Strings.Name.TranslatedString,
                Title = depot.GetTitle(),
                Paused = depot.IsPaused,
                Boosted = depot.IsBoosted,
                State = depot.CurrentState.ToString(),
                PerMonthNow = Round(depot.GetCurrentMaintenanceProductionPerMonth().Value.ToDouble()),
            });
        }

        return response;
    }

    [WebRoute("/api/v1/mod/foreman/unity", WebRouteStage.Sim, "GET",
        "Foreman: Unity balance and cap, the change last month (actual and possible), and generated and consumed " +
        "last month by category (settlements, boosts, world mines, research...).")]
    private WebRouteResponse Unity(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        return RouteJson.Response(BuildUnity(), timer);
    }

    /// <summary>The Unity route's answer as an object; <see cref="VitalsApi"/> reads it too.</summary>
    internal UnityResponse BuildUnity()
    {
        var response = new UnityResponse();
        if (_unity.HasValue)
        {
            UpointsManager u = _unity.Value;
            response.Available = true;
            response.Stored = Round(u.Quantity.Upoints().Value.ToDouble());
            response.Cap = Round(u.TotalUnityCap.Value.ToDouble());
            response.ChangeLastMonth = Round(u.DiffForLastMonth.Value.ToDouble());
            response.PossibleChangeLastMonth = Round(u.PossibleDiffForLastMonth.Value.ToDouble());
            response.Generated = u.Stats.GeneratedStats
                .Select(kv => new UnityCategory
                {
                    Category = kv.Key.Id.Value,
                    Name = kv.Key.Strings.Name.TranslatedString,
                    LastMonth = Round(kv.Value.LastMonth.ToDouble()),
                })
                .Where(c => c.LastMonth != 0).OrderByDescending(c => c.LastMonth).ToList();
            response.Consumed = u.Stats.ConsumedStats
                .Select(kv => new UnityCategory
                {
                    Category = kv.Key.Id.Value,
                    Name = kv.Key.Strings.Name.TranslatedString,
                    LastMonth = Round(kv.Value.LastMonth.ToDouble()),
                })
                .Where(c => c.LastMonth != 0).OrderByDescending(c => c.LastMonth).ToList();
        }

        return response;
    }

    [WebRoute("/api/v1/mod/foreman/alerts", WebRouteStage.Sim, "GET",
        "Foreman: the game's active notifications (the alerts panel): message, kind, style (critical, warning, " +
        "success), and the building or vehicle they are about.")]
    private WebRouteResponse Alerts(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        var response = new AlertsResponse();
        if (_notifications.HasValue)
        {
            foreach (INotification n in _notifications.Value.FetchAllNotifications())
            {
                if (n.Proto.HideInNotificationPanel)
                {
                    continue;
                }

                var alert = new AlertInfo
                {
                    Kind = n.Proto.Id.Value,
                    Message = n.Message.Value,
                    Style = n.Proto.Style.ToString(),
                    Suppressed = n.IsSuppressed,
                };
                if (n.Object.HasValue)
                {
                    alert.About = n.Object.Value.GetTitle();
                    if (n.Object.Value is IEntity entity)
                    {
                        alert.EntityId = entity.Id.Value;
                        alert.Building = entity.Prototype.Id.Value;
                    }
                }

                response.Alerts.Add(alert);
            }

            response.Alerts = response.Alerts
                .OrderBy(a => a.Style == "Critical" ? 0 : a.Style == "Warning" ? 1 : 2).ThenBy(a => a.Kind).ToList();
        }

        return RouteJson.Response(response, timer);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain;
using Foreman.Application.Domain.Buildings;
using Foreman.Application.Http;
using Foreman.Application.Records;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Collections.ReadonlyCollections;
using Mafi.Core.Entities;
using Mafi.Core.Entities.Static;
using Mafi.Core.Factory;
using Mafi.Core.Factory.Machines;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only routes added to the game's own web API (console: <c>web_api_start</c>, port 3073).
/// Handlers run in <see cref="WebRouteStage.Sim"/>, on the simulation thread, so reading entities is safe.
/// The game already serves product stats, sources and history under /api/v1/products; this adds the buildings.
/// </summary>
internal sealed class LiveApi
{
    private readonly IEntitiesManager _entities;

    public LiveApi(IEntitiesManager entities)
    {
        _entities = entities;
    }

    [WebRoute("/api/v1/mod/foreman/buildings", WebRouteStage.Sim, "GET",
        "Foreman: built machines grouped by building and assigned recipes, with counts, states and the last full " +
        "month's productivity (working, missing input, full output, cannot work, in %). 'detail=true' lists every " +
        "machine. Other buildings (storage, housing, farms, depots...) are counted by prototype.")]
    private WebRouteResponse Buildings(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray.Create("detail"), out WebRouteResponse error))
        {
            return error;
        }

        bool detail = request.TryGetQuery("detail", out string d) && d == "true";

        var machines = new List<MachineInfo>();
        foreach (Machine m in _entities.GetAllEntitiesOfType<Machine>())
        {
            machines.Add(Describe(m));
        }

        var groups = machines
            .GroupBy(x => x.Building + "|" + string.Join(",", x.Recipes))
            .Select(g => new MachineGroup
            {
                Building = g.First().Building,
                Name = g.First().Name,
                Recipes = g.First().Recipes,
                Count = g.Count(),
                Constructed = g.Count(x => x.Constructed),
                Paused = g.Count(x => x.Paused),
                States = g.GroupBy(x => x.State).ToDictionary(s => s.Key, s => s.Count()),
                LastMonth = Average(g.Select(x => x.LastMonth)),
                LastYear = Average(g.Select(x => x.LastYear)),
            })
            .OrderBy(x => x.Building).ToList();

        // Everything else that is built, counted by prototype.
        var others = _entities.Entities.AsEnumerable()
            .OfType<IStaticEntity>()
            .Where(e => !(e is Machine))
            .GroupBy(e => e.Prototype.Id.Value)
            .Select(g => new OtherGroup
            {
                Building = g.Key,
                Name = g.First().Prototype.Strings.Name.TranslatedString,
                Count = g.Count(),
                Constructed = g.Count(e => e.IsConstructed),
                Paused = g.Count(e => e.IsPaused),
            })
            .OrderBy(x => x.Building).ToList();

        var response = new BuildingsResponse
        {
            Note = "productivity values are % of ticks; lastMonth is the last full month, lastYear the last 12 months",
            Machines = groups,
            Others = others,
            Detail = detail ? machines : null,
        };
        return RouteJson.Response(response, timer);
    }

    private static MachineInfo Describe(Machine m)
    {
        ProductivityCounterHistory history = m.ProductivityCounterHistory;
        Productivity? lastMonth = null;
        if (history.FullMonthlyRecordsCount > 0)
        {
            lastMonth = history.MonthlyRecordsBuffer[history.MonthlyRecordsBufferIndex].ToProductivity();
        }

        return new MachineInfo
        {
            Id = m.Id.Value,
            Building = m.Prototype.Id.Value,
            Name = m.Prototype.Strings.Name.TranslatedString,
            Recipes = m.RecipesAssigned.AsEnumerable().Select(r => r.Id.Value).OrderBy(x => x).ToList(),
            Constructed = m.IsConstructed,
            Paused = m.IsPaused,
            State = m.CurrentState.ToString(),
            LastMonth = lastMonth,
            LastYear = history.FullMonthlyRecordsCount > 0 ? history.YearlyRolling.ToProductivity() : null,
            Months = Records(history.MonthlyRecordsBuffer, history.MonthlyRecordsBufferIndex, history.FullMonthlyRecordsCount),
            Years = Records(history.YearlyRecordsBuffer, history.YearlyRecordsBufferIndex, history.FullYearlyRecordsCount),
        };
    }

    /// <summary>The full records of one of the game's history buffers, oldest first; null when there are none yet.</summary>
    private static List<Productivity>? Records(ReadOnlyArray<ProductivityCounterHistory.Data> buffer, int newestIndex, int fullCount)
    {
        if (fullCount == 0)
        {
            return null;
        }

        var records = new Productivity[buffer.Length];
        for (int i = 0; i < buffer.Length; i++)
        {
            // A month with no ticks recorded (not built yet) is all zeros, never a null in the list.
            records[i] = buffer[i].ToProductivity() ?? new Productivity();
        }

        return RingRecords.OldestFirst(records, newestIndex, fullCount);
    }

    private static Productivity? Average(IEnumerable<Productivity?> values)
    {
        var list = values.Where(v => v != null).Select(v => v!).ToList();
        if (list.Count == 0)
        {
            return null;
        }

        return new Productivity
        {
            Working = Round(list.Average(x => x.Working)),
            MissingInput = Round(list.Average(x => x.MissingInput)),
            FullOutput = Round(list.Average(x => x.FullOutput)),
            CannotWork = Round(list.Average(x => x.CannotWork)),
        };
    }

    private static double Round(double v) => Math.Round(v, 1);
}

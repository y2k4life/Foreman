using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Research;
using Foreman.Application.Http;
using Foreman.Application.Machines;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.ResearchLab;
using Mafi.Core.Entities;
using Mafi.Core.Factory;
using Mafi.Core.Research;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route for research: what is being researched with its progress, the queue, every research lab with its
/// speed and state, and every research node with its state, steps done and cost, parents and the lab it needs.
/// Steps are the game's research units; a lab's speed is in steps per game month (one minute at normal speed).
/// </summary>
internal sealed class ResearchApi
{
    private readonly IEntitiesManager _entities;
    private readonly Option<ResearchManager> _research;

    public ResearchApi(IEntitiesManager entities, Option<ResearchManager> research)
    {
        _entities = entities;
        _research = research;
    }

    private static double Round(double v) => Math.Round(v, 2);

    private static double Pct(Percent p) => Round(p.RawValue / 1000.0);

    [WebRoute("/api/v1/mod/foreman/research", WebRouteStage.Sim, "GET",
        "Foreman: research. The node being researched (steps done, cost, %), the queue, each research lab (tier, " +
        "state, steps per month at full speed, last month's working %), the steps per month all labs make at full " +
        "speed, and every node: state (NotResearched, InProgress, Researched), steps done, cost, parents, lab needed, " +
        "whether it can be queued now. 'nodes=false' leaves the node list out.")]
    private WebRouteResponse Research(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray.Create("nodes"), out WebRouteResponse error))
        {
            return error;
        }

        bool withNodes = !(request.TryGetQuery("nodes", out string n) && n == "false");
        var response = new ResearchResponse();
        if (_research.HasValue)
        {
            ResearchManager rm = _research.Value;
            response.Available = true;
            response.HasActiveLab = rm.HasActiveLab;
            response.Current = rm.CurrentResearch.HasValue ? Describe(rm.CurrentResearch.Value) : null;
            response.Queue = rm.ResearchQueue.AsEnumerable().Select(Describe).ToList();
            // A save keeps nodes the game no longer offers (Storage, Deconstruction efficiency, ...) so old saves
            // load; the research window hides them with IsNotAvailable(), and so does this route.
            List<ResearchNode> shown = rm.AllNodes.AsEnumerable().Where(x => !x.IsNotAvailable()).ToList();
            response.ResearchedCount = rm.ResearchedNodes.AsEnumerable().Count(x => !x.IsNotAvailable());
            response.NodeCount = shown.Count;
            if (withNodes)
            {
                var shownIds = new HashSet<string>(shown.Select(x => x.Proto.Id.Value), StringComparer.Ordinal);
                response.Nodes = shown.Select(Describe).OrderBy(x => x.Id).ToList();
                foreach (ResearchNodeInfo info in response.Nodes)
                {
                    info.Parents.RemoveAll(parent => !shownIds.Contains(parent));
                }
            }
        }

        foreach (ResearchLab lab in _entities.GetAllEntitiesOfType<ResearchLab>().OrderBy(l => l.Id.Value))
        {
            ProductivityCounterHistory history = lab.ProductivityCounterHistory;
            LabTime? lastMonth = null;
            if (history.FullMonthlyRecordsCount > 0)
            {
                lastMonth = ToLabTime(history.MonthlyRecordsBuffer[history.MonthlyRecordsBufferIndex]);
            }

            double perMonth = lab.Prototype.SciencePerMinute.ToDouble() * lab.EfficiencyMultiplier.Value.RawValue / 100000.0;
            response.Labs.Add(new LabInfo
            {
                Id = lab.Id.Value,
                Building = lab.Prototype.Id.Value,
                Name = lab.Prototype.Strings.Name.TranslatedString,
                Title = lab is IObjectWithCustomTitle t && t.CustomTitle.HasValue && !string.IsNullOrWhiteSpace(t.CustomTitle.Value)
                    ? t.CustomTitle.Value : null,
                Tier = lab.Prototype.TierIndex,
                Constructed = lab.IsConstructed,
                Paused = lab.IsPaused,
                State = lab.CurrentState.ToString(),
                Researching = lab.CurrentResearch.HasValue ? lab.CurrentResearch.Value.Id.Value : null,
                StepsPerMonth = Round(perMonth),
                EfficiencyPct = Pct(lab.EfficiencyMultiplier.Value),
                LastMonth = lastMonth,
            });
        }

        response.StepsPerMonthAtFullSpeed = Round(response.Labs.Where(l => l.Constructed && !l.Paused).Sum(l => l.StepsPerMonth));
        response.StepsPerMonthLastMonth = Round(response.Labs.Where(l => l.LastMonth != null)
            .Sum(l => l.StepsPerMonth * MachineTime.ShareOfPeriod(l.LastMonth!.Working, l.LastMonth.Paused)));
        return RouteJson.Response(response, timer);
    }

    private static ResearchNodeInfo Describe(ResearchNode node) => new ResearchNodeInfo
    {
        Id = node.Proto.Id.Value,
        Name = node.Proto.Strings.Name.TranslatedString,
        State = node.State.ToString(),
        StepsDone = node.StepsDone,
        Cost = node.ScienceCost,
        ProgressPct = Pct(node.ProgressInPerc),
        TimesResearched = node.TimesResearched,
        MaxResearchCount = node.Proto.MaxResearchCount,
        Parents = node.Parents.AsEnumerable().Select(p => p.Proto.Id.Value).ToList(),
        Lab = node.LabRequired.HasValue ? node.LabRequired.Value.Id.Value : null,
        LabTier = node.LabRequired.HasValue ? node.LabRequired.Value.TierIndex : (int?)null,
        CanBeEnqueued = node.CanBeEnqueued,
        InQueue = node.IndexInQueue >= 0 ? node.IndexInQueue : (int?)null,
        LockedByCondition = node.IsLockedByCondition,
    };

    /// <summary>Research lab time in %: its labels are working, missing input, idle, cannot work.</summary>
    private static LabTime ToLabTime(ProductivityCounterHistory.Data data)
    {
        double total = data.Total;
        return new LabTime
        {
            Working = total > 0 ? Round(100 * data.CategoryA / total) : 0,
            MissingInput = total > 0 ? Round(100 * data.CategoryB / total) : 0,
            Idle = total > 0 ? Round(100 * data.CategoryC / total) : 0,
            CannotWork = total > 0 ? Round(100 * data.CategoryD / total) : 0,
            Paused = Round(MachineTime.PausedPercent(data.Total, MachineTime.TicksPerMonth)),
        };
    }
}

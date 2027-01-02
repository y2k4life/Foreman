using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Recipes;
using Foreman.Advisor.Extensions;
using Foreman.Application.Domain.Research;
using Foreman.Application.Machines;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Research progress from the Foreman research route: what is being researched, the queue, the labs and their
/// speed, and for a target (research node, building or recipe) the research still missing with its cost and the time
/// at the labs' speed. <see cref="SummaryLine"/> is the short version for check_base.
/// </summary>
[McpServerToolType]
public static class ResearchTools
{
    private static readonly LiveClient s_client = new LiveClient();

    [McpServerTool(Name = "live_research"), Description(
        "Research in the running game: the node being researched with steps done of its cost, the queue, each research " +
        "lab (tier, state, steps per month, last month's working %) and the steps per month all labs make. With 'target' " +
        "(a research node ID or name, a building ID or a recipe ID) it lists the research still missing to unlock it, " +
        "in order, with each node's remaining steps, the lab it needs, and the time at your labs' speed. Times are game " +
        "minutes at normal speed. Needs the Foreman mod with the research route.")]
    public static async Task<string> LiveResearch(DataStore store,
        [Description("Optional: research node (e.g. 'ResearchPowerGeneration4' or 'Power generation IV'), building or recipe ID")] string? target = null)
    {
        ResearchResponse research;
        try
        {
            research = await s_client.GetAsync<ResearchResponse>("/api/v1/mod/foreman/research");
        }
        catch (LiveException ex)
        {
            return "The research route is not available: rebuild and enable the Foreman mod (it needs /api/v1/mod/foreman/research), "
                + $"then restart the game. ({ex.Message})";
        }

        (GameData? data, string? noData) = await store.TryGetAsync();
        if (data == null)
        {
            return noData!;
        }

        var nodes = (research.Nodes ?? []).ToDictionary(node => node.Id, StringComparer.OrdinalIgnoreCase);
        // Plan with last month's real speed when the labs ran, else with full speed.
        double speed = Speed(research);

        var text = new StringBuilder();
        text.AppendLine(SummaryLine(research));
        text.AppendLine($"Labs make {Fmt(research.StepsPerMonthAtFullSpeed)} steps/month at full speed; {Fmt(research.StepsPerMonthLastMonth)} last month. "
            + $"Times below use {Fmt(speed)} steps/month.");
        if (research.Queue.Count > 0)
        {
            text.AppendLine("QUEUE:");
            double total = research.Current is { } current ? Remaining(current) : 0;
            foreach (ResearchNodeInfo queued in research.Queue)
            {
                total += Remaining(queued);
                text.AppendLine($"  {queued.Name} ({queued.Id}): {Fmt(Remaining(queued))} steps left; done by {Minutes(total, speed)}");
            }
        }

        foreach (LabInfo lab in research.Labs)
        {
            string line = $"LAB {lab.Name} ({lab.Id}): {lab.State}" + (lab.Paused ? " PAUSED" : "") + $", {Fmt(lab.StepsPerMonth)} steps/month";
            if (lab.LastMonth is { PausedThroughout: true })
            {
                line += "; paused all last month";
            }
            else if (lab.LastMonth is { } month)
            {
                line += $"; last month working {Fmt(month.Working)}%, missing input {Fmt(month.MissingInput)}%, "
                    + $"idle {Fmt(month.Idle)}%, cannot work {Fmt(month.CannotWork)}%"
                    + (month.Paused > 0 ? $" of the time not paused ({MachineTimeExtensions.PausedNote(month.Paused)})" : "");
            }

            text.AppendLine(line);
        }

        if (!string.IsNullOrWhiteSpace(target))
        {
            int labTier = research.Labs.Select(lab => lab.Tier).DefaultIfEmpty(-1).Max();
            text.AppendLine();
            text.Append(PathTo(data, nodes, target.Trim(), speed, labTier));
        }
        else
        {
            var ready = nodes.Values
                .Where(node => !IsDone(node) && node.State != "InProgress" && !node.LockedByCondition
                    && node.Parents.All(parent => nodes.TryGetValue(parent, out ResearchNodeInfo? parentNode) && IsDone(parentNode)))
                .OrderBy(Remaining)
                .ToList();
            if (ready.Count > 0)
            {
                text.AppendLine($"READY TO RESEARCH ({ready.Count}, cheapest first): "
                    + string.Join("; ", ready.Take(15).Select(node => $"{node.Name} {Fmt(Remaining(node))}")));
            }
        }

        return text.ToString();
    }

    /// <summary>One line: research done, what is being researched and when it finishes.</summary>
    internal static string SummaryLine(ResearchResponse research)
    {
        string line = $"RESEARCH: {research.ResearchedCount} of {research.NodeCount} done";
        if (research.Current is { } current)
        {
            line += $"; researching {current.Name} {Fmt(current.ProgressPct)}% ({Fmt(Remaining(current))} steps left, "
                + $"{Minutes(Remaining(current), Speed(research))})";
        }
        else
        {
            line += "; NOTHING being researched";
        }

        if (!research.HasActiveLab)
        {
            line += " - no lab working";
        }

        return line;
    }

    private static bool IsDone(ResearchNodeInfo node) => node.State == "Researched";

    private static long Remaining(ResearchNodeInfo node) => Math.Max(0, node.Cost - node.StepsDone);

    /// <summary>
    /// The labs running now, each at last month's working share of the time it was not paused (full speed before its
    /// first month or after a month paused throughout); a lab paused now adds nothing.
    /// </summary>
    internal static double Speed(ResearchResponse research)
    {
        double speed = research.Labs.Where(lab => lab.Constructed && !lab.Paused)
            .Sum(lab => lab.StepsPerMonth * (lab.LastMonth is { PausedThroughout: false } month ? month.Working / 100 : 1));
        return speed > 0 ? speed : research.StepsPerMonthAtFullSpeed;
    }

    private static string Minutes(double steps, double perMonth) => perMonth > 0 ? $"~{Fmt(steps / perMonth)} min" : "no lab working";

    private static string PathTo(GameData data, Dictionary<string, ResearchNodeInfo> nodes, string target, double speed, int labTier)
    {
        // A research node by ID (with or without the Research prefix) or name; else the node that unlocks a building/recipe.
        ResearchNodeInfo? goal = nodes.GetValueOrDefault(target) ?? nodes.GetValueOrDefault("Research" + target)
            ?? nodes.Values.FirstOrDefault(node => node.Name.Equals(target, StringComparison.OrdinalIgnoreCase));
        string about = target;
        if (goal == null)
        {
            string id = data.FindBuilding(target)?.Id ?? target;
            ResearchNode? unlocker = data.Research.Values.FirstOrDefault(research => research.Unlocks.Contains(id, StringComparer.OrdinalIgnoreCase));
            if (unlocker != null)
            {
                goal = nodes.GetValueOrDefault(unlocker.Id);
                about = $"{id} (unlocked by {unlocker.Name})";
            }
        }

        if (goal == null)
        {
            return $"No research found for '{target}': give a research node ID or name, a building ID or a recipe ID.\n";
        }

        // Every node still missing, parents before children.
        var missing = new List<ResearchNodeInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Visit(goal);
        if (missing.Count == 0)
        {
            return $"TARGET {about}: already researched.\n";
        }

        var text = new StringBuilder();
        long total = missing.Sum(Remaining);
        text.AppendLine($"TARGET {about}: {missing.Count} research left, {Fmt(total)} steps, {Minutes(total, speed)} at your labs' speed:");
        double running = 0;
        foreach (ResearchNodeInfo node in missing)
        {
            running += Remaining(node);
            string lab = node.LabTier is int tier && tier > labTier ? $" - NEEDS a better lab ({node.Lab})" : "";
            string state = node.State == "InProgress" ? $" (in progress, {Fmt(node.ProgressPct)}%)"
                : node.InQueue is int place ? $" (queued #{place + 1})"
                : "";
            text.AppendLine($"  {node.Name} ({node.Id}): {Fmt(Remaining(node))} of {Fmt(node.Cost)} steps{state}; total {Minutes(running, speed)}{lab}"
                + (node.LockedByCondition ? " - locked by a condition (e.g. a goal or item)" : ""));
        }

        return text.ToString();

        void Visit(ResearchNodeInfo node)
        {
            if (!seen.Add(node.Id) || IsDone(node))
            {
                return;
            }

            foreach (string parent in node.Parents)
            {
                if (nodes.TryGetValue(parent, out ResearchNodeInfo? parentNode))
                {
                    Visit(parentNode);
                }
            }

            missing.Add(node);
        }
    }
}

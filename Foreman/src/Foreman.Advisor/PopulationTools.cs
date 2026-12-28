using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Population;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Population, housing and workers from the Foreman population route: people against housing, free or missing
/// workers, who needs workers, and per settlement its food stock and needs. <see cref="SummaryLine"/> is the short
/// version for check_base.
/// </summary>
[McpServerToolType]
public static class PopulationTools
{
    private static readonly LiveClient s_client = new LiveClient();

    [McpServerTool(Name = "live_population"), Description(
        "Population and workforce of the running game: people, homeless, housing capacity and free housing, free or " +
        "missing workers, workers needed and assigned in total and by building type (vehicles included), and per " +
        "settlement its housing, months of food, each food's consumption per minute and stock, and each need's % met " +
        "last month. Use it for 'do I have enough people / housing / food for what I am building'. Needs the " +
        "Foreman mod with the population route.")]
    public static async Task<string> LivePopulation(
        [Description("How many building types to list by workers needed (default 15)")] int top = 15)
    {
        PopulationResponse population;
        try
        {
            population = await s_client.GetAsync<PopulationResponse>("/api/v1/mod/foreman/population");
        }
        catch (LiveException ex)
        {
            return "The population route is not available: rebuild and enable the Foreman mod (it needs /api/v1/mod/foreman/population), "
                + $"then restart the game. ({ex.Message})";
        }

        var text = new StringBuilder();
        text.AppendLine(SummaryLine(population));
        text.AppendLine($"Workers needed {population.WorkersNeeded}, assigned {population.WorkersAssigned}"
            + (population.StarvingWithheld > 0 ? $", held back by starvation {population.StarvingWithheld}" : "")
            + (population.WorkersWithheld > 0 ? $", held back by the Quarantine edict {population.WorkersWithheld}" : "")
            + ". Paused buildings need none.");

        if (population.Health is { } health)
        {
            text.AppendLine($"HEALTH: {Fmt(health.LastMonth)}% last month (this month so far {Fmt(health.ThisMonth)}%)"
                + (!string.IsNullOrEmpty(health.Disease) ? $"; disease: {health.Disease}, {health.DiseaseMonthsLeft ?? 0} months left" : ""));
            foreach (HealthCause cause in health.Causes)
            {
                text.AppendLine($"  {(cause.Change >= 0 ? "+" : "")}{Fmt(cause.Change)}% {cause.Name}"
                    + (cause.Change > 0 && cause.Max > cause.Change ? $" (could give up to +{Fmt(cause.Max)}%)" : ""));
            }
        }

        List<WorkersInfo> byBuilding = population.WorkersByBuilding ?? [];
        if (byBuilding.Count > 0)
        {
            text.AppendLine($"WORKERS BY BUILDING (top {Math.Min(top, byBuilding.Count)} of {byBuilding.Count}, by workers needed):");
            foreach (WorkersInfo workers in byBuilding.Take(top))
            {
                text.AppendLine($"  {workers.Name} x{workers.Count}: needs {workers.Needed}, has {workers.Assigned}"
                    + (workers.Assigned < workers.Needed ? $" - SHORT {workers.Needed - workers.Assigned}" : ""));
            }
        }

        foreach (SettlementInfo settlement in population.Settlements ?? [])
        {
            AppendSettlement(text, settlement);
        }

        return text.ToString();
    }

    /// <summary>One line: people against housing, and free or missing workers.</summary>
    internal static string SummaryLine(PopulationResponse population)
    {
        int free = population.FreeWorkersOrMissing;
        int change = population.PopulationChangeLastMonth;
        return $"POPULATION: {population.Population} people, housing {population.HousingCapacity} ({population.FreeHousing} free)"
            + (population.Homeless > 0 ? $", {population.Homeless} HOMELESS" : "")
            + (change != 0 ? $", {(change > 0 ? "+" : "")}{change} last month" : "")
            + (free >= 0 ? $"; {free} free workers" : $"; MISSING {-free} workers")
            + $"; {population.MonthsOfFood} months of food"
            + (population.Health is { } health ? $"; health {Fmt(health.LastMonth)}%" : "")
            + (population.Starving ? " - PEOPLE STARVING" : "");
    }

    private static void AppendSettlement(StringBuilder text, SettlementInfo settlement)
    {
        text.AppendLine($"SETTLEMENT (housing {settlement.Id}): {settlement.Population} of {settlement.HousingCapacity} people, "
            + $"{settlement.FreeHousing} free, {settlement.MonthsOfFood} months of food"
            + (settlement.Starving ? $" - STARVING ({settlement.StarvedLastMonth} died last month)" : ""));
        if (settlement.LandfillLimit > 0)
        {
            text.AppendLine($"  waste in the settlement: {Fmt(settlement.Landfill)} of {settlement.LandfillLimit} allowed"
                + (settlement.WastePenalty > 0
                    ? $" - OVER: costs {Fmt(settlement.WastePenalty)}% health; collect it (settlement waste module + trucks to a dump)"
                    : ""));
        }

        if (settlement.Housing.Count > 0)
        {
            text.AppendLine("  housing: " + string.Join(", ", settlement.Housing
                .GroupBy(house => house.Name)
                .Select(group => $"{group.Count()} x {group.Key} ({group.Sum(house => house.Population)}/{group.Sum(house => house.Capacity)})")));
        }

        foreach (FoodInfo food in settlement.Foods.Where(food => food.PerMonth > 0 || food.Stored > 0))
        {
            text.AppendLine($"  food {food.Name}: eats {Fmt(food.PerMonth)}/min, {food.Stored}/{food.Capacity} in the markets"
                + (food.PerMonth > 0 ? $" (~{Fmt(food.Stored / food.PerMonth)} min)" : "")
                + (food.Satisfied ? "" : " - NOT MET"));
        }

        if (settlement.Needs.Count > 0)
        {
            text.AppendLine("  needs met last month: " + string.Join(", ", settlement.Needs.Select(need => $"{need.Name} {need.MetLastMonth}%")));
        }
    }
}

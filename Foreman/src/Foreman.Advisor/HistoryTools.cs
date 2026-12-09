using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.History;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// The death-spiral numbers over time from the Foreman history route (the game's own statistics): power, maintenance
/// per tier, Unity, health, people and needs, with the gaps that matter: months where use was above supply,
/// capacity headroom, and workers needed against population.
/// </summary>
[McpServerToolType]
public static class HistoryTools
{
    private static readonly LiveClient s_client = new LiveClient();

    [McpServerTool(Name = "live_history"), Description(
        "The death-spiral numbers over time, from the statistics the game records (back to the start of the save): " +
        "electricity generated, used and capacity; maintenance produced, used and stock per tier; Unity generated and " +
        "spent; health generated and lost; population, housing, workers needed, born and lost; each need's % met. " +
        "Per group it lists the values oldest first and the gaps: periods where use was above supply, the lowest " +
        "power headroom, workers needed against population. Use it for 'is it getting worse', 'since when' and to " +
        "back a vitals verdict with the trend. With months or years, each series also says where it goes in the next " +
        "periods if its trend keeps going ('at this rate'; none when too recent or a single delivery). Needs the Foreman " +
        "mod with the history route.")]
    public static async Task<string> LiveHistory(
        [Description("days, months (default) or years")] string range = "months",
        [Description("How many periods, newest last (default 12; months and days up to 120, years up to 100)")] int count = 12,
        [Description("Only one group: power, maintenance, unity, health, people or needs (default all)")] string? group = null,
        [Description("Periods to forecast for months and years (default 6, up to 24; 0 for none; days never)")] int forecast = 6)
    {
        HistoryResponse history;
        try
        {
            int ahead = range == "days" ? 0 : Math.Max(0, Math.Min(24, forecast));
            history = await s_client.GetAsync<HistoryResponse>(
                $"/api/v1/mod/foreman/history?range={Uri.EscapeDataString(range)}&count={Math.Max(1, count)}" + (ahead > 0 ? $"&forecast={ahead}" : ""));
        }
        catch (LiveException ex)
        {
            return "The history route is not available: rebuild and enable the Foreman mod (it needs /api/v1/mod/foreman/history), "
                + $"then restart the game. ({ex.Message})";
        }

        string period = range switch { "days" => "day", "years" => "year", _ => "month" };
        var text = new StringBuilder();
        text.AppendLine($"HISTORY by {period}, oldest first, newest = the last full {period} before "
            + $"year {history.Now.Year} month {history.Now.Month} day {history.Now.Day}.");

        foreach (var groupSeries in history.Series.GroupBy(s => s.Group)
            .Where(g => group == null || g.Key.Equals(group, StringComparison.OrdinalIgnoreCase)))
        {
            text.AppendLine();
            text.AppendLine(groupSeries.Key.ToUpperInvariant() + ":");
            foreach (HistorySeries series in groupSeries)
            {
                text.AppendLine(Line(series));
                if (series.Forecast is { Count: > 0 } next)
                {
                    text.AppendLine($"    at this rate: {string.Join(" ", next.Select(Fmt))} (next {next.Count} {period}s), {Fmt(next[^1])} in {next.Count} {period}s");
                }
            }

            foreach (string gap in Gaps(groupSeries.Key, groupSeries.ToList(), period))
            {
                text.AppendLine("  -> " + gap);
            }
        }

        return text.ToString();
    }

    private static string Line(HistorySeries series)
    {
        if (series.Values.Count == 0)
        {
            return $"  {series.Name} ({series.Unit}): no data for this range";
        }

        var values = series.Values;
        return $"  {series.Name} ({series.Unit}): {string.Join(" ", values.Select(Fmt))}  "
            + $"[now {Fmt(values[^1])}, low {Fmt(values.Min())}, high {Fmt(values.Max())}]";
    }

    /// <summary>The comparisons that matter for each group, aligned at the newest period.</summary>
    private static IEnumerable<string> Gaps(string group, List<HistorySeries> series, string period)
    {
        HistorySeries? Find(string id) => series.FirstOrDefault(s => s.Id == id);
        switch (group)
        {
            case "power":
                if (Find("power.capacity") is { } capacity && Find("power.consumed") is { } used)
                {
                    var headroom = Pair(capacity.Values, used.Values, (c, u) => c - u);
                    if (headroom.Count > 0)
                    {
                        int lowest = headroom.IndexOf(headroom.Min());
                        yield return $"headroom (capacity - used): lowest {Fmt(headroom[lowest])} kW, {headroom.Count - 1 - lowest} {period}(s) ago; now {Fmt(headroom[^1])} kW";
                    }
                }

                break;
            case "maintenance":
                foreach (var tier in series.GroupBy(s => s.Subject))
                {
                    if (tier.FirstOrDefault(s => s.Id.EndsWith(".produced")) is { } made
                        && tier.FirstOrDefault(s => s.Id.EndsWith(".consumed")) is { } usedTier)
                    {
                        yield return Balance(made.Name.Replace(" produced", ""), made.Values, usedTier.Values, period);
                    }
                }

                break;
            case "unity":
            case "health":
                if (series.FirstOrDefault(s => s.Id.EndsWith(".generated")) is { } gained
                    && series.FirstOrDefault(s => s.Id.EndsWith(".consumed")) is { } spent)
                {
                    yield return Balance(group == "unity" ? "Unity" : "Health", gained.Values, spent.Values, period);
                }

                break;
            case "people":
                if (Find("people.population") is { } people && Find("people.workersNeeded") is { } needed)
                {
                    var spare = Pair(people.Values, needed.Values, (p, n) => p - n);
                    int short_ = spare.Count(v => v < 0);
                    if (spare.Count > 0)
                    {
                        yield return $"population - workers needed: now {Fmt(spare[^1])}, lowest {Fmt(spare.Min())}"
                            + (short_ > 0 ? $"; more workers needed than people in {short_} of {spare.Count} {period}s" : "");
                    }
                }

                break;
        }
    }

    /// <summary>Made against used: the net now, on average, and how many periods used more than was made.</summary>
    private static string Balance(string name, List<double> made, List<double> used, string period)
    {
        var net = Pair(made, used, (m, u) => m - u);
        if (net.Count == 0)
        {
            return $"{name}: no data";
        }

        int deficit = net.Count(v => v < 0);
        return $"{name}: made - used now {Fmt(net[^1])}, average {Fmt(net.Average())}"
            + (deficit > 0 ? $"; used more than made in {deficit} of {net.Count} {period}s" : "; never used more than made");
    }

    /// <summary>Combines two series aligned at the newest value.</summary>
    private static List<double> Pair(List<double> a, List<double> b, Func<double, double, double> combine)
    {
        int length = Math.Min(a.Count, b.Count);
        return Enumerable.Range(0, length).Select(i => combine(a[a.Count - length + i], b[b.Count - length + i])).ToList();
    }
}

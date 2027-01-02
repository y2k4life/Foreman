using System.Text;
using Foreman.Application.Domain.Population;
using Foreman.Application.Domain.Unity;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Formats the Foreman vitals route (<c>/api/v1/mod/foreman/vitals</c>): the things that start a death spiral, each with
/// a level computed in the mod from now and from its run-out in real minutes (<c>VitalsReport.cs</c>), so the MCP tools and the dashboard show the same rows
/// from one set of rules. <see cref="Table"/> heads check_base and check_settlement; <see cref="FoodDetail"/> and
/// <see cref="HealthDetail"/> are check_settlement's detail.
/// </summary>
internal sealed class VitalsCheck
{
    private static readonly LiveClient s_client = new LiveClient();

    private readonly VitalsResponse? _vitals;
    private readonly string? _error;

    private VitalsCheck(VitalsResponse? vitals, string? error)
    {
        _vitals = vitals;
        _error = error;
    }

    public static async Task<VitalsCheck> LoadAsync()
    {
        try
        {
            return new VitalsCheck(await s_client.GetAsync<VitalsResponse>("/api/v1/mod/foreman/vitals"), null);
        }
        catch (LiveException ex)
        {
            return new VitalsCheck(null, "VITALS: the vitals route is not available: rebuild the Foreman mod (it needs " +
                $"/api/v1/mod/foreman/vitals) and restart the game. ({ex.Message})");
        }
    }

    /// <summary>The speed the vitals times use (measured, else chosen); 1 without the route.</summary>
    public double SpeedUsed => _vitals?.SpeedUsed is double speed && speed > 0 ? speed : 1;

    public string Table()
    {
        if (_vitals is null)
        {
            return _error + "\n";
        }

        var text = new StringBuilder();
        string speed = _vitals.MeasuredSpeed is double measured
            ? $"{Fmt(measured)}x, the speed the game runs at (chosen {_vitals.Speed}x)"
            : $"{_vitals.Speed}x, the chosen speed (not measured yet)";
        text.AppendLine("VITALS (what starts a death spiral; same rows in the same order every run; CRITICAL = runs out within " +
            $"{Fmt(_vitals.Thresholds.RedMinutes)} real minutes or broken now, WATCH = within {Fmt(_vitals.Thresholds.YellowMinutes)}; " +
            $"1 game month = 1 minute at 1x, real minutes at {speed}{(_vitals.Paused ? ", paused" : "")}):");
        foreach (VitalsRow row in _vitals.Rows)
        {
            text.AppendLine($"  {row.Area,-12} {row.Level.ToString().ToUpperInvariant(),-8} {row.Status}");
            text.AppendLine($"  {"",-12} {"",-8} -> {row.Why}");
            if (row.RunOut is { } runOut && !row.Why.Contains(runOut.Text, StringComparison.Ordinal))
            {
                text.AppendLine($"  {"",-12} {"",-8} -> {runOut.Text}");
            }

            // The buildings themselves in trouble (generators paused or off), each with why and the one fix.
            foreach (VitalsProvider provider in _vitals.Demands.Where(d => d.Area == row.Area).SelectMany(d => d.Providers)
                .Where(p => p.Cause is not null && p.Level != VitalsLevel.Ok))
            {
                text.AppendLine($"  {"",-12} {"",-8} -> {ProviderText(provider)}" +
                    MapSuffix(s_client.BaseUrl, provider.Fix?.Entities, row.Area, building: provider.Building));
            }

            // The supplies this row runs on that are running out, each with what stops and the one fix.
            foreach (VitalsSupply supply in _vitals.Demands.Where(d => d.Area == row.Area).SelectMany(d => d.Providers)
                .SelectMany(p => p.Supplies).Where(s => s.Level != VitalsLevel.Ok))
            {
                text.AppendLine($"  {"",-12} {"",-8} -> {SupplyText(supply)}" +
                    MapSuffix(s_client.BaseUrl, supply.Fix?.Entities, row.Area, product: supply.Product));
            }
        }

        text.AppendLine($"  VERDICT: {_vitals.Verdict}");
        if (SettingsText(_vitals.Settings) is { } settings)
        {
            text.AppendLine($"  SETTINGS: {settings}");
        }

        return text.ToString();
    }

    /// <summary>
    /// "; MAP: http://127.0.0.1:3073/foreman/map?ids=811,812&amp;vital=MAINTENANCE&amp;product=Product_MechanicalParts": the
    /// dashboard's Show on map for the buildings the fix names, the same link as the Vitals card's (<c>vitalsMapHref</c>
    /// in <c>map-link.ts</c>), so the player goes from the chat straight to them; empty when the fix names none.
    /// </summary>
    internal static string MapSuffix(string baseUrl, IReadOnlyCollection<VitalsEntity>? entities, string area, string? product = null,
        string? building = null)
    {
        if (entities is not { Count: > 0 })
        {
            return "";
        }

        var url = new StringBuilder($"{baseUrl}/foreman/map?ids={string.Join(",", entities.Select(e => e.Id))}&vital={Uri.EscapeDataString(area)}");
        if (product is not null)
        {
            url.Append("&product=").Append(Uri.EscapeDataString(product));
        }

        if (building is not null)
        {
            url.Append("&building=").Append(Uri.EscapeDataString(building));
        }

        return "; MAP: " + url;
    }

    /// <summary>"Diesel generator WATCH because Diesel generator (2 of 3) paused: 1 of 3 working; ...; FIX: unpause 2 ..."</summary>
    internal static string ProviderText(VitalsProvider p)
    {
        var parts = new List<string> { $"{p.Name} {p.Level.ToString().ToUpperInvariant()} because {p.Cause}: {p.Working} of {p.Count} working" };
        if (p.Impact is { Count: > 0 } impact)
        {
            parts.Add("meanwhile: " + string.Join(" > ", impact));
        }

        if (p.Fix is { } fix)
        {
            parts.Add("FIX: " + FixText(fix));
        }

        return string.Join("; ", parts);
    }

    /// <summary>"Diesel (for Diesel generator and vehicles) WATCH: made 41, used 43.33, stock 3720, empty in ~52 min; ..."</summary>
    internal static string SupplyText(VitalsSupply s)
    {
        // Steam and other products the game cannot store go straight through pipes: what is in them is no stock (#59).
        string stock = s.FedStraight ? $"fed by pipe, {Fmt(s.Stored)} in pipes"
            : $"stock {Fmt(s.Stored)}, " + (s.Stored <= 0 ? "EMPTY" : s.RealMinutesLeft is double minutes ? $"empty in ~{Fmt(minutes)} min" : "holds");
        var parts = new List<string>
        {
            $"{s.Name} (for {s.UsedBy}) {s.Level.ToString().ToUpperInvariant()}{(s.Cause is null ? "" : $" because {s.Cause}")}: made {Fmt(s.MadePerMonth)}/month, used {Fmt(s.UsedPerMonth)}/month, {stock}",
        };
        if (s.Members is { Count: > 1 } members)
        {
            parts.Add("foods: " + string.Join(", ", members.Select(m => $"{m.Name} made {Fmt(m.MadePerMonth)} eaten {Fmt(m.UsedPerMonth)}")));
        }

        if (s.From is { Count: > 0 } from)
        {
            parts.Add("comes from " + string.Join(" > ", from.Select(step => step.Name)));
        }

        if (s.Impact.Count > 0)
        {
            parts.Add("if it runs out: " + string.Join(" > ", s.Impact) + (s.ImpactNote is null ? "" : $" ({s.ImpactNote})"));
        }

        if (s.Fix is { } fix)
        {
            parts.Add("FIX: " + FixText(fix));
        }

        return string.Join("; ", parts);
    }

    /// <summary>The fix in words, as the dashboard puts it.</summary>
    internal static string FixText(VitalsSupplyFix fix)
    {
        string of = fix.Of is int all && all > 1 ? $" ({fix.Count} of {all})" : "";
        string make = fix.ProductName is null || fix.Action is not (VitalsFixAction.AddBuildings or VitalsFixAction.Build or VitalsFixAction.FinishBuilding) ? "" : $"make more {fix.ProductName}. ";
        return make + fix.Action switch
        {
            VitalsFixAction.FeedInput => $"get more {fix.InputName ?? "of its input"} to {fix.BuildingName}{of}",
            VitalsFixAction.Unpause => $"unpause {fix.Count} {fix.BuildingName}{of}",
            VitalsFixAction.Restore => $"{fix.BuildingName}{of}: {fix.Reason ?? "start it again"}",
            VitalsFixAction.AddBuildings => $"build {fix.Count} more {fix.BuildingName}: {(fix.Of == 1 ? "the one there works" : "the ones there work")} flat out",
            VitalsFixAction.FinishBuilding => $"finish building {fix.Count} {fix.BuildingName}: placed, not built yet{(fix.Reason is null ? "" : $"; {fix.Reason}")}",
            VitalsFixAction.AddStorage => fix.ConsumerName is null
                ? $"build a {fix.ProductName} storage and raise its keep-full slider so trucks bring {fix.ProductName} from the {fix.BuildingName}; vehicles refuel there"
                : $"put a {fix.ProductName} storage next to the {fix.ConsumerName}, connect it to them, and raise its keep-full slider so trucks bring {fix.ProductName} from the {fix.BuildingName}",
            VitalsFixAction.RaiseKeepFull => $"raise the keep-full slider on {fix.StorageName} (now {fix.KeepFullPercent ?? 0}%) so trucks bring {fix.ProductName} from the {fix.BuildingName}",
            VitalsFixAction.StorageFull => $"{fix.StorageName} is full and nothing takes from it: connect it to the {fix.ConsumerName ?? "buildings that need it"}, or lower its export slider so trucks take {fix.ProductName} there",
            _ => $"build a {fix.BuildingName}: nothing makes it yet",
        };
    }

    /// <summary>
    /// The mod settings of this save that differ from their default ("red at 45 real minutes, default 30"), and the
    /// note when the values were made to agree; null when all are the defaults.
    /// </summary>
    public static string? SettingsText(VitalsSettings? settings)
    {
        if (settings is null)
        {
            return null;
        }

        var parts = new List<string>();
        if (settings.YellowMinutes != VitalsSettings.DefaultYellowMinutes)
        {
            parts.Add($"yellow at {Fmt(settings.YellowMinutes)} real minutes, default {Fmt(VitalsSettings.DefaultYellowMinutes)}");
        }

        if (settings.RedMinutes != VitalsSettings.DefaultRedMinutes)
        {
            parts.Add($"red at {Fmt(settings.RedMinutes)} real minutes, default {Fmt(VitalsSettings.DefaultRedMinutes)}");
        }

        if (!settings.AlertsEnabled)
        {
            parts.Add("dashboard alerts off for this save, default on");
        }

        if (settings.Note is { } note)
        {
            parts.Add(note);
        }

        return parts.Count == 0 ? null : string.Join("; ", parts) + " (the mod settings for this save: the dashboard's Settings page changes them)";
    }

    /// <summary>One line per food: demand against average production, by food group.</summary>
    public string FoodDetail()
    {
        if (_vitals is null || _vitals.Foods.Count == 0)
        {
            return "";
        }

        var text = new StringBuilder();
        text.AppendLine("FOOD (per game month; average made = what was actually made, averaged over the last 24 game months " +
            "(harvests come in batches), 0 when all its makers are stopped; stored = markets + storages):");
        foreach (IGrouping<string, FoodBalance> group in _vitals.Foods.GroupBy(food => food.Category).OrderBy(group => group.Key))
        {
            string benefit = group.Any(food => food.HealthGroup) ? "health +4% when on sale" : "no health benefit";
            text.AppendLine($"  {group.Key.Replace("FoodCategory_", "")} ({benefit}):");
            foreach (FoodBalance food in group)
            {
                string notOnSale = food.OnSale ? "" : ", NOT ON SALE";
                text.AppendLine($"    {food.Name}: eaten {Fmt(food.Eaten)}, average made {Fmt(food.Average)}, " +
                    $"last month {Fmt(food.LastMonthMade)}, stored {Fmt(food.Stored)}{notOnSale} -> {food.Verdict}");
            }
        }

        text.AppendLine("  When a food runs out, people eat its share from the other foods (same group first). Running out " +
            "costs only that group's health bonus on those days; starving needs all food gone.");
        return text.ToString();
    }

    /// <summary>Health by cause and Unity by source.</summary>
    public string HealthDetail()
    {
        var text = new StringBuilder();
        if (_vitals?.Health is { } health)
        {
            text.AppendLine($"HEALTH {Fmt(health.LastMonth)}% last month, by cause (pollution shows as a loss):");
            foreach (HealthCause cause in health.Causes)
            {
                text.AppendLine($"  {(cause.Change >= 0 ? "+" : "")}{Fmt(cause.Change)}% {cause.Name}");
            }
        }

        if (_vitals?.Unity is { } unity)
        {
            string made = Join(unity.Generated.Select(source => $"{source.Name} +{Fmt(source.LastMonth)}"));
            string spent = Join(unity.Consumed.Select(source => $"{source.Name} -{Fmt(source.LastMonth)}"));
            text.AppendLine($"UNITY last month: made {made}; spent {spent}");
        }

        return text.ToString();

        static string Join(IEnumerable<string> parts)
        {
            string joined = string.Join(", ", parts);
            return joined.Length > 0 ? joined : "nothing";
        }
    }
}

using Foreman.Application.Domain.Alerts;
using Foreman.Application.Domain.Buildings;
using Foreman.Application.Domain.Farms;
using Foreman.Application.Domain.History;
using Foreman.Application.Domain.Layout;
using Foreman.Application.Domain.Maintenance;
using Foreman.Application.Domain.Network;
using Foreman.Application.Domain.Population;
using Foreman.Application.Domain.Power;
using Foreman.Application.Domain.Recipes;
using Foreman.Application.Domain.Research;
using Foreman.Application.Domain.Settings;
using Foreman.Application.Domain.Ships;
using Foreman.Application.Domain.Terrain;
using Foreman.Application.Domain.Unity;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Domain.Wells;
using Foreman.Application.Domain.World;

namespace Foreman.Application.Tests;

/// <summary>
/// The shared route cases in <c>shared/route-cases/</c>: one answer per Foreman route, and the response class each
/// one is read into.
/// </summary>
internal static class RouteCases
{
    public static readonly IReadOnlyDictionary<string, Type> Types = new Dictionary<string, Type>
    {
        ["alerts.json"] = typeof(AlertsResponse),
        ["buildings.json"] = typeof(BuildingsResponse),
        ["buildings_detail_true.json"] = typeof(BuildingsResponse),
        ["farms.json"] = typeof(FarmsResponse),
        ["history_range_months_count_12.json"] = typeof(HistoryResponse),
        ["layout.json"] = typeof(LayoutResponse),
        ["maintenance.json"] = typeof(MaintenanceResponse),
        ["network.json"] = typeof(NetworkResponse),
        ["population.json"] = typeof(PopulationResponse),
        ["power_seconds_120_series_true.json"] = typeof(PowerResponse),
        ["recipes.json"] = typeof(RecipesResponse),
        ["recipes_state.json"] = typeof(RecipesState),
        ["research.json"] = typeof(ResearchResponse),
        ["settings.json"] = typeof(SettingsResponse),
        ["ships.json"] = typeof(ShipsResponse),
        ["terrain.json"] = typeof(TerrainResponse),
        ["unity.json"] = typeof(UnityResponse),
        ["vitals.json"] = typeof(VitalsResponse),
        ["vitals_inputs.json"] = typeof(VitalsInputsResponse),
        ["wells.json"] = typeof(WellsResponse),
        ["world.json"] = typeof(WorldResponse),
    };

    public static string Folder { get; } = FindFolder();

    public static IEnumerable<string> Files =>
        Directory.GetFiles(Folder, "*.json").Select(Path.GetFileName).OfType<string>().OrderBy(x => x, StringComparer.Ordinal);

    public static string Read(string file) => File.ReadAllText(Path.Combine(Folder, file));

    private static string FindFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "shared", "route-cases");
            if (Directory.Exists(path))
            {
                return path;
            }
        }

        throw new DirectoryNotFoundException("shared/route-cases not found above " + AppContext.BaseDirectory);
    }
}

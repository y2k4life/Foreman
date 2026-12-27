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

namespace Foreman.Application.Json;

/// <summary>
/// Every response the mod writes: one per Foreman route. The source generator adds a <c>Write(JsonByteWriter, T)</c>
/// method per class they reach and <c>TryWrite(JsonByteWriter, object)</c> for these roots, following the mod's
/// Newtonsoft settings (camelCase, nulls left out, enums as camelCase strings). A new route's response must be added
/// here, or <c>TryWrite</c> returns false for it.
/// </summary>
[JsonWriterRoots(
    typeof(AlertsResponse),
    typeof(BuildingsResponse),
    typeof(FarmsResponse),
    typeof(HistoryResponse),
    typeof(LayoutResponse),
    typeof(MaintenanceResponse),
    typeof(NetworkResponse),
    typeof(PopulationResponse),
    typeof(PowerResponse),
    typeof(RecipesResponse),
    typeof(RecipesState),
    typeof(ResearchResponse),
    typeof(SettingsResponse),
    typeof(ShipsResponse),
    typeof(TerrainResponse),
    typeof(UnityResponse),
    typeof(VitalsInputsResponse),
    typeof(VitalsResponse),
    typeof(WellsResponse),
    typeof(WorldResponse))]
public static partial class ForemanJson
{
}

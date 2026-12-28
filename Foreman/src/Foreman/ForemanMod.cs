using Mafi;
using Mafi.Collections;
using Mafi.Core;
using Mafi.Core.Entities;
using Mafi.Core.Factory.ElectricPower;
using Mafi.Core.Factory.MechanicalPower;
using Mafi.Core.Maintenance;
using Mafi.Core.Mods;
using Mafi.Core.Notifications;
using Mafi.Core.Population;
using Mafi.Core.Simulation;
using Mafi.Core.WebApi;
using Mafi.Core.World;

namespace Foreman;

/// <summary>
/// Adds read-only routes to the game's built-in web API: machine states and productivity (<see cref="LiveApi"/>),
/// the belt and pipe network with storage contents and balancers (<see cref="NetworkApi"/>), and cargo ships,
/// cargo depots and world map mines (<see cref="ShipsApi"/>), maintenance, Unity and alerts (<see cref="EconomyApi"/>),
/// crop farms (<see cref="FarmsApi"/>), building positions and belt paths (<see cref="LayoutApi"/>), population, housing and workers (<see cref="PopulationApi"/>), the world map and main ship (<see cref="WorldApi"/>), and the underground
/// reserves under well pumps with the rain that refills them (<see cref="WellsApi"/>), and electricity with the
/// steam power plants, sampled every sim step (<see cref="PowerApi"/>, <see cref="PowerSampler"/>), and research progress
/// with the labs (<see cref="ResearchApi"/>), the terrain with sea depth and ore by map cell (<see cref="TerrainApi"/>), and the
/// death-spiral check built from those (<see cref="VitalsApi"/>), and the game data itself: products, buildings, recipes
/// and research, with what is unlocked and the multipliers in effect (<see cref="RecipesApi"/>), and those death-spiral
/// numbers over time from the game's own statistics (<see cref="HistoryApi"/>), Foreman's own settings
/// (<see cref="SettingsApi"/>), and the dashboard itself at /foreman
/// (<see cref="DashboardApi"/>). Start the web
/// server in game with the console command <c>web_api_start</c>. Nothing is changed in the game.
/// </summary>
// IMod is re-declared so Initialize (not virtual in DataOnlyMod) can be implemented here.
public sealed class ForemanMod : DataOnlyMod, IMod
{
    private DashboardApi _dashboard;

    /// <summary>Created by the game's mod loader.</summary>
    public ForemanMod(ModManifest manifest) : base(manifest)
    {
        Log.Info("Foreman: constructed");
    }

    /// <summary>This mod does not add any prototypes.</summary>
    public override void RegisterPrototypes(ProtoRegistrator registrator)
    {
    }

    /// <summary>Runs once the game (new or loaded) is ready; registers the web API routes.</summary>
    void IMod.Initialize(DependencyResolver resolver, bool gameWasLoaded)
    {
        try
        {
            var serverOption = resolver.TryResolve<WebApiServer>();
            var entitiesOption = resolver.TryResolve<IEntitiesManager>();
            if (!serverOption.HasValue || !entitiesOption.HasValue)
            {
                Log.Warning("Foreman: web API not available, routes not registered");
                return;
            }

            WebApiServer server = serverOption.Value;
            IEntitiesManager entities = entitiesOption.Value;

            var settlements = resolver.TryResolve<Mafi.Core.Buildings.Settlements.SettlementsManager>();
            var economy = new EconomyApi(entities, resolver.TryResolve<MaintenanceManager>(),
                resolver.TryResolve<UpointsManager>(), resolver.TryResolve<NotificationsManager>());
            var farms = new FarmsApi(entities);
            var population = new PopulationApi(settlements, resolver.TryResolve<WorkersManager>(), resolver.TryResolve<PopsHealthManager>());
            PowerApi power = CreatePowerApi(resolver, entities);
            var calendar = resolver.TryResolve<ICalendar>();
            var history = new HistoryApi(calendar, resolver.TryResolve<ElectricityManager>(),
                resolver.TryResolve<MaintenanceManager>(), resolver.TryResolve<UpointsManager>(), resolver.TryResolve<PopsHealthManager>(),
                settlements, resolver.TryResolve<WorkersManager>(), resolver.TryResolve<Mafi.Core.Products.IProductsManager>(),
                resolver.TryResolve<Mafi.Core.Prototypes.ProtosDb>());
            // Foreman's own settings (config.json, saved in each save): the vitals minutes and alerts on or off.
            var settingsApi = new SettingsApi(JsonConfig);
            // The vitals route reads the same objects as the population, power, maintenance, Unity, farms and history
            // routes, and the game's real speed for the run-out in real minutes.
            var vitals = new VitalsApi(entities, population, power, economy, farms, history, CreateSpeedSampler(resolver),
                resolver.TryResolve<Mafi.Core.Products.IProductsManager>(), resolver.TryResolve<Mafi.Core.Prototypes.ProtosDb>(), settlements,
                calendar, settingsApi.ReadVitals);
            int routes = server.ScanObjectForRoutes(new LiveApi(entities))
                + server.ScanObjectForRoutes(new NetworkApi(entities))
                + server.ScanObjectForRoutes(new ShipsApi(entities, resolver.TryResolve<WorldMapManager>()))
                + server.ScanObjectForRoutes(economy)
                + server.ScanObjectForRoutes(farms)
                + server.ScanObjectForRoutes(new LayoutApi(entities))
                + server.ScanObjectForRoutes(population)
                + server.ScanObjectForRoutes(new WorldApi(resolver.TryResolve<WorldMapManager>(), resolver.TryResolve<TravelingFleetManager>()))
                + server.ScanObjectForRoutes(new WellsApi(entities, resolver.TryResolve<Mafi.Core.Terrain.IVirtualResourceManager>(),
                    resolver.TryResolve<Mafi.Core.Environment.WeatherManager>(), resolver.TryResolve<Mafi.Core.PropertiesDb.IPropertiesDb>()))
                + server.ScanObjectForRoutes(power)
                + server.ScanObjectForRoutes(new ResearchApi(entities, resolver.TryResolve<Mafi.Core.Research.ResearchManager>()))
                + server.ScanObjectForRoutes(new TerrainApi(entities, resolver.TryResolve<Mafi.Core.Terrain.TerrainManager>()))
                + server.ScanObjectForRoutes(vitals)
                + server.ScanObjectForRoutes(settingsApi)
                + server.ScanObjectForRoutes(new RecipesApi(resolver.TryResolve<Mafi.Core.Prototypes.ProtosDb>(),
                    resolver.TryResolve<Mafi.Core.PropertiesDb.IPropertiesDb>()))
                + server.ScanObjectForRoutes(history);
            Log.Info($"Foreman: registered {routes} web API routes; start the server with the console command web_api_start");

            RegisterDashboard(server);
        }
        catch (System.Exception ex)
        {
            Log.Exception(ex, "Foreman: registering web API routes failed");
        }
    }

    /// <summary>
    /// Serves the dashboard from the mod's <c>dashboard</c> folder at <see cref="DashboardApi.BasePath"/>. Read on the
    /// first game and kept, since the mod stays loaded until the game exits.
    /// </summary>
    private void RegisterDashboard(WebApiServer server)
    {
        _dashboard ??= DashboardApi.Load(System.IO.Path.Combine(Manifest.RootDirectoryPath, "dashboard"));
        if (_dashboard == null)
        {
            Log.Info("Foreman: no dashboard folder, the dashboard is not served");
            return;
        }

        int routes = _dashboard.Register(server);
        Log.Info($"Foreman: dashboard ({_dashboard.FileCount} files, {routes} routes) at http://localhost:3073{DashboardApi.BasePath}");
    }

    /// <summary>The power route, with its per-step sampler when the electricity manager and sim loop resolve.</summary>
    private static PowerApi CreatePowerApi(DependencyResolver resolver, IEntitiesManager entities)
    {
        var electricity = resolver.TryResolve<ElectricityManager>();
        var shafts = resolver.TryResolve<IShaftManager>();
        var simLoop = resolver.TryResolve<ISimLoopEvents>();

        PowerSampler sampler = null;
        if (electricity.HasValue && simLoop.HasValue)
        {
            sampler = new PowerSampler(entities, electricity.Value, shafts.Value, simLoop.Value);
        }
        else
        {
            Log.Warning("Foreman: electricity manager or sim loop not available, power sampling off");
        }

        return new PowerApi(entities, electricity, shafts, sampler);
    }

    /// <summary>The real game speed for the vitals run-out; null without the sim loop (the chosen speed 1x is used).</summary>
    private static SpeedSampler CreateSpeedSampler(DependencyResolver resolver)
    {
        var simLoop = resolver.TryResolve<ISimLoopEvents>();
        if (!simLoop.HasValue)
        {
            Log.Warning("Foreman: sim loop not available, the vitals run-out counts at 1x");
            return null;
        }

        return new SpeedSampler(simLoop.Value);
    }

    /// <summary>
    /// Nothing to migrate: the settings (config.json) came in 0.9.3 with their names unchanged since. The game gives
    /// new settings their defaults and drops removed ones itself.
    /// </summary>
    public override void MigrateJsonConfig(VersionSlim savedVersion, Dict<string, object> savedValues)
    {
    }
}

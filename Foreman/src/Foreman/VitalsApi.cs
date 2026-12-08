using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Entities;
using Mafi.Core.Products;
using Mafi.Core.Prototypes;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route with the things that start a death spiral: power, maintenance, the supplies that power, vehicles,
/// maintenance and farms run on, workers, food, health, Unity, housing, settlement needs and waste. Each row gets a
/// fixed verdict (critical, watch, ok) from fixed thresholds, so two reads of the same game give the same table. The
/// Foreman.Advisor MCP tools (check_base, check_settlement) and the dashboard both read this route, so the rules
/// live only in <see cref="VitalsReport"/>.
/// </summary>
internal sealed class VitalsApi
{
    private readonly IEntitiesManager _entities;
    private readonly PopulationApi _population;
    private readonly PowerApi _power;
    private readonly EconomyApi _economy;
    private readonly FarmsApi _farms;
    private readonly Option<IProductsManager> _products;
    private readonly Option<ProtosDb> _protos;
    private readonly Option<SettlementsManager> _settlements;

    public VitalsApi(
        IEntitiesManager entities,
        PopulationApi population,
        PowerApi power,
        EconomyApi economy,
        FarmsApi farms,
        Option<IProductsManager> products,
        Option<ProtosDb> protos,
        Option<SettlementsManager> settlements)
    {
        _entities = entities;
        _population = population;
        _power = power;
        _economy = economy;
        _farms = farms;
        _products = products;
        _protos = protos;
        _settlements = settlements;
    }

    [WebRoute("/api/v1/mod/foreman/vitals", WebRouteStage.Sim, "GET",
        "Foreman: death-spiral check. Fixed rows (power, maintenance, supplies, workers, food, health, unity, " +
        "housing, needs, waste), each with level critical / watch / ok from fixed thresholds, a status and why; a " +
        "verdict; every food's demand against average production; health by cause and Unity by source.")]
    private WebRouteResponse Vitals(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        var report = new VitalsReport(
            _entities,
            _products,
            _protos,
            _settlements,
            _population.Build(),
            _power.Build(seconds: 60, series: false),
            _economy.BuildMaintenance(),
            _economy.BuildUnity(),
            _farms.Build());

        return RouteJson.Response(report.Build(), timer);
    }
}

using System;
using System.Collections.Generic;
using Foreman.Application.Domain.History;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Http;
using Foreman.Application.Vitals;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Entities;
using Mafi.Core.Products;
using Mafi.Core.Prototypes;
using Mafi.Core.Simulation;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route with the things that start a death spiral: power, maintenance, fuel, workers, food, health, Unity,
/// housing, settlement needs and waste; power, maintenance, fuel and food also as chains (demand, providers, supplies,
/// where they come from, the fix: <c>VitalsChains.cs</c>). Each row gets a
/// level (critical, watch, ok) from what is happening now and from when it runs out at its trend, in real minutes at
/// the speed the game runs (<see cref="RunOutRules"/>). The Foreman.Advisor MCP tools (check_base, check_settlement)
/// and the dashboard both read this route, so the rules live only in <see cref="VitalsReport"/> and RunOutRules.
/// </summary>
internal sealed class VitalsApi
{
    /// <summary>Game months of history each trend is fitted on.</summary>
    internal const int HistoryMonths = 24;

    private readonly IEntitiesManager _entities;
    private readonly PopulationApi _population;
    private readonly PowerApi _power;
    private readonly EconomyApi _economy;
    private readonly FarmsApi _farms;
    private readonly HistoryApi _history;
    private readonly SpeedSampler _speed;
    private readonly Option<IProductsManager> _products;
    private readonly Option<ProtosDb> _protos;
    private readonly Option<SettlementsManager> _settlements;
    private readonly Option<ICalendar> _calendar;
    private readonly Func<VitalsSettings> _settings;

    // The game's history only changes when a month ends: kept for the month it was read in.
    private readonly object _lock = new object();
    private readonly Dictionary<string, ProductMonths> _productMonths = new Dictionary<string, ProductMonths>();
    private HistoryResponse _historyOfMonth;
    private int _month = -1;

    // The levels across reads, for the hysteresis (worse at once, better after the lead time).
    private readonly LevelMemory _memory = new LevelMemory();

    public VitalsApi(
        IEntitiesManager entities,
        PopulationApi population,
        PowerApi power,
        EconomyApi economy,
        FarmsApi farms,
        HistoryApi history,
        SpeedSampler speed,
        Option<IProductsManager> products,
        Option<ProtosDb> protos,
        Option<SettlementsManager> settlements,
        Option<ICalendar> calendar,
        Func<VitalsSettings> settings)
    {
        _entities = entities;
        _population = population;
        _power = power;
        _economy = economy;
        _farms = farms;
        _history = history;
        _speed = speed;
        _products = products;
        _protos = protos;
        _settlements = settlements;
        _calendar = calendar;
        _settings = settings;
    }

    [WebRoute("/api/v1/mod/foreman/vitals", WebRouteStage.Sim, "GET",
        "Foreman: death-spiral check. Fixed rows (power, maintenance, fuel, workers, food, health, unity, " +
        "housing, needs, waste), each with level critical / watch / ok from what is happening now and from when it runs " +
        "out at its trend, in real minutes at the speed the game runs (watch under 60, critical under 30 by default: " +
        "the mod settings yellowMinutes and redMinutes, returned in settings); a status, why and the run-out; a verdict; every food's demand against average production; health by cause and Unity by " +
        "source; demands: power, maintenance (per tier), fuel and food as demand, providers, supplies (made, used, stock, " +
        "run-out, what stops, where it comes from) and the fix worked out from the state of the buildings that make them.")]
    private WebRouteResponse Vitals(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        int chosen = _speed?.Chosen ?? 1;
        double? measured = _speed?.Measured;
        double speedUsed = measured ?? chosen;
        VitalsSettings settings = _settings();
        VitalsResponse response = Report(speedUsed, settings).Build();
        response.Speed = chosen;
        response.MeasuredSpeed = measured;
        response.SpeedUsed = speedUsed;
        response.Paused = _speed?.Paused ?? false;
        response.Settings = settings;
        return RouteJson.Response(response, timer);
    }

    [WebRoute("/api/v1/mod/foreman/vitals/inputs", WebRouteStage.Sim, "GET",
        "Foreman: what the vitals' chain run-out was given on this read, for recording a game (repo/shared/vitals-cases/record.mjs): " +
        "each stock judged from its makers now (maintenance tiers, food, supplies) with its stock, use and stock by game month, the " +
        "makers (state, full rate, uncertain, observed) and every input up the chain (stock, rate, what others take, its own inputs), " +
        "the level the rule gave and the level shown after the hold. Building and product names only: no player text.")]
    private WebRouteResponse Inputs(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        double speedUsed = _speed?.Measured ?? _speed?.Chosen ?? 1;
        VitalsSettings settings = _settings();
        VitalsReport report = Report(speedUsed, settings).WithRecording();
        report.Build();
        var response = new VitalsInputsResponse
        {
            Note = "What the chain run-out was given on this read. Months are oldest first; inputs are named by id.",
            Speed = speedUsed,
            Paused = _speed?.Paused ?? false,
            YellowMinutes = settings.YellowMinutes,
            RedMinutes = settings.RedMinutes,
            Stocks = report.Recorded,
        };
        if (_calendar.HasValue)
        {
            GameDate date = _calendar.Value.CurrentDate;
            response.Year = date.Year;
            response.Month = date.Month;
            response.Day = date.Day;
            response.GameDay = GameDay(date);
        }

        return RouteJson.Response(response, timer);
    }

    /// <summary>Days since the game started, 30 a month: what the levels are kept by.</summary>
    private static int GameDay(GameDate date) => (date.Year * 12 + date.Month) * 30 + date.Day;

    /// <summary>The report for one read, with the level memory when the game has a calendar.</summary>
    private VitalsReport Report(double speedUsed, VitalsSettings settings)
    {
        var report = new VitalsReport(
            _entities,
            _products,
            _protos,
            _settlements,
            _population.Build(),
            _power.Build(seconds: 60, series: false),
            _economy.BuildMaintenance(),
            _economy.BuildUnity(),
            _farms.Build(),
            HistoryOfMonth(),
            ProductMonthsOf,
            new RunOutClock(speedUsed, settings));
        if (_calendar.HasValue)
        {
            report.WithMemory(_memory, GameDay(_calendar.Value.CurrentDate));
        }

        return report;
    }

    /// <summary>The monthly history, read again only when the game month changes.</summary>
    private HistoryResponse HistoryOfMonth()
    {
        lock (_lock)
        {
            int month = _calendar.HasValue ? _calendar.Value.CurrentDate.Year * 12 + _calendar.Value.CurrentDate.Month : 0;
            if (_historyOfMonth == null || month != _month)
            {
                _historyOfMonth = _history.Build("months", HistoryMonths);
                _productMonths.Clear();
                _month = month;
            }

            return _historyOfMonth;
        }
    }

    /// <summary>A product's made, used and stock per game month, oldest first, kept for the month like the history.</summary>
    private ProductMonths ProductMonthsOf(ProductProto product)
    {
        lock (_lock)
        {
            string id = product.Id.Value;
            if (!_productMonths.TryGetValue(id, out ProductMonths months))
            {
                ProductStats stats = _products.Value.GetStatsFor(product);
                months = new ProductMonths(
                    HistoryApi.LastMonths(stats.CreatedTotalStats, HistoryMonths, v => v.Value),
                    HistoryApi.LastMonths(stats.UsedTotalStats, HistoryMonths, v => v.Value),
                    HistoryApi.LastMonths(stats.StoredQuantityTotalStats, HistoryMonths, v => v.Value));
                _productMonths[id] = months;
            }

            return months;
        }
    }
}

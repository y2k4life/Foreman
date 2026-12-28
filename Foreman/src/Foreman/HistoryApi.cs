using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.History;
using Foreman.Application.Http;
using Foreman.Application.Trends;
using Mafi;
using Mafi.Collections;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Settlements;
using Mafi.Core.Factory.ElectricPower;
using Mafi.Core.Maintenance;
using Mafi.Core.Population;
using Mafi.Core.Products;
using Mafi.Core.Prototypes;
using Mafi.Core.Simulation;
using Mafi.Core.Stats;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route for the death-spiral numbers over time, read from the statistics the game itself records (and
/// keeps in the save): electricity, maintenance per tier, Unity, health, people and how well each need was met.
/// Nothing is sampled here, so the history goes back to the start of the save.
/// </summary>
internal sealed class HistoryApi
{
    private const int MaxDays = 120;
    private const int MaxMonths = 120;
    private const int MaxYears = 100;
    private const int MaxProducts = 40;

    private readonly Option<ICalendar> _calendar;
    private readonly Option<ElectricityManager> _electricity;
    private readonly Option<MaintenanceManager> _maintenance;
    private readonly Option<UpointsManager> _unity;
    private readonly Option<PopsHealthManager> _health;
    private readonly Option<SettlementsManager> _settlements;
    private readonly Option<WorkersManager> _workers;
    private readonly Option<IProductsManager> _products;
    private readonly Option<ProtosDb> _protos;

    public HistoryApi(Option<ICalendar> calendar, Option<ElectricityManager> electricity, Option<MaintenanceManager> maintenance,
        Option<UpointsManager> unity, Option<PopsHealthManager> health, Option<SettlementsManager> settlements, Option<WorkersManager> workers,
        Option<IProductsManager> products, Option<ProtosDb> protos)
    {
        _calendar = calendar;
        _electricity = electricity;
        _maintenance = maintenance;
        _unity = unity;
        _health = health;
        _settlements = settlements;
        _workers = workers;
        _products = products;
        _protos = protos;
    }

    [WebRoute("/api/v1/mod/foreman/history", WebRouteStage.Sim, "GET",
        "Foreman: the death-spiral numbers over time, from the statistics the game records: electricity generated, used " +
        "and capacity; maintenance produced, used, stock and capacity per tier; Unity generated and spent; health " +
        "generated and lost; population, housing, workers needed, born and lost; and how well each need was met (%). " +
        "'range' = days (up to 120), months (default, up to 120) or years (up to 100); 'count' limits the values per " +
        "series. Each series is oldest first and ends with the last full period. 'forecast' = N (months and years, up to 24) " +
        "adds each series' next N periods if its trend keeps going (fitted on up to 24 periods). 'products' = product ids, " +
        "comma separated (up to 40), adds each one's made and used in the period and stored (the most in the period), " +
        "as the game's product statistics record them.")]
    private WebRouteResponse History(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray.Create("range", "count", "forecast", "products"), out WebRouteResponse error))
        {
            return error;
        }

        string range = request.TryGetQuery("range", out string r) ? r : "months";
        int max = range switch
        {
            "days" => MaxDays,
            "months" => MaxMonths,
            "years" => MaxYears,
            _ => 0,
        };
        if (max == 0)
        {
            return WebRouteResponse.Json("{\"error\":\"range must be days, months or years\"}");
        }

        int count = request.TryGetQuery("count", out string c) && int.TryParse(c, out int n) ? Math.Max(1, Math.Min(max, n)) : max;
        int forecast = range != "days" && request.TryGetQuery("forecast", out string f) && int.TryParse(f, out int periods)
            ? Math.Max(0, Math.Min(Forecast.MaxPeriods, periods))
            : 0;

        var products = new List<ProductProto>();
        if (request.TryGetQuery("products", out string list))
        {
            foreach (string id in list.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(id => id.Trim()).Distinct())
            {
                if (!_protos.HasValue || !_protos.Value.TryGetProto(new Proto.ID(id), out ProductProto product))
                {
                    return WebRouteResponse.Json("{\"error\":\"unknown product id\"}");
                }

                products.Add(product);
            }

            if (products.Count > MaxProducts)
            {
                return WebRouteResponse.Json("{\"error\":\"at most " + MaxProducts + " products\"}");
            }
        }

        return RouteJson.Response(Build(range, count, forecast, products), timer);
    }

    internal HistoryResponse Build(string range, int count, int forecast = 0, IReadOnlyList<ProductProto> products = null)
    {
        // A forecast is fitted on up to 24 periods, however few the chart shows.
        int shown = count;
        if (forecast > 0)
        {
            count = Math.Max(count, Math.Min(Forecast.MaxPeriods, range == "years" ? MaxYears : MaxMonths));
        }

        var response = new HistoryResponse { Range = range };
        if (_calendar.HasValue)
        {
            var now = _calendar.Value.CurrentDate;
            response.Now = new GameDay { Year = now.Year, Month = now.Month, Day = now.Day };
        }

        var reader = new SeriesReader(range, count, response.Series);

        // Sums of their period (the game's ItemSumStats; Unity too since 0.8.9): a day's, a month's or a year's total.
        string per = range == "years" ? "per year" : range == "days" ? "per day" : "per month";
        if (_electricity.HasValue)
        {
            ElectricityManager e = _electricity.Value;
            reader.Add("power", "", "generated", "Generated", "kW", e.ProductionStats, v => v.Value);
            reader.Add("power", "", "consumed", "Used", "kW", e.ConsumptionStats, v => v.Value);
            reader.Add("power", "", "capacity", "Capacity", "kW", e.GenerationCapacityStats, v => v.Value);
        }

        if (_maintenance.HasValue)
        {
            foreach (IMaintenanceBufferReadonly b in _maintenance.Value.MaintenanceBuffers.Where(b => b.ShouldShowInUi))
            {
                string id = b.Product.Id.Value;
                string name = b.Product.Strings.Name.TranslatedString;
                reader.Add("maintenance", id, "produced", $"{name} produced", per, b.ProducedTotalStats, v => v.Value);
                reader.Add("maintenance", id, "consumed", $"{name} used", per, b.ConsumedTotalStats, v => v.Value);
                reader.Add("maintenance", id, "stock", $"{name} stock", "units", b.MonthlyQuantityStats, v => v.Value);
                reader.Add("maintenance", id, "capacity", $"{name} capacity", "units", b.MonthlyCapacityStats, v => v.Value);
            }
        }

        if (_unity.HasValue)
        {
            UpointsStats u = _unity.Value.Stats;
            reader.Add("unity", "", "generated", "Generated", per, u.GeneratedTotalStats, v => v.ToDouble());
            reader.Add("unity", "", "consumed", "Spent", per, u.ConsumedTotalStats, v => v.ToDouble());
        }

        if (_health.HasValue)
        {
            PopsHealthManager h = _health.Value;
            reader.Add("health", "", "generated", "Gained", "% " + per, h.HealthStats.GeneratedTotalStats, v => v);
            reader.Add("health", "", "consumed", "Lost", "% " + per, h.HealthStats.ConsumedTotalStats, v => v);
            reader.Add("people", "", "born", "Born", per, h.BornTotal, v => v.ToDouble());
            reader.Add("people", "", "lost", "Died or left", per, h.LostTotal, v => v.ToDouble());
        }

        if (_settlements.HasValue)
        {
            SettlementsManager s = _settlements.Value;
            reader.Add("people", "", "population", "Population", "people", s.TotalPopulationStats, v => v);
            reader.Add("people", "", "housing", "Housing", "people", s.TotalHousingStats, v => v);
            AddNeeds(reader, s);
        }

        if (_workers.HasValue)
        {
            reader.Add("people", "", "workersNeeded", "Workers needed", "people", _workers.Value.TotalWorkersNeededStats, v => v);
        }

        if (products is { Count: > 0 } && _products.HasValue)
        {
            foreach (ProductProto product in products)
            {
                ProductStats stats = _products.Value.GetStatsFor(product);
                string id = product.Id.Value;
                string name = product.Strings.Name.TranslatedString;
                reader.Add("product", id, "made", $"{name} made", "per period", stats.CreatedTotalStats, v => v.Value);
                reader.Add("product", id, "used", $"{name} used", "per period", stats.UsedTotalStats, v => v.Value);
                reader.Add("product", id, "stored", $"{name} stored", "units", stats.StoredQuantityTotalStats, v => v.Value);
            }
        }

        if (forecast > 0)
        {
            foreach (HistorySeries series in response.Series)
            {
                IReadOnlyList<double> next = Forecast.Of(series.Values, forecast);
                series.Forecast = next.Count > 0 ? next.Select(Round).ToList() : null;
                if (series.Values.Count > shown)
                {
                    series.Values = series.Values.GetRange(series.Values.Count - shown, shown);
                }
            }
        }

        return response;
    }

    /// <summary>
    /// Each need's % met, over all settlements weighted by their population now (the game records it per settlement).
    /// </summary>
    private static void AddNeeds(SeriesReader reader, SettlementsManager manager)
    {
        var byNeed = new Dictionary<string, List<(PopNeed Need, int Population)>>();
        foreach (Settlement settlement in manager.Settlements)
        {
            foreach (PopNeed need in settlement.AllNeeds.AsEnumerable().Where(n => n.ShouldBeShown || n.IsFoodNeed))
            {
                string id = need.Proto.Id.Value;
                if (!byNeed.TryGetValue(id, out var list))
                {
                    byNeed[id] = list = new List<(PopNeed, int)>();
                }

                list.Add((need, settlement.Population));
            }
        }

        foreach (var pair in byNeed.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var series = pair.Value.Select(x => (Values: reader.Read(x.Need.CoverageStats, v => v.ToDouble() * 100), Weight: Math.Max(1, x.Population))).ToList();
            int length = series.Max(x => x.Values.Count);
            var combined = new List<double>(length);
            for (int i = 0; i < length; i++)
            {
                // Series end at the same period: align them at the end.
                double sum = 0;
                double weight = 0;
                foreach (var (values, w) in series)
                {
                    int index = i - (length - values.Count);
                    if (index >= 0)
                    {
                        sum += values[index] * w;
                        weight += w;
                    }
                }

                combined.Add(Round(weight > 0 ? sum / weight : 0));
            }

            PopNeed first = pair.Value[0].Need;
            reader.AddValues("needs", pair.Key, "met", $"{first.Proto.Strings.Name.TranslatedString} met", "%", combined);
        }
    }

    private static double Round(double v) => Math.Round(v, 1);

    /// <summary>The last <paramref name="count"/> full months of one of the game's series, oldest first.</summary>
    internal static List<double> LastMonths<T>(ItemStats<T> stats, int count, Func<T, double> value) =>
        new SeriesReader("months", count, new List<HistorySeries>()).Read(stats, value);

    /// <summary>Reads the game's series for one range, oldest first, and adds them to the answer.</summary>
    private sealed class SeriesReader
    {
        private readonly string _range;
        private readonly int _count;
        private readonly List<HistorySeries> _series;

        public SeriesReader(string range, int count, List<HistorySeries> series)
        {
            _range = range;
            _count = count;
            _series = series;
        }

        public void Add<T>(string group, string subject, string key, string name, string unit, ItemStats<T> stats, Func<T, double> value)
        {
            AddValues(group, subject, key, name, unit, Read(stats, value));
        }

        public void AddValues(string group, string subject, string key, string name, string unit, List<double> values)
        {
            _series.Add(new HistorySeries
            {
                Id = subject.Length > 0 ? $"{group}.{subject}.{key}" : $"{group}.{key}",
                Group = group,
                Subject = subject,
                Name = name,
                Unit = unit,
                Values = values,
            });
        }

        public List<double> Read<T>(ItemStats<T> stats, Func<T, double> value)
        {
            var raw = new Lyst<T>();
            switch (_range)
            {
                case "days":
                    stats.GetLastNDays(_count, raw);
                    break;
                case "years":
                    stats.GetLastNYears(_count, raw);
                    break;
                default:
                    stats.GetLastNMonths(_count, raw);
                    break;
            }

            // The game lists newest first.
            var values = new List<double>(raw.Count);
            for (int i = raw.Count - 1; i >= 0; i--)
            {
                values.Add(Round(value(raw[i])));
            }

            return values;
        }
    }
}

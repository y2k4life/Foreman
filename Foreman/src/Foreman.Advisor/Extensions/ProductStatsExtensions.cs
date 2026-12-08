using Foreman.Application.Domain.Game;

namespace Foreman.Advisor.Extensions;

internal static class ProductStatsExtensions
{
    private static readonly ProductStat s_zero = new ProductStat();

    private static readonly Dictionary<string, ProductStat> s_none = [];

    extension(ProductStat stat)
    {
        /// <summary>
        /// The flow in a period (the game's array is ordered like <see cref="Period"/>), or the amount now for a level
        /// series.
        /// </summary>
        public double In(Period period) => !stat.IsFlow ? stat.Level : (int)period < stat.Flow.Count ? stat.Flow[(int)period] : 0;
    }

    extension(IReadOnlyDictionary<string, ProductStat> series)
    {
        /// <summary>One series in a period; 0 when the game did not send it.</summary>
        public double Get(string name, Period period) => series.GetValueOrDefault(name, s_zero).In(period);

        /// <summary>A level series (stored): the amount now.</summary>
        public double Level(string name) => series.GetValueOrDefault(name, s_zero).In(Period.ThisMonth);
    }

    extension(ProductStatsResponse stats)
    {
        /// <summary>The series of one product; empty when the game did not send it.</summary>
        public IReadOnlyDictionary<string, ProductStat> Of(string productId) =>
            stats.Products.GetValueOrDefault(productId) ?? s_none;
    }

    extension(Period period)
    {
        /// <summary>The name the game uses in its query strings, e.g. <c>lastMonth</c>.</summary>
        public string QueryName => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(period.ToString());
    }
}

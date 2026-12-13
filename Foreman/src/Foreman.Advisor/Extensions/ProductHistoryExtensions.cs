using Foreman.Application.Domain.Game;
using Foreman.Application.Trends;

namespace Foreman.Advisor.Extensions;

internal static class ProductHistoryExtensions
{
    extension(ProductHistoryResponse history)
    {
        /// <summary>
        /// The finished points of one series, oldest first. The last value is the period in progress and is left
        /// out; nulls (before the game recorded anything) are skipped.
        /// </summary>
        public List<double> Points(string productId, string series)
        {
            List<long?> values = history.Products.GetValueOrDefault(productId)?.GetValueOrDefault(series) ?? [];
            return values.Take(Math.Max(0, values.Count - 1)).OfType<long>().Select(value => (double)value).ToList();
        }

        /// <summary>The trend of one product (made, used and stored); null without enough history.</summary>
        public Trend? TrendOf(string productId) =>
            Trend.OfFlows(history.Points(productId, "produced"), history.Points(productId, "consumed"), history.Points(productId, "stored"));

        /// <summary>Made minus used for each finished minute.</summary>
        public List<double> NetPoints(string productId)
        {
            List<double> made = history.Points(productId, "produced");
            List<double> used = history.Points(productId, "consumed");
            int count = Math.Min(made.Count, used.Count);
            return Enumerable.Range(0, count).Select(i => made[made.Count - count + i] - used[used.Count - count + i]).ToList();
        }
    }
}

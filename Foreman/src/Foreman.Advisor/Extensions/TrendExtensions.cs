using Foreman.Application.Trends;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor.Extensions;

/// <summary>The Advisor's text for a <see cref="Trend"/> (the numbers live in Foreman.Application).</summary>
internal static class TrendExtensions
{
    extension(Trend trend)
    {
        /// <summary>One line: the change found, average and current net flow, better or worse, and when the stock empties.</summary>
        public string Describe(double stored)
        {
            string since = trend.ChangedMonthsAgo is int ago
                ? $"{(trend.ChangedSide is { } side ? side + " " : "")}changed {ago} min ago (made − used averaged {Signed(trend.MeanBefore ?? 0)}/min before)"
                : $"no change in the last {trend.N} min";
            if (trend.Recent)
            {
                return $"trend: {since}; since then {Signed(trend.Mean)}/min, too few minutes to confirm it"
                    + (trend.WarningMonthsToEmpty(stored) is double r
                        ? $". NOT CONFIRMED YET: if it holds, the stock {Fmt(stored)} is empty in ~{Fmt(r)} min"
                        : "; if it holds, the stock does not run out");
            }

            string s = $"trend: {since}; made − used averages {Signed(trend.Mean)}/min over the {trend.N} min fitted"
                + (trend.Batches >= 2 ? $" (comes in batches, {trend.Batches} in that time: averaged over whole cycles)" : "");
            if (trend.UsesStock)
            {
                s += $", but the stock itself changed {Signed(trend.StockRate ?? 0)}/min over those minutes: the flows count some of it "
                    + "outside storage (in vehicles, machines or on the way), so the forecast follows the stock";
            }
            else
            {
                s += trend.SlopeCounts
                    ? $", now {Signed(trend.Rate)}/min and getting {(trend.Slope > 0 ? "better" : "worse")} by {Fmt(Math.Abs(trend.Slope))}/min each minute"
                    : ", no real change over that time (ups and downs only)";
            }

            double? left = trend.MonthsToEmpty(stored);
            s += left is double t ? $"; stock {Fmt(stored)} empty in ~{Fmt(t)} min if it keeps going" : "; the stock does not run out at this trend";
            if (trend.Warning is { } w)
            {
                double? wl = trend.WarningMonthsToEmpty(stored);
                s += $". POSSIBLE CHANGE {w.Months} min ago, not confirmed yet: {w.What} went from {Fmt(w.Before)} to {Fmt(w.After)}/min; "
                    + $"if it holds, made − used is {Signed(w.Rate)}/min"
                    + (wl is double x ? $" and the stock is empty in ~{Fmt(x)} min" : " and the stock does not run out");
            }

            return s;
        }
    }

    private static string Signed(double v) => (v >= 0 ? "+" : "") + Fmt(v);
}

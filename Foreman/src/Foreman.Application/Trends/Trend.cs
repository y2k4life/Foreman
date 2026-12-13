using System;
using System.Collections.Generic;
using System.Linq;

namespace Foreman.Application.Trends;

/// <summary>
/// Trend of a series of game months, oldest first, and when it runs out if it keeps going. One point is one game month
/// (a minute of play at 1x). Two uses:
/// <list type="bullet">
/// <item>Flows (<see cref="OfFlows"/>): made − used per month of a product, and when its stock is empty
/// (<see cref="MonthsToEmpty"/>).</item>
/// <item>Levels (<see cref="Of"/> on the values themselves, such as power headroom or housing room): where the level
/// goes, and when it falls to a line (<see cref="MonthsToLine"/>).</item>
/// </list>
/// The method:
/// <list type="number">
/// <item>Fitted on the net flow, not on the stock: the stock is a running total, so a line through it fits well
/// whatever happens, while the net flow per month is what moves it.</item>
/// <item>Change points first: a factory does not drift, it jumps when something is built, paused or upgraded. The
/// months are split where the mean before and after differ the most; when that difference is at least
/// <see cref="ChangeT"/> standard errors it is a change, and the search repeats on the months after it. Only the
/// months since the last change are fitted.</item>
/// <item>Slope: Theil–Sen (median of the slopes between every pair of points), so one ship load or harvest does not
/// swing it. Level: the mean, because batches are part of the real average (an import is many zero months and one
/// big one). The slope only counts when it is at least <see cref="SignificantSe"/> times its standard error.</item>
/// <item>Forecast: stock(T) = stored + rate·T + ½·slope·T² for as many months ahead as the fit looked back, then the
/// rate stays where the slope left it. A trend is not projected further than the data behind it.</item>
/// </list>
/// With fewer than <see cref="MinPoints"/> months since the last change there is no trend and no forecast: only
/// the average since the change, marked as too recent.
/// </summary>
public sealed class Trend
{
    /// <summary>Fewer points than this (since the last change) give no stable fit.</summary>
    public const int MinPoints = 8;

    /// <summary>The slope is real (not noise) from this many standard errors.</summary>
    public const double SignificantSe = 2;

    /// <summary>
    /// A jump in the mean is a change from this many standard errors. Higher than for the slope, because every split
    /// is tried and the best one is picked.
    /// </summary>
    public const double ChangeT = 3;

    /// <summary>Each side of a change needs this many points, so one batch or one odd month is not a change.</summary>
    private const int MinSegment = 5;

    /// <summary>
    /// Neighbouring months are not independent (a drain or a production run lasts several months), so n points
    /// carry the information of fewer: n·(1 − ρ)/(1 + ρ), with ρ the lag-1 autocorrelation of the residuals. Returns
    /// that factor (1 when they are independent); standard errors are divided by its square root.
    /// </summary>
    private static double EffectiveFactor(IReadOnlyList<double> residuals)
    {
        double num = 0;
        double den = 0;
        for (int i = 0; i < residuals.Count; i++)
        {
            den += residuals[i] * residuals[i];
            if (i > 0)
            {
                num += residuals[i] * residuals[i - 1];
            }
        }

        double rho = den <= 1e-12 ? 0 : Clamp(num / den, 0, 0.95);
        return (1 - rho) / (1 + rho);
    }

    private static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;

    /// <summary>Average per month since the last change (over whole batch cycles when there are some).</summary>
    public double Mean { get; private set; }

    /// <summary>Theil–Sen slope of the series: how much it changes each month.</summary>
    public double Slope { get; private set; }

    public double SlopeError { get; private set; }

    /// <summary>The series now: the line at the last point when the slope counts, else the mean.</summary>
    public double Rate { get; private set; }

    /// <summary>Months fitted (since the last change).</summary>
    public int N { get; private set; }

    /// <summary>How many months ago the last change was; null without a change.</summary>
    public int? ChangedMonthsAgo { get; private set; }

    /// <summary>Average before the last change; null without a change.</summary>
    public double? MeanBefore { get; private set; }

    /// <summary>Batches found in the fitted months; when 2 or more, <see cref="Mean"/> is over whole cycles only.</summary>
    public int Batches { get; private set; }

    /// <summary>
    /// Points in the fitted months far above the rest (loads coming in: a ship, a harvest; not a one-off use), counted
    /// even when there are too few for <see cref="Batches"/>. One load alone cannot tell the average: between two loads
    /// the series only falls.
    /// </summary>
    public int Loads { get; private set; }

    /// <summary>Too few months since the last change for a trend: <see cref="Mean"/> is only the average since then.</summary>
    public bool Recent => N < MinPoints;

    public bool SlopeCounts => !Recent && !UsesStock && (SlopeError > 0 ? Math.Abs(Slope) >= SignificantSe * SlopeError : Math.Abs(Slope) > 1e-6);

    /// <summary>Which series the last change was found in: "use", "making" or "made − used"; null without a change.</summary>
    public string? ChangedSide { get; private set; }

    /// <summary>How much the stock itself changed per month over the fitted months; null without stock history.</summary>
    public double? StockRate { get; private set; }

    /// <summary>
    /// The flows and the stock clearly disagreed over the fitted months, so <see cref="Rate"/> is the stock's own
    /// change: what runs out is the storage.
    /// </summary>
    public bool UsesStock { get; private set; }

    /// <summary>A jump in the last few months, too short to count as a change yet; null when there is none.</summary>
    public RecentShift? Warning { get; private set; }

    /// <summary>
    /// The last <see cref="Months"/> months of <see cref="What"/> ("use", "making") moved from
    /// <see cref="Before"/> to <see cref="After"/> per month; <see cref="Rate"/> is the net flow if that holds.
    /// </summary>
    public sealed class RecentShift
    {
        public int Months { get; internal set; }

        /// <summary>"use" or "making".</summary>
        public string What { get; internal set; } = "";

        public double Before { get; internal set; }

        public double After { get; internal set; }

        public double Rate { get; internal set; }
    }

    /// <summary>
    /// Months until the stock is empty if what is not confirmed yet holds: the recent shift, or the average since a
    /// change too recent for a trend. Null when that does not empty it.
    /// </summary>
    public double? WarningMonthsToEmpty(double stored) =>
        Warning is { Rate: < 0 } w ? Math.Max(0, stored) / -w.Rate
        : Recent && Mean < 0 ? Math.Max(0, stored) / -Mean
        : null;

    /// <summary>
    /// Fits points, oldest first, one per month, from the last change on: a net flow, or a level. Null with fewer
    /// than <see cref="MinPoints"/> points in all.
    /// </summary>
    public static Trend? Of(IReadOnlyList<double> all) => all.Count < MinPoints ? null : FitFrom(all, LastChange(all));

    /// <summary>
    /// Fits made and used per month (oldest first, same months). A change is looked for in made, in used and in
    /// made − used, and the latest one counts: building, pausing or upgrading changes one side, and that side is often
    /// much smoother than the difference. Then two checks: the stock's own change over the fitted months against the
    /// flows (when they clearly disagree the stock wins), and a jump in the last few months of either side that is
    /// too short to be a change yet (<see cref="Warning"/>).
    /// </summary>
    public static Trend? OfFlows(IReadOnlyList<double> made, IReadOnlyList<double> used, IReadOnlyList<double>? stored)
    {
        int n = Math.Min(made.Count, used.Count);
        if (n < MinPoints)
        {
            return null;
        }

        var m = made.Skip(made.Count - n).ToList();
        var u = used.Skip(used.Count - n).ToList();
        var net = Enumerable.Range(0, n).Select(i => m[i] - u[i]).ToList();
        var starts = new[] { (at: LastChange(net), what: "made − used"), (at: LastChange(m), what: "making"), (at: LastChange(u), what: "use") };
        var last = starts.OrderByDescending(x => x.at).First();
        Trend t = FitFrom(net, last.at);
        t.ChangedSide = last.at > 0 ? last.what : null;
        if (t.Recent)
        {
            // A change needs MinSegment months after it, so a jump only 2 to 4 months old is placed too early and its
            // average mixes in months from before. Measure the last months of each side directly instead.
            var rm = TailShift(m, 0);
            var ru = TailShift(u, 0);
            if ((rm ?? ru) is { } first)
            {
                var (months, what, before, after) = ru is { } a && (rm == null || a.t >= rm.Value.t)
                    ? (a.months, "use", a.before, a.after) : (rm!.Value.months, "making", rm.Value.before, rm.Value.after);
                double madeNow = rm?.after ?? m.Skip(n - months).Average();
                double usedNow = ru?.after ?? u.Skip(n - months).Average();
                t.Warning = new RecentShift { Months = months, What = what, Before = before, After = after, Rate = madeNow - usedNow };
            }

            return t;
        }

        int start = last.at;
        if (stored != null && stored.Count >= n)
        {
            var s = stored.Skip(stored.Count - n + start).ToList();
            double stockRate = (s[s.Count - 1] - s[0]) / Math.Max(1, s.Count - 1);
            double gap = Math.Abs(t.Mean - stockRate);
            bool disagree = gap > Math.Max(1, 0.3 * Math.Max(Math.Abs(t.Mean), Math.Abs(stockRate)));
            t.StockRate = stockRate;
            t.UsesStock = disagree;
            t.Rate = disagree ? stockRate : t.Rate;
        }

        var wm = TailShift(m, start);
        var wu = TailShift(u, start);
        if (wm != null || wu != null)
        {
            double madeAvg = m.Skip(start).Average(), usedAvg = u.Skip(start).Average();
            double change = ((wm?.after ?? madeAvg) - (wu?.after ?? usedAvg)) - (madeAvg - usedAvg);
            if (Math.Abs(change) > 1)
            {
                var shift = (wu, wm) switch
                {
                    ({ } a, null) => (a.months, "use", a.before, a.after),
                    (null, { } b) => (b.months, "making", b.before, b.after),
                    var (a, b) => a!.Value.t >= b!.Value.t ? (a.Value.months, "use", a.Value.before, a.Value.after)
                        : (b.Value.months, "making", b.Value.before, b.Value.after),
                };
                t.Warning = new RecentShift { Months = shift.Item1, What = shift.Item2, Before = shift.Item3, After = shift.Item4, Rate = t.Rate + change };
            }
        }

        return t;
    }

    /// <summary>
    /// A jump in the last 2 to <see cref="MinSegment"/> − 1 points of one series (made or used), against the points
    /// from <paramref name="start"/> before them: the biggest one that is at least <see cref="ChangeT"/> standard errors
    /// and at least 1 per month. Null when there is none.
    /// </summary>
    private static (int months, double before, double after, double t)? TailShift(IReadOnlyList<double> y, int start)
    {
        var seg = y.Skip(start).ToList();
        (int, double, double, double)? best = null;
        for (int k = 2; k < MinSegment && seg.Count - k >= MinSegment; k++)
        {
            var before = seg.Take(seg.Count - k).ToList();
            var after = seg.Skip(seg.Count - k).ToList();
            double mb = before.Average(), ma = after.Average();
            if (Math.Abs(ma - mb) < 1)
            {
                continue;
            }

            var r = before.Select(v => v - mb).ToList();
            double sd = Math.Sqrt(r.Sum(v => v * v) / Math.Max(1, r.Count - 1));
            double se = sd * Math.Sqrt(1.0 / k + 1.0 / before.Count) / Math.Sqrt(EffectiveFactor(r));
            double t = se <= 1e-9 ? double.PositiveInfinity : Math.Abs(ma - mb) / se;
            if (t >= ChangeT && (best == null || t > best.Value.Item4))
            {
                best = (k, mb, ma, t);
            }
        }

        return best;
    }

    /// <summary>Fits points from <paramref name="start"/> (the first point after the last change) on.</summary>
    private static Trend FitFrom(IReadOnlyList<double> all, int start)
    {
        var y = all.Skip(start).ToList();
        int n = y.Count;
        int? changed = start > 0 ? n : null;
        double? before = start > 0 ? all.Take(start).Average() : null;
        double mean = y.Average();
        if (n < MinPoints)
        {
            return new Trend { Mean = mean, Rate = mean, N = n, ChangedMonthsAgo = changed, MeanBefore = before };
        }

        double b = TheilSen(y, 0);
        // Level through the mean point, so batches keep their real average; with batches, the mean of whole cycles only.
        double tMean = (n + 1) / 2.0;
        int batchCount = 0;
        if (WholeCycles(y) is var (from, to, count))
        {
            mean = y.Skip(from).Take(to - from + 1).Average();
            tMean = (from + to) / 2.0 + 1;
            batchCount = count;
        }

        double a = mean - b * tMean;
        // Standard error of the slope from the scatter around the line.
        double ssRes = 0, ssT = 0, tAll = (n + 1) / 2.0;
        var res = new List<double>(n);
        for (int i = 0; i < n; i++)
        {
            double t = i + 1, r = y[i] - (a + b * t);
            res.Add(r);
            ssRes += r * r;
            ssT += (t - tAll) * (t - tAll);
        }

        double se = Math.Sqrt(ssRes / (n - 2) / ssT / EffectiveFactor(res));
        var trend = new Trend
        {
            Mean = mean, Slope = b, SlopeError = se, N = n, ChangedMonthsAgo = changed, MeanBefore = before, Batches = batchCount,
            Loads = FarPoints(y).Count(i => y[i] > Median(y.ToList())),
        };
        // The series now: the line at the last point when the slope counts, else the plain average.
        trend.Rate = trend.SlopeCounts ? a + b * n : mean;
        return trend;
    }

    /// <summary>
    /// Index of the first point after the last change in the mean, 0 when there is none. Splits at the point where
    /// the means before and after differ by the most standard errors (pooled variance); a split of at least
    /// <see cref="ChangeT"/> is a change, and the search goes on in the points after it.
    /// </summary>
    private static int LastChange(IReadOnlyList<double> y)
    {
        int start = 0;
        while (y.Count - start >= 2 * MinSegment)
        {
            int best = -1;
            double bestT = 0;
            for (int k = start + MinSegment; k <= y.Count - MinSegment; k++)
            {
                double t = SplitT(y, start, k);
                if (t > bestT)
                {
                    bestT = t;
                    best = k;
                }
            }
            // A jump only when it is clear, and when a step to a new level explains the months better than one steady
            // slope through them all: a slide is a slope, not a change.
            if (best < 0 || bestT < ChangeT || StepSquares(y, start, best) >= LineSquares(y, start))
            {
                break;
            }

            start = best;
        }

        return start;
    }

    /// <summary>Squared distances of the points from <paramref name="start"/> on to their Theil–Sen line.</summary>
    private static double LineSquares(IReadOnlyList<double> y, int start)
    {
        double[] r = Detrended(y, start);
        double mean = 0;
        for (int i = start; i < y.Count; i++)
        {
            mean += r[i];
        }

        mean /= y.Count - start;
        double ss = 0;
        for (int i = start; i < y.Count; i++)
        {
            ss += (r[i] - mean) * (r[i] - mean);
        }

        return ss;
    }

    /// <summary>Squared distances of the points from <paramref name="start"/> on to the means before and after k.</summary>
    private static double StepSquares(IReadOnlyList<double> y, int start, int k)
    {
        double m1 = Enumerable.Range(start, k - start).Average(i => y[i]);
        double m2 = Enumerable.Range(k, y.Count - k).Average(i => y[i]);
        double ss = 0;
        for (int i = start; i < y.Count; i++)
        {
            double d = y[i] - (i < k ? m1 : m2);
            ss += d * d;
        }

        return ss;
    }

    /// <summary>Median of the slopes between every pair of points from <paramref name="start"/> on.</summary>
    private static double TheilSen(IReadOnlyList<double> y, int start)
    {
        var slopes = new List<double>();
        for (int i = start; i < y.Count; i++)
        {
            for (int j = i + 1; j < y.Count; j++)
            {
                slopes.Add((y[j] - y[i]) / (j - i));
            }
        }

        return Median(slopes);
    }

    private static double Median(List<double> v)
    {
        if (v.Count == 0)
        {
            return 0;
        }

        v.Sort();
        int m = v.Count;
        return m % 2 == 1 ? v[m / 2] : (v[m / 2 - 1] + v[m / 2]) / 2;
    }

    /// <summary>The points with the Theil–Sen slope from <paramref name="start"/> on taken out (same indexes as y).</summary>
    private static double[] Detrended(IReadOnlyList<double> y, int start)
    {
        double b = TheilSen(y, start);
        var r = new double[y.Count];
        for (int i = start; i < y.Count; i++)
        {
            r[i] = y[i] - b * (i - start);
        }

        return r;
    }

    /// <summary>
    /// Batches (ship loads, harvests, a construction pulling a lot at once): points far from the median, more than 5
    /// robust standard deviations (1.4826 × the median absolute deviation), or any point off the median when nearly
    /// all are equal. With two or more, returns the whole cycles: from just after the first batch to the last batch,
    /// so the mean is not tilted by a cycle cut in half. Null when there are no batches or too few points between.
    /// </summary>
    private static (int from, int to, int count)? WholeCycles(IReadOnlyList<double> y)
    {
        List<int> batches = FarPoints(y);
        if (batches.Count < 2)
        {
            return null;
        }

        int from = batches[0] + 1;
        int to = batches[batches.Count - 1];
        return to - from + 1 >= MinPoints ? (from, to, batches.Count) : null;
    }

    /// <summary>
    /// Indexes of the points more than 5 robust standard deviations (1.4826 × the median absolute deviation) from the
    /// median, or off the median at all when nearly all points are equal.
    /// </summary>
    private static List<int> FarPoints(IReadOnlyList<double> y)
    {
        double med = Median(y.ToList());
        double mad = Median(y.Select(v => Math.Abs(v - med)).ToList());
        double limit = Math.Max(5 * 1.4826 * mad, 1e-6);
        return Enumerable.Range(0, y.Count).Where(i => Math.Abs(y[i] - med) > limit).ToList();
    }

    /// <summary>Difference of the means of [start, k) and [k, end) in standard errors.</summary>
    private static double SplitT(IReadOnlyList<double> y, int start, int k)
    {
        int n1 = k - start;
        int n2 = y.Count - k;
        double m1 = 0;
        double m2 = 0;
        for (int i = start; i < k; i++)
        {
            m1 += y[i];
        }

        for (int i = k; i < y.Count; i++)
        {
            m2 += y[i];
        }

        m1 /= n1;
        m2 /= n2;
        var res = new List<double>(n1 + n2);
        for (int i = start; i < y.Count; i++)
        {
            res.Add(y[i] - (i < k ? m1 : m2));
        }

        double ss = res.Sum(r => r * r);
        double pooled = ss / Math.Max(1, n1 + n2 - 2);
        double se = Math.Sqrt(pooled * (1.0 / n1 + 1.0 / n2) / EffectiveFactor(res));
        double diff = Math.Abs(m2 - m1);
        // Both sides perfectly flat: any difference is a change.
        return se <= 1e-9 ? (diff > 1e-6 ? double.PositiveInfinity : 0) : diff / se;
    }

    /// <summary>
    /// Months until the stock reaches zero if the net flow keeps going; null when it does not run out, or when the
    /// last change is too recent for a forecast. The slope is used for <see cref="N"/> months ahead (as far as the fit
    /// looked back), then the rate stays where the slope left it.
    /// </summary>
    public double? MonthsToEmpty(double stored)
    {
        if (Recent)
        {
            return null;
        }

        if (stored <= 0)
        {
            return Rate < 0 ? 0 : null;
        }

        double s = SlopeCounts ? Slope : 0;
        if (Math.Abs(s) < 1e-9)
        {
            return Rate < 0 ? stored / -Rate : null;
        }
        // Within the horizon: stored + Rate·T + ½·s·T² = 0 for the first T in (0, N].
        double horizon = N;
        double disc = Rate * Rate - 2 * s * stored;
        if (disc >= 0)
        {
            double sq = Math.Sqrt(disc);
            var roots = new[] { (-Rate - sq) / s, (-Rate + sq) / s }.Where(t => t > 0 && t <= horizon).ToList();
            if (roots.Count > 0)
            {
                return roots.Min();
            }
        }
        // After the horizon: a straight line at the rate the slope reached.
        double stockAt = stored + Rate * horizon + 0.5 * s * horizon * horizon;
        double rateAt = Rate + s * horizon;
        return rateAt < 0 ? horizon + stockAt / -rateAt : null;
    }

    /// <summary>
    /// For a level series (fitted with <see cref="Of"/> on the values, such as power headroom or housing room): months
    /// until it falls from <paramref name="now"/> to <paramref name="line"/> if it keeps falling at the slope. The level
    /// is to the slope what a stock is to its net flow, so the slope keeps going (as the rate does after the horizon in
    /// <see cref="MonthsToEmpty"/>). 0 when it is at or below the line already; null when the trend is too recent, the
    /// slope does not count, or it is not falling.
    /// </summary>
    public double? MonthsToLine(double now, double line)
    {
        if (now <= line)
        {
            return 0;
        }

        if (Recent || !SlopeCounts || Slope >= 0)
        {
            return null;
        }

        return (now - line) / -Slope;
    }

    /// <summary>
    /// The next <paramref name="months"/> values of the series if the trend keeps going, for charts: from the series
    /// now (<see cref="Rate"/>), changing by the slope each month while it counts and for at most <see cref="N"/> months
    /// (no further than the data behind it), then flat. Flat at <see cref="Mean"/> when the slope does not count. Empty
    /// when the trend is too recent.
    /// </summary>
    public IReadOnlyList<double> Project(int months)
    {
        if (Recent || months <= 0)
        {
            return Array.Empty<double>();
        }

        double s = SlopeCounts ? Slope : 0;
        var values = new double[months];
        for (int k = 1; k <= months; k++)
        {
            values[k - 1] = Rate + s * Math.Min(k, N);
        }

        return values;
    }
}

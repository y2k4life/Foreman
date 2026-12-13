// Trend of a product's net flow (made − used) per game minute, and when its stock runs out if it keeps going.
//
// A port of Foreman/src/Foreman.Application/Trends/Trend.cs, which is the reference: both are checked against the
// shared cases in shared/trend-cases.json (trend.test.ts here, TrendCasesTests.cs there). Change the method there
// first, regenerate the cases with UPDATE_TREND_CASES=1, then follow here until both tests pass. No imports, so the
// test runs straight under Node.
//
// 1. Fitted on the net flow, not on the stock: the stock is a running total, so a line through it fits well whatever
//    happens, while the net flow per minute is what moves it.
// 2. Change points first, in made, in used and in made − used; the latest counts. A factory does not drift, it jumps
//    when something is built, paused or upgraded. A jump counts when the means before and after differ by at least
//    CHANGE_T standard errors and a step explains the minutes better than one steady slope.
// 3. Slope: Theil–Sen (median of the pairwise slopes), so one ship load or harvest does not swing it. Level: the mean
//    over whole batch cycles. The slope counts from SIGNIFICANT_SE standard errors. Neighbouring minutes are not
//    independent, so standard errors use the effective number of minutes (lag-1 autocorrelation).
// 4. The stock's own change is checked against the flows; when they clearly disagree the stock wins.
// 5. Forecast: stock(T) = stored + rate·T + ½·slope·T² for as many minutes ahead as the fit looked back, then the rate
//    stays where the slope left it. A jump in the last few minutes, too short to count yet, is a warning.

export const MIN_POINTS = 8
export const SIGNIFICANT_SE = 2
export const CHANGE_T = 3
const MIN_SEGMENT = 5

export type ChangedSide = "made − used" | "making" | "use"

/** The last `minutes` minutes of `what` moved from `before` to `after` per minute; `rate` is the net flow if that holds. */
export type RecentShift = { minutes: number; what: "use" | "making"; before: number; after: number; rate: number }

export type Trend = {
  /** Mean net flow per minute over the fitted minutes (over whole cycles when it comes in batches). */
  mean: number
  slope: number
  slopeError: number
  /** Net flow now: the line at the last point when the slope counts, the stock's change when it wins, else the mean. */
  rate: number
  /** Minutes fitted: since the last change, or the whole history. */
  n: number
  changedMinutesAgo: number | null
  changedSide: ChangedSide | null
  /** Mean net flow before the last change. */
  meanBefore: number | null
  batches: number
  /** Points far above the median: deliveries. */
  loads: number
  stockRate: number | null
  usesStock: boolean
  warning: RecentShift | null
}

const sum = (v: readonly number[]) => v.reduce((s, x) => s + x, 0)
const average = (v: readonly number[]) => sum(v) / v.length

function median(v: number[]): number {
  if (v.length === 0) return 0
  v.sort((a, b) => a - b)
  const m = v.length
  return m % 2 === 1 ? v[Math.floor(m / 2)] : (v[m / 2 - 1] + v[m / 2]) / 2
}

/** n points carry the information of n·(1 − ρ)/(1 + ρ); returns that factor, ρ the lag-1 autocorrelation. */
function effectiveFactor(residuals: readonly number[]): number {
  let num = 0
  let den = 0
  for (let i = 0; i < residuals.length; i++) {
    den += residuals[i] * residuals[i]
    if (i > 0) num += residuals[i] * residuals[i - 1]
  }
  const rho = den <= 1e-12 ? 0 : Math.min(Math.max(num / den, 0), 0.95)
  return (1 - rho) / (1 + rho)
}

/** Too few minutes since the last change for a trend: `mean` is only the average since then. */
export const isRecent = (t: Trend) => t.n < MIN_POINTS

export function slopeCounts(t: Trend): boolean {
  if (isRecent(t) || t.usesStock) return false
  return t.slopeError > 0 ? Math.abs(t.slope) >= SIGNIFICANT_SE * t.slopeError : Math.abs(t.slope) > 1e-6
}

function theilSen(y: readonly number[], start: number): number {
  const slopes: number[] = []
  for (let i = start; i < y.length; i++) {
    for (let j = i + 1; j < y.length; j++) slopes.push((y[j] - y[i]) / (j - i))
  }
  return median(slopes)
}

function detrended(y: readonly number[], start: number): number[] {
  const b = theilSen(y, start)
  const r = new Array<number>(y.length).fill(0)
  for (let i = start; i < y.length; i++) r[i] = y[i] - b * (i - start)
  return r
}

function lineSquares(y: readonly number[], start: number): number {
  const r = detrended(y, start)
  let mean = 0
  for (let i = start; i < y.length; i++) mean += r[i]
  mean /= y.length - start
  let ss = 0
  for (let i = start; i < y.length; i++) ss += (r[i] - mean) * (r[i] - mean)
  return ss
}

function stepSquares(y: readonly number[], start: number, k: number): number {
  const m1 = average(y.slice(start, k))
  const m2 = average(y.slice(k))
  let ss = 0
  for (let i = start; i < y.length; i++) {
    const d = y[i] - (i < k ? m1 : m2)
    ss += d * d
  }
  return ss
}

/** Difference of the means of [start, k) and [k, end) in standard errors. */
function splitT(y: readonly number[], start: number, k: number): number {
  const n1 = k - start
  const n2 = y.length - k
  let m1 = 0
  let m2 = 0
  for (let i = start; i < k; i++) m1 += y[i]
  for (let i = k; i < y.length; i++) m2 += y[i]
  m1 /= n1
  m2 /= n2
  const res: number[] = []
  for (let i = start; i < y.length; i++) res.push(y[i] - (i < k ? m1 : m2))
  const ss = sum(res.map((r) => r * r))
  const pooled = ss / Math.max(1, n1 + n2 - 2)
  const se = Math.sqrt((pooled * (1 / n1 + 1 / n2)) / effectiveFactor(res))
  const diff = Math.abs(m2 - m1)
  return se <= 1e-9 ? (diff > 1e-6 ? Infinity : 0) : diff / se
}

/** Index of the first point after the last change in the mean, 0 when there is none. */
function lastChange(y: readonly number[]): number {
  let start = 0
  while (y.length - start >= 2 * MIN_SEGMENT) {
    let best = -1
    let bestT = 0
    for (let k = start + MIN_SEGMENT; k <= y.length - MIN_SEGMENT; k++) {
      const t = splitT(y, start, k)
      if (t > bestT) {
        bestT = t
        best = k
      }
    }
    if (best < 0 || bestT < CHANGE_T || stepSquares(y, start, best) >= lineSquares(y, start)) break
    start = best
  }
  return start
}

/** Indexes of the points far from the median (median ± 5 robust standard deviations). */
function farPoints(y: readonly number[]): number[] {
  const med = median([...y])
  const mad = median(y.map((v) => Math.abs(v - med)))
  const limit = Math.max(5 * 1.4826 * mad, 1e-6)
  return y.map((v, i) => (Math.abs(v - med) > limit ? i : -1)).filter((i) => i >= 0)
}

/** Batches (points far from the median); with two or more, the whole cycles from just after the first to the last. */
function wholeCycles(y: readonly number[]): { from: number; to: number; count: number } | null {
  const batches = farPoints(y)
  if (batches.length < 2) return null
  const from = batches[0] + 1
  const to = batches[batches.length - 1]
  return to - from + 1 >= MIN_POINTS ? { from, to, count: batches.length } : null
}

/** A jump in the last 2 to MIN_SEGMENT − 1 points of one series against the points from `start` before them. */
function tailShift(y: readonly number[], start: number): { minutes: number; before: number; after: number; t: number } | null {
  const seg = y.slice(start)
  let best: { minutes: number; before: number; after: number; t: number } | null = null
  for (let k = 2; k < MIN_SEGMENT && seg.length - k >= MIN_SEGMENT; k++) {
    const before = seg.slice(0, seg.length - k)
    const after = seg.slice(seg.length - k)
    const mb = average(before)
    const ma = average(after)
    if (Math.abs(ma - mb) < 1) continue
    const r = before.map((v) => v - mb)
    const sd = Math.sqrt(sum(r.map((v) => v * v)) / Math.max(1, r.length - 1))
    const se = (sd * Math.sqrt(1 / k + 1 / before.length)) / Math.sqrt(effectiveFactor(r))
    const t = se <= 1e-9 ? Infinity : Math.abs(ma - mb) / se
    if (t >= CHANGE_T && (best === null || t > best.t)) best = { minutes: k, before: mb, after: ma, t }
  }
  return best
}

function fitFrom(all: readonly number[], start: number): Trend {
  const y = all.slice(start)
  const n = y.length
  const base = {
    n,
    changedMinutesAgo: start > 0 ? n : null,
    changedSide: null,
    meanBefore: start > 0 ? average(all.slice(0, start)) : null,
    stockRate: null,
    usesStock: false,
    warning: null,
  }
  let mean = average(y)
  if (n < MIN_POINTS) return { ...base, mean, slope: 0, slopeError: 0, rate: mean, batches: 0, loads: 0 }
  const b = theilSen(y, 0)
  let tMean = (n + 1) / 2
  let batches = 0
  const cycles = wholeCycles(y)
  if (cycles) {
    mean = average(y.slice(cycles.from, cycles.to + 1))
    tMean = (cycles.from + cycles.to) / 2 + 1
    batches = cycles.count
  }
  const a = mean - b * tMean
  const tAll = (n + 1) / 2
  let ssRes = 0
  let ssT = 0
  const res: number[] = []
  for (let i = 0; i < n; i++) {
    const t = i + 1
    const r = y[i] - (a + b * t)
    res.push(r)
    ssRes += r * r
    ssT += (t - tAll) * (t - tAll)
  }
  const se = Math.sqrt(ssRes / (n - 2) / ssT / effectiveFactor(res))
  const med = median([...y])
  const loads = farPoints(y).filter((i) => y[i] > med).length
  const trend: Trend = { ...base, mean, slope: b, slopeError: se, rate: 0, batches, loads }
  return { ...trend, rate: slopeCounts(trend) ? a + b * n : mean }
}

/** Fits a net flow series (one point per minute, oldest first) from its last change on; null with too few points. */
export function trendOf(net: readonly number[]): Trend | null {
  return net.length < MIN_POINTS ? null : fitFrom(net, lastChange(net))
}

/**
 * Fits made and used per minute (same minutes, oldest first), with the stock per minute when known. Null with
 * fewer than MIN_POINTS minutes.
 */
export function trendOfFlows(made: readonly number[], used: readonly number[], stored: readonly number[] | null): Trend | null {
  const n = Math.min(made.length, used.length)
  if (n < MIN_POINTS) return null
  const m = made.slice(made.length - n)
  const u = used.slice(used.length - n)
  const net = m.map((v, i) => v - u[i])
  // The latest change wins; on a tie the first of these (same order as Trend.cs).
  const starts: { at: number; what: ChangedSide }[] = [
    { at: lastChange(net), what: "made − used" },
    { at: lastChange(m), what: "making" },
    { at: lastChange(u), what: "use" },
  ]
  const last = starts.reduce((best, s) => (s.at > best.at ? s : best))
  let t: Trend = { ...fitFrom(net, last.at), changedSide: last.at > 0 ? last.what : null }
  if (isRecent(t)) {
    const rm = tailShift(m, 0)
    const ru = tailShift(u, 0)
    if (rm || ru) {
      const useSide = ru !== null && (rm === null || ru.t >= rm.t)
      const pick = useSide ? ru! : rm!
      const madeNow = rm?.after ?? average(m.slice(n - pick.minutes))
      const usedNow = ru?.after ?? average(u.slice(n - pick.minutes))
      t = { ...t, warning: { minutes: pick.minutes, what: useSide ? "use" : "making", before: pick.before, after: pick.after, rate: madeNow - usedNow } }
    }
    return t
  }
  const start = last.at
  if (stored && stored.length >= n) {
    const s = stored.slice(stored.length - n + start)
    const stockRate = (s[s.length - 1] - s[0]) / Math.max(1, s.length - 1)
    const gap = Math.abs(t.mean - stockRate)
    const disagree = gap > Math.max(1, 0.3 * Math.max(Math.abs(t.mean), Math.abs(stockRate)))
    t = { ...t, stockRate, usesStock: disagree, rate: disagree ? stockRate : t.rate }
  }
  const wm = tailShift(m, start)
  const wu = tailShift(u, start)
  if (wm || wu) {
    const madeAvg = average(m.slice(start))
    const usedAvg = average(u.slice(start))
    const change = (wm?.after ?? madeAvg) - (wu?.after ?? usedAvg) - (madeAvg - usedAvg)
    if (Math.abs(change) > 1) {
      const useSide = wu !== null && (wm === null || wu.t >= wm.t)
      const pick = useSide ? wu! : wm!
      t = { ...t, warning: { minutes: pick.minutes, what: useSide ? "use" : "making", before: pick.before, after: pick.after, rate: t.rate + change } }
    }
  }
  return t
}

/**
 * Minutes until the stock is empty if the trend keeps going; null when it does not run out, or when the last change
 * is too recent. The slope counts for `n` minutes ahead, then the rate stays where it left it.
 */
export function minutesToEmpty(t: Trend, stored: number): number | null {
  if (isRecent(t)) return null
  if (stored <= 0) return t.rate < 0 ? 0 : null
  const s = slopeCounts(t) ? t.slope : 0
  if (Math.abs(s) < 1e-9) return t.rate < 0 ? stored / -t.rate : null
  const horizon = t.n
  const disc = t.rate * t.rate - 2 * s * stored
  if (disc >= 0) {
    const sq = Math.sqrt(disc)
    const roots = [(-t.rate - sq) / s, (-t.rate + sq) / s].filter((x) => x > 0 && x <= horizon)
    if (roots.length > 0) return Math.min(...roots)
  }
  const stockAt = stored + t.rate * horizon + 0.5 * s * horizon * horizon
  const rateAt = t.rate + s * horizon
  return rateAt < 0 ? horizon + stockAt / -rateAt : null
}

/** Minutes until empty if what is not confirmed yet holds: the recent shift, or the average since a too-recent change. */
export function warningMinutesToEmpty(t: Trend, stored: number): number | null {
  if (t.warning && t.warning.rate < 0) return Math.max(0, stored) / -t.warning.rate
  if (isRecent(t) && t.mean < 0) return Math.max(0, stored) / -t.mean
  return null
}

/** Soonest the stock empties: the forecast, or the unconfirmed warning when that is sooner; null when neither does. */
export function soonestEmpty(t: Trend, stored: number): { minutes: number; confirmed: boolean } | null {
  const forecast = minutesToEmpty(t, stored)
  const warning = warningMinutesToEmpty(t, stored)
  if (warning !== null && (forecast === null || warning < forecast)) return { minutes: warning, confirmed: false }
  return forecast !== null ? { minutes: forecast, confirmed: true } : null
}

/** Finished points of one series of a /products/history answer: the minute in progress is left out, nulls skipped. */
export function historyPoints(series: readonly (number | null)[] | undefined): number[] {
  if (!series) return []
  return series.slice(0, -1).filter((x): x is number => x !== null)
}

/** Game minutes of history the trend reads (as check_base): room for enough minutes after a recent change. */
export const TREND_MINUTES = 48

/** Query string for the history a trend needs. */
export const TREND_QUERY = `count=${TREND_MINUTES}&series=produced,consumed,stored`

type HistoryLike = { products: Record<string, Record<string, readonly (number | null)[] | undefined>> }

/** The trend of every product in a /products/history answer read with TREND_QUERY. */
export function trendsOfHistory(history: HistoryLike): Record<string, Trend> {
  const out: Record<string, Trend> = {}
  for (const [id, series] of Object.entries(history.products)) {
    const stored = historyPoints(series.stored)
    const t = trendOfFlows(historyPoints(series.produced), historyPoints(series.consumed), stored.length ? stored : null)
    if (t) out[id] = t
  }
  return out
}

/** Made − used for each finished minute of one product, oldest first. */
export function netPoints(series: Record<string, readonly (number | null)[] | undefined> | undefined): number[] {
  const made = historyPoints(series?.produced)
  const used = historyPoints(series?.consumed)
  const n = Math.min(made.length, used.length)
  return Array.from({ length: n }, (_, i) => made[made.length - n + i] - used[used.length - n + i])
}

const signed = (v: number) => `${v >= 0 ? "+" : ""}${Math.round(v * 100) / 100}`
const round = (v: number) => `${Math.round(v * 100) / 100}`

/** One plain-language sentence on the trend, like the trend line of check_base. */
export function describeTrend(t: Trend, stored: number): string {
  const since =
    t.changedMinutesAgo !== null
      ? `${t.changedSide ? `${t.changedSide} ` : ""}changed ${t.changedMinutesAgo} min ago (made − used was ${signed(t.meanBefore ?? 0)}/min before)`
      : `No change in the last ${t.n} min`
  if (isRecent(t)) {
    const w = warningMinutesToEmpty(t, stored)
    return `${since}; ${signed(t.mean)}/min since then, too few minutes to confirm. ${w !== null ? `If it holds, the stock is empty in about ${Math.round(w)} min.` : "If it holds, it does not run out."}`
  }
  let s = `${since}; made − used averages ${signed(t.mean)}/min over ${t.n} min${t.batches >= 2 ? ` (${t.batches} batches, averaged over whole cycles)` : ""}`
  if (t.usesStock) s += `, but the stock itself changed ${signed(t.stockRate ?? 0)}/min, so the forecast follows the stock`
  else if (slopeCounts(t)) s += `, now ${signed(t.rate)}/min and getting ${t.slope > 0 ? "better" : "worse"} by ${round(Math.abs(t.slope))}/min each minute`
  const left = minutesToEmpty(t, stored)
  s += left !== null ? `. Empty in about ${Math.round(left)} min if it keeps going.` : ". It does not run out at this trend."
  if (t.warning) {
    const w = warningMinutesToEmpty(t, stored)
    s += ` Not confirmed yet: ${t.warning.what} went from ${round(t.warning.before)} to ${round(t.warning.after)}/min ${t.warning.minutes} min ago${w !== null ? `; if it holds, empty in about ${Math.round(w)} min` : ""}.`
  }
  return s
}

/**
 * The next `periods` values if the trend keeps going, for charts: from the series now (`rate`), changing by the slope
 * each period while it counts and for at most `n` periods (no further than the data behind it), then flat. Empty when
 * too recent. Same as Trend.Project in C#.
 */
export function project(t: Trend, periods: number): number[] {
  if (isRecent(t) || periods <= 0) return []
  const s = slopeCounts(t) ? t.slope : 0
  return Array.from({ length: periods }, (_, i) => t.rate + s * Math.min(i + 1, t.n))
}

/** The most periods a chart forecast goes ahead. */
export const MAX_FORECAST = 24

/**
 * The dotted line of a chart: the next `periods` values of a series (oldest first). Empty when it is too short or has a
 * single load far above the rest (one delivery is not a rate); never below 0. Same as Forecast.Of in C#.
 */
export function forecastOf(values: readonly number[], periods: number): number[] {
  if (periods <= 0) return []
  const t = trendOf(values)
  if (!t || t.loads === 1 || (t.batches > 0 && t.loads < 2)) return []
  return project(t, Math.min(periods, MAX_FORECAST)).map((v) => Math.max(0, v))
}

/** The fitted line over the last `t.n` points (for a chart): its value at each of them, oldest first. */
export function fittedLine(t: Trend): number[] {
  if (isRecent(t)) return Array.from({ length: t.n }, () => t.mean)
  const s = slopeCounts(t) ? t.slope : 0
  // The line passes through the rate at the last point.
  return Array.from({ length: t.n }, (_, i) => t.rate - s * (t.n - 1 - i))
}

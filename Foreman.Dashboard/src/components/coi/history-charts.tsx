"use client"

import Link from "next/link"
import { useMemo, useState } from "react"
import { CartesianGrid, Line, LineChart, ReferenceArea, ReferenceLine, XAxis, YAxis } from "recharts"
import { ChevronRightIcon } from "lucide-react"

import { Button } from "@/components/ui/button"
import { Card, CardAction, CardContent, CardDescription, CardFooter, CardHeader, CardTitle } from "@/components/ui/card"
import { Label } from "@/components/ui/label"
import { Switch } from "@/components/ui/switch"
import { ChartContainer, ChartLegend, ChartLegendContent, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useVitalsHistory } from "@/hooks/use-coi"
import { fmt } from "@/lib/coi/derive"
import type { GameDay, History, HistoryRange, HistorySeries } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { LiveState } from "./live-state"
import { Verdict } from "./status"

/** What a line stands for: what comes in (slot 1), what goes out (slot 2), or a limit (dashed, neutral). */
type Kind = "supply" | "demand" | "limit"

const COLORS: Record<Kind, string> = {
  supply: "var(--chart-1)",
  demand: "var(--chart-2)",
  limit: "var(--muted-foreground)",
}

/** `forecast`: the next periods if the trend keeps going (dotted), already scaled like `values`. */
type Trace = { key: string; label: string; kind: Kind; values: (number | null)[]; forecast?: number[] }

/** The data key of a trace's forecast line. */
const forecastKey = (key: string) => `${key}Forecast`

/** One chart: a few lines on one axis, with the periods where demand was above supply shaded. */
type ChartSpec = {
  id: string
  title: string
  description: string
  unit: string
  traces: Trace[]
  /** What a shaded period means, e.g. "used more than made"; no shading without it. */
  short?: string
  /** The value that sums the chart up for a card headline, e.g. made − used last month. */
  headline?: { value: string; caption: string }
  percent?: boolean
}

/** `forecast`: periods drawn ahead (none for days: too noisy). */
const RANGES: { value: string; label: string; range: HistoryRange; count: number; period: string; forecast: number }[] = [
  { value: "days", label: "120 days", range: "days", count: 120, period: "day", forecast: 0 },
  { value: "months", label: "12 months", range: "months", count: 12, period: "month", forecast: 6 },
  { value: "decade", label: "10 years", range: "months", count: 120, period: "month", forecast: 12 },
  { value: "years", label: "All years", range: "years", count: 100, period: "year", forecast: 5 },
]

const DAYS_PER_MONTH = 30
const MONTHS_PER_YEAR = 12

/** The game date of the period `back` steps before now (1 = the newest full period). */
function periodDate(now: GameDay, range: HistoryRange, back: number): { axis: string; full: string } {
  if (range === "years") {
    const year = now.year - back
    return { axis: `Y${year}`, full: `Year ${year}` }
  }
  if (range === "months") {
    const index = (now.year - 1) * MONTHS_PER_YEAR + (now.month - 1) - back
    const year = Math.floor(index / MONTHS_PER_YEAR) + 1
    const month = (index % MONTHS_PER_YEAR) + 1
    return { axis: `Y${year} M${month}`, full: `Year ${year}, month ${month}` }
  }
  const index = ((now.year - 1) * MONTHS_PER_YEAR + (now.month - 1)) * DAYS_PER_MONTH + (now.day - 1) - back
  const day = (index % DAYS_PER_MONTH) + 1
  const months = Math.floor(index / DAYS_PER_MONTH)
  const month = (months % MONTHS_PER_YEAR) + 1
  const year = Math.floor(months / MONTHS_PER_YEAR) + 1
  return { axis: `M${month} D${day}`, full: `Year ${year}, month ${month}, day ${day}` }
}

const scaled = (v: number, scale: number) => Math.round((v / scale) * 10) / 10

/** Pads every trace at the start so they all end at the newest period (a series that started later is shorter). */
function aligned(series: HistorySeries | undefined, length: number, scale = 1): (number | null)[] {
  const values = series?.values ?? []
  return Array.from({ length }, (_, i) => {
    const index = i - (length - values.length)
    return index >= 0 ? scaled(values[index], scale) : null
  })
}

/** A trace from a series: its values padded to `length` and its forecast, both in the chart's unit. */
function trace(key: string, label: string, kind: Kind, series: HistorySeries | undefined, length: number, scale = 1): Trace {
  const forecast = series?.forecast?.map((v) => scaled(v, scale))
  return { key, label, kind, values: aligned(series, length, scale), ...(forecast?.length ? { forecast } : {}) }
}

const signed = (v: number, digits = 1) => `${v >= 0 ? "+" : ""}${fmt(v, digits)}`

/** The last value where both traces have data, and the periods where demand was above supply. */
function balance(supply: Trace, demand: Trace) {
  const short: number[] = []
  let last: number | null = null
  supply.values.forEach((s, i) => {
    const d = demand.values[i]
    if (s === null || d === null) return
    if (d > s + 1e-6) short.push(i)
    last = s - d
  })
  return { short, last }
}

/** Turns the game's series into the charts the death-spiral rows need, in vitals order. */
function chartsOf(history: History, period: string): { main: ChartSpec[]; maintenance: ChartSpec[]; needs: ChartSpec[] } {
  const length = Math.max(0, ...history.series.map((s) => s.values.length))
  const find = (id: string) => history.series.find((s) => s.id === id)
  const main: ChartSpec[] = []
  const maintenance: ChartSpec[] = []

  const withHeadline = (spec: ChartSpec, unit: string): ChartSpec => {
    const supply = spec.traces.find((t) => t.kind === "supply")
    const demand = spec.traces.find((t) => t.kind === "demand")
    if (!supply || !demand) return spec
    const { short, last } = balance(supply, demand)
    return {
      ...spec,
      headline: last === null ? undefined : { value: `${signed(last)}${unit}`, caption: `${supply.label} − ${demand.label.toLowerCase()} last ${period}` },
      short: spec.short && `${spec.short} in ${short.length} of ${length} ${period}s`,
    }
  }

  if (find("power.capacity")) {
    main.push(
      withHeadline(
        {
          id: "power",
          title: "Power",
          description: `Average capacity against average use per ${period}, in MW. Use near capacity leaves no room for the spikes the Power page shows.`,
          unit: "MW",
          traces: [
            trace("capacity", "Capacity", "supply", find("power.capacity"), length, 1000),
            trace("used", "Used", "demand", find("power.consumed"), length, 1000),
          ],
          short: "Used more than capacity",
        },
        " MW",
      ),
    )
  }

  const tiers = [...new Set(history.series.filter((s) => s.group === "maintenance").map((s) => s.subject))]
  for (const tier of tiers) {
    const produced = find(`maintenance.${tier}.produced`)
    const name = produced?.name.replace(/ produced$/, "") ?? tier
    maintenance.push(
      withHeadline(
        {
          id: `${tier}-flow`,
          title: name,
          description: `Produced against used per ${period}. Months below use drain the depots' stock.`,
          unit: "",
          traces: [
            trace("produced", "Produced", "supply", produced, length),
            trace("used", "Used", "demand", find(`maintenance.${tier}.consumed`), length),
          ],
          short: "Used more than produced",
        },
        "",
      ),
      {
        id: `${tier}-stock`,
        title: `${name} stock`,
        description: `What the depots held each ${period}, against their capacity. When it reaches 0 buildings slow down.`,
        unit: "",
        traces: [
          trace("stock", "Stock", "supply", find(`maintenance.${tier}.stock`), length),
          trace("capacity", "Capacity", "limit", find(`maintenance.${tier}.capacity`), length),
        ],
      },
    )
  }

  if (find("unity.generated")) {
    main.push(
      withHeadline(
        {
          id: "unity",
          title: "Unity",
          description: `Generated against spent per ${period}. A deficit drains the stock; at 0 edicts switch off.`,
          unit: "",
          traces: [
            trace("generated", "Generated", "supply", find("unity.generated"), length),
            trace("spent", "Spent", "demand", find("unity.consumed"), length),
          ],
          short: "Spent more than generated",
        },
        "",
      ),
    )
  }

  if (find("health.generated")) {
    main.push(
      withHeadline(
        {
          id: "health",
          title: "Health",
          description: `Health gained against lost per ${period}, in %. When losses win, the population shrinks.`,
          unit: "%",
          traces: [
            trace("gained", "Gained", "supply", find("health.generated"), length),
            trace("lost", "Lost", "demand", find("health.consumed"), length),
          ],
          short: "Lost more than gained",
        },
        "%",
      ),
    )
  }

  if (find("people.population")) {
    main.push(
      withHeadline(
        {
          id: "people",
          title: "Workers",
          description: `Population against workers needed, with housing as the limit. When needed passes population, buildings stop.`,
          unit: "",
          traces: [
            trace("population", "Population", "supply", find("people.population"), length),
            trace("needed", "Needed", "demand", find("people.workersNeeded"), length),
            trace("housing", "Housing", "limit", find("people.housing"), length),
          ],
          short: "More workers needed than there are",
        },
        "",
      ),
    )
  }

  const needs = history.series
    .filter((s) => s.group === "needs")
    .map<ChartSpec>((s) => ({
      id: s.id,
      title: s.name.replace(/ met$/, ""),
      description: `% met each ${period}`,
      unit: "%",
      percent: true,
      traces: [trace("met", "Met", "supply", s, length)],
      headline: s.values.length ? { value: `${fmt(s.values.at(-1) ?? 0, 0)}%`, caption: `met last ${period}` } : undefined,
    }))

  return { main, maintenance, needs }
}

/** Periods drawn ahead of now: the longest forecast of the chart's traces, or none. */
const aheadOf = (spec: ChartSpec, forecast: boolean) => (forecast ? Math.max(0, ...spec.traces.map((t) => t.forecast?.length ?? 0)) : 0)

/**
 * One point per period, oldest first; with `forecast`, the periods ahead follow, each trace's forecast under its own key
 * and also on the last real period, so the dotted line starts where the solid one ends.
 */
function pointsOf(spec: ChartSpec, now: GameDay, range: HistoryRange, forecast = false) {
  const length = spec.traces[0]?.values.length ?? 0
  const ahead = length > 0 ? aheadOf(spec, forecast) : 0
  return Array.from({ length: length + ahead }, (_, i) => {
    const date = periodDate(now, range, length - i)
    const future = i >= length
    const point: Record<string, number | string | boolean | null> = { x: i, axis: date.axis, full: future ? `${date.full} (forecast)` : date.full, future }
    for (const t of spec.traces) {
      point[t.key] = future ? null : t.values[i]
      if (!ahead || !t.forecast) continue
      point[forecastKey(t.key)] = future ? (t.forecast[i - length] ?? null) : i === length - 1 ? t.values[i] : null
    }
    return point
  })
}

/** Consecutive periods where demand was above supply, as bands half a period wide on each side. */
function shortBands(spec: ChartSpec) {
  const supply = spec.traces.find((t) => t.kind === "supply")
  const demand = spec.traces.find((t) => t.kind === "demand")
  if (!spec.short || !supply || !demand) return []
  const bands: { from: number; to: number }[] = []
  for (const i of balance(supply, demand).short) {
    const last = bands.at(-1)
    if (last && last.to === i - 0.5) last.to = i + 0.5
    else bands.push({ from: i - 0.5, to: i + 0.5 })
  }
  return bands
}

function ShortBadge({ spec }: { spec: ChartSpec }) {
  if (!spec.short) return null
  return (
    <Verdict
      ok={shortBands(spec).length === 0}
      okText="Never short"
      badText={spec.short.replace(/^.* in /, "Short in ").replace(/ \w+s$/, "")}
      badTone="critical"
    />
  )
}

/** The chart itself: one axis, 2px lines, a crosshair tooltip with the game date, and the short periods shaded. */
function TraceChart({
  spec,
  now,
  range,
  compact = false,
  forecast = false,
}: {
  spec: ChartSpec
  now: GameDay
  range: HistoryRange
  compact?: boolean
  /** Draw each trace's forecast dotted after a "now" line. */
  forecast?: boolean
}) {
  const points = useMemo(() => pointsOf(spec, now, range, forecast), [spec, now, range, forecast])
  const bands = useMemo(() => shortBands(spec), [spec])
  const ahead = aheadOf(spec, forecast)
  const lastReal = (spec.traces[0]?.values.length ?? 0) - 1
  const config = useMemo(
    () =>
      Object.fromEntries(
        spec.traces.flatMap((t) => [
          [t.key, { label: t.label, color: COLORS[t.kind] }],
          [forecastKey(t.key), { label: `${t.label} (forecast)`, color: COLORS[t.kind] }],
        ]),
      ) satisfies ChartConfig,
    [spec],
  )
  const unit = spec.unit ? ` ${spec.unit}` : ""
  const last = spec.traces.map((t) => `${t.label} ${fmt(t.values.at(-1) ?? 0)}${unit}`).join(", ")

  if (points.length === 0) return <p className="py-6 text-center text-sm text-muted-foreground">No data for this range yet.</p>

  return (
    <ChartContainer
      config={config}
      className={cn("aspect-auto w-full", compact ? "h-28" : "h-56")}
      aria-label={`${spec.title} over ${points.length} periods; last: ${last}.${spec.short ? ` ${spec.short}.` : ""}`}
    >
      <LineChart data={points} margin={compact ? { left: 4, right: 4, top: 4, bottom: 0 } : { left: 0, right: 8, top: 8 }}>
        {!compact && <CartesianGrid vertical={false} />}
        {bands.map((b) => (
          <ReferenceArea key={b.from} x1={b.from} x2={b.to} ifOverflow="hidden" fill="var(--status-critical)" fillOpacity={0.15} strokeOpacity={0} />
        ))}
        <XAxis
          dataKey="x"
          type="number"
          domain={["dataMin", "dataMax"]}
          allowDecimals={false}
          hide={compact}
          tickLine={false}
          axisLine={false}
          tickMargin={8}
          minTickGap={40}
          tickFormatter={(v: number) => String(points[v]?.axis ?? "")}
        />
        <YAxis
          hide={compact}
          domain={spec.percent ? [0, 100] : [0, "auto"]}
          tickLine={false}
          axisLine={false}
          width={52}
          tickFormatter={(v: number) => `${fmt(v, 0)}${spec.unit === "%" ? "%" : ""}`}
        />
        <ChartTooltip
          cursor={{ strokeWidth: 1 }}
          content={<ChartTooltipContent indicator="line" labelFormatter={(_, p) => String(p?.[0]?.payload?.full ?? "")} />}
        />
        {spec.traces.map((t) => (
          <Line
            key={t.key}
            dataKey={t.key}
            type="linear"
            stroke={`var(--color-${t.key})`}
            strokeWidth={2}
            strokeDasharray={t.kind === "limit" ? "5 4" : undefined}
            dot={false}
            activeDot={{ r: 4, strokeWidth: 2, stroke: "var(--background)" }}
            connectNulls={false}
            isAnimationActive={false}
          />
        ))}
        {ahead > 0 && (
          <ReferenceLine
            x={lastReal}
            stroke="var(--muted-foreground)"
            strokeOpacity={0.6}
            label={compact ? undefined : { value: "now", position: "insideTopRight", fontSize: 11, fill: "var(--muted-foreground)" }}
          />
        )}
        {ahead > 0 &&
          spec.traces
            .filter((t) => t.forecast)
            .map((t) => (
              <Line
                key={forecastKey(t.key)}
                dataKey={forecastKey(t.key)}
                type="linear"
                stroke={`var(--color-${t.key})`}
                strokeWidth={2}
                strokeDasharray="2 3"
                dot={false}
                activeDot={{ r: 3, strokeWidth: 2, stroke: "var(--background)" }}
                legendType="none"
                connectNulls={false}
                isAnimationActive={false}
              />
            ))}
        {spec.traces.length > 1 && <ChartLegend content={<ChartLegendContent className={compact ? "pt-1" : undefined} />} />}
      </LineChart>
    </ChartContainer>
  )
}

/** The same numbers as a table, newest first: the accessible view of every chart. */
function TraceTable({ spec, now, range, forecast = false }: { spec: ChartSpec; now: GameDay; range: HistoryRange; forecast?: boolean }) {
  const points = pointsOf(spec, now, range, forecast).reverse()
  return (
    <div className="max-h-56 overflow-auto rounded-lg border">
      <Table>
        <TableHeader className="sticky top-0 bg-muted">
          <TableRow>
            <TableHead>Period</TableHead>
            {spec.traces.map((t) => (
              <TableHead key={t.key} className="text-right">
                {t.label}
              </TableHead>
            ))}
          </TableRow>
        </TableHeader>
        <TableBody>
          {points.map((p) => (
            <TableRow key={String(p.x)} className={cn(p.future && "text-muted-foreground italic")}>
              <TableCell className="text-muted-foreground">{String(p.full)}</TableCell>
              {spec.traces.map((t) => (
                <TableCell key={t.key} className="text-right tabular-nums">
                  {(p[t.key] ?? p[forecastKey(t.key)] ?? null) === null ? "–" : fmt(Number(p[t.key] ?? p[forecastKey(t.key)]))}
                </TableCell>
              ))}
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}

function ChartCard({ spec, now, range, asTable, forecast }: { spec: ChartSpec; now: GameDay; range: HistoryRange; asTable: boolean; forecast: boolean }) {
  return (
    <Card className="gap-4 shadow-none">
      <CardHeader>
        <CardTitle className="text-base">{spec.title}</CardTitle>
        <CardDescription>{spec.description}</CardDescription>
        <CardAction>
          <ShortBadge spec={spec} />
        </CardAction>
      </CardHeader>
      <CardContent>
        {asTable ? <TraceTable spec={spec} now={now} range={range} forecast={forecast} /> : <TraceChart spec={spec} now={now} range={range} forecast={forecast} />}
      </CardContent>
    </Card>
  )
}

/**
 * Vitals page: every death-spiral number over time from the game's own statistics, with a range toggle (120 days to
 * all years) and a table view of the same numbers.
 */
export function HistoryCard() {
  const [choice, setChoice] = useState("months")
  const [asTable, setAsTable] = useState(false)
  const [showForecast, setShowForecast] = useState(true)
  const selected = RANGES.find((r) => r.value === choice) ?? RANGES[1]
  const { data, error, isLoading } = useVitalsHistory(selected.range, selected.count, selected.forecast)
  const forecast = showForecast && selected.forecast > 0
  const charts = useMemo(() => (data ? chartsOf(data, selected.period) : undefined), [data, selected.period])

  return (
    <Card>
      <CardHeader>
        <CardTitle>History</CardTitle>
        <CardDescription>
          From the statistics the game records, back to the start of the save. Red bands mark the {selected.period}s where use was above supply.
          {selected.forecast > 0 && ` Dotted: the next ${selected.forecast} ${selected.period}s if the trend keeps going.`}
        </CardDescription>
        <CardAction className="flex flex-wrap justify-end gap-2">
          <ToggleGroup type="single" variant="outline" size="sm" value={choice} onValueChange={(v) => v && setChoice(v)} aria-label="Time range">
            {RANGES.map((r) => (
              <ToggleGroupItem key={r.value} value={r.value}>
                {r.label}
              </ToggleGroupItem>
            ))}
          </ToggleGroup>
          {selected.forecast > 0 && (
            <div className="flex items-center gap-2">
              <Switch id="history-forecast" checked={showForecast} onCheckedChange={setShowForecast} />
              <Label htmlFor="history-forecast" className="font-normal">
                Forecast
              </Label>
            </div>
          )}
          <ToggleGroup type="single" variant="outline" size="sm" value={asTable ? "table" : "chart"} onValueChange={(v) => v && setAsTable(v === "table")} aria-label="View">
            <ToggleGroupItem value="chart">Chart</ToggleGroupItem>
            <ToggleGroupItem value="table">Table</ToggleGroupItem>
          </ToggleGroup>
        </CardAction>
      </CardHeader>
      <CardContent>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          {data && charts && (
            <div className="flex flex-col gap-6">
              <div className="grid grid-cols-1 gap-4 @5xl/main:grid-cols-2">
                {charts.main.map((spec) => (
                  <ChartCard key={spec.id} spec={spec} now={data.now} range={data.range} asTable={asTable} forecast={forecast} />
                ))}
              </div>
              {charts.maintenance.length > 0 && (
                <section className="flex flex-col gap-3">
                  <h3 className="text-sm font-medium">Maintenance by tier</h3>
                  <div className="grid grid-cols-1 gap-4 @5xl/main:grid-cols-2">
                    {charts.maintenance.map((spec) => (
                      <ChartCard key={spec.id} spec={spec} now={data.now} range={data.range} asTable={asTable} forecast={forecast} />
                    ))}
                  </div>
                </section>
              )}
              {charts.needs.length > 0 && (
                <section className="flex flex-col gap-3">
                  <h3 className="text-sm font-medium">Needs met</h3>
                  <div className="grid grid-cols-1 gap-4 @xl/main:grid-cols-2 @5xl/main:grid-cols-4">
                    {charts.needs.map((spec) => (
                      <Card key={spec.id} className="gap-2 shadow-none">
                        <CardHeader>
                          <CardDescription>{spec.title}</CardDescription>
                          <CardTitle className="text-xl tabular-nums">{spec.headline?.value ?? "–"}</CardTitle>
                        </CardHeader>
                        <CardContent>
                          {asTable ? (
                            <TraceTable spec={spec} now={data.now} range={data.range} forecast={forecast} />
                          ) : (
                            <TraceChart spec={spec} now={data.now} range={data.range} compact forecast={forecast} />
                          )}
                        </CardContent>
                      </Card>
                    ))}
                  </div>
                </section>
              )}
            </div>
          )}
        </LiveState>
      </CardContent>
    </Card>
  )
}

/**
 * Overview: the four numbers that start a death spiral, each over the last 12 months, with last month's balance as the
 * headline. Maintenance shows the tier that was short most often.
 */
export function VitalsTrends() {
  // Same request as the Vitals page's default range, so both share one cache entry.
  const { data, error } = useVitalsHistory("months", 12, 6)
  const cards = useMemo(() => {
    if (!data) return []
    const { main, maintenance } = chartsOf(data, "month")
    const flows = maintenance.filter((m) => m.id.endsWith("-flow"))
    const worstTier = [...flows].sort((a, b) => shortBands(b).length - shortBands(a).length)[0]
    return [main.find((c) => c.id === "power"), worstTier, main.find((c) => c.id === "unity"), main.find((c) => c.id === "people")].filter(
      (c): c is ChartSpec => !!c,
    )
  }, [data])

  if (error && !data) return null // the Vitals card above already says what is wrong
  return (
    <div className="grid grid-cols-1 gap-4 px-4 lg:px-6 @xl/main:grid-cols-2 @5xl/main:grid-cols-4">
      {cards.map((spec) => (
        <Card key={spec.id} className="gap-3 @container/card">
          <CardHeader>
            <CardDescription className="line-clamp-1">{spec.title} · 12 months</CardDescription>
            <CardTitle className="text-2xl font-semibold tabular-nums">{spec.headline?.value ?? "–"}</CardTitle>
            <CardAction>
              <ShortBadge spec={spec} />
            </CardAction>
          </CardHeader>
          <CardContent>{data && <TraceChart spec={spec} now={data.now} range={data.range} compact forecast />}</CardContent>
          <CardFooter className="justify-between text-sm text-muted-foreground">
            <span className="line-clamp-1">{spec.headline?.caption}</span>
            <Button asChild variant="ghost" size="sm" className="-mr-2 text-muted-foreground">
              <Link href="/vitals" aria-label={`${spec.title} history`}>
                History
                <ChevronRightIcon />
              </Link>
            </Button>
          </CardFooter>
        </Card>
      ))}
    </div>
  )
}

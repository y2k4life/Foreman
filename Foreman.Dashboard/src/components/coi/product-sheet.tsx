"use client"

import { useMemo, useState, type ReactNode } from "react"
import { CircleCheckIcon, HourglassIcon, OctagonAlertIcon, TriangleAlertIcon } from "lucide-react"
import { Bar, CartesianGrid, Cell, ComposedChart, Line, LineChart, ReferenceLine, XAxis, YAxis } from "recharts"

import { ChartContainer, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from "@/components/ui/sheet"
import { Skeleton } from "@/components/ui/skeleton"
import { useHistory, useNames, useRunOutMinutes, useSpeed, useStats, useTrends, useVitals } from "@/hooks/use-coi"
import { CHART_FORECAST, forecastKey } from "@/lib/coi/chart-forecast"
import { fmt, fmtMinutes, productRows, timeLeft, type ProductRow, type TimeLeft } from "@/lib/coi/derive"
import { fittedLine, isRecent, netPoints, project, slopeCounts, TREND_MINUTES, trendOf, type Trend } from "@/lib/coi/trend"
import type { VitalsLevel, VitalsSupply } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { ProtoIcon } from "./proto-icon"
import { Sources } from "./source-list"
import { StatusBadge } from "./status"
import { RANK, SupplyBlock } from "./supply-block"

/** The product flyout: stock, made and used, trend, history and sources. Any page can open it with these five numbers. */
export type ProductSheetProduct = Pick<ProductRow, "id" | "name" | "stored" | "made" | "used">

const TONE = { critical: "critical", watch: "warning", ok: "good" } as const
const LEVEL_ICON = { critical: OctagonAlertIcon, watch: TriangleAlertIcon, ok: CircleCheckIcon }
const LEVEL_LABEL = { critical: "Critical", watch: "Watch", ok: "OK" }
const LEVEL_TEXT: Record<VitalsLevel, string> = {
  critical: "text-status-critical",
  watch: "text-status-warning",
  ok: "",
}

/**
 * The flyout. It answers first (the level, and the same card as Vitals when the product is a supply there), then the
 * four numbers, then the charts, then who makes and uses it. A product named on the card (an input) opens in place.
 */
export function ProductSheet({ product, onClose }: { product: ProductSheetProduct | null; onClose: () => void }) {
  return (
    <Sheet open={!!product} onOpenChange={(open) => !open && onClose()}>
      <SheetContent className="gap-0 data-[side=right]:w-full data-[side=right]:sm:max-w-3xl">{product && <SheetBody key={product.id} product={product} />}</SheetContent>
    </Sheet>
  )
}

function SheetBody({ product }: { product: ProductSheetProduct }) {
  // An input opened from the card replaces the product shown; the next product from the page starts fresh (key).
  const [shown, setShown] = useState<{ id: string; name: string }>({ id: product.id, name: product.name })
  const row = useProductRow(shown, product)
  const supply = useWorstSupply(shown.id)
  const { trends } = useTrends()
  const trend = trends?.[shown.id]
  const speed = useSpeed()
  // A product the stats have not got yet has no countdown of its own: only the trend's.
  const left = timeLeft({ minutesLeft: null, net: 0, monthNet: 0, yearNet: 0, imported: false, trend: null, ...row }, trend, speed)
  const { yellow, red } = useRunOutMinutes()
  const level: VitalsLevel = supply?.level ?? (left ? (left.minutes < red ? "critical" : left.minutes < yellow ? "watch" : "ok") : "ok")
  const LevelIcon = LEVEL_ICON[level]
  const card = supply && supply.level !== "ok" ? supply : undefined

  return (
    <>
      <SheetHeader className="border-b pr-12">
        <SheetTitle className="flex flex-wrap items-center gap-2">
          <ProtoIcon id={shown.id} className="size-5" />
          {shown.name}
          <StatusBadge icon={LevelIcon} tone={TONE[level]} className={cn("font-medium", LEVEL_TEXT[level])}>
            {LEVEL_LABEL[level]}
          </StatusBadge>
        </SheetTitle>
        <SheetDescription>Last game month, per minute at 1×{speed !== 1 ? `; the time left is real minutes at your speed` : ""}</SheetDescription>
      </SheetHeader>
      <div className="flex flex-col gap-6 overflow-y-auto p-4">
        {/* The answer first: the same card as Vitals, so it reads the same here. It has the numbers, so no tiles. */}
        {card ? (
          <SupplyBlock area={card.area} supply={card} onOpen={() => undefined} onOpenInput={(id, name) => setShown({ id, name })} />
        ) : (
          <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            <Tile label="Stock" value={fmt(row.stored, 0)} />
            <Tile label="Made" value={`${fmt(row.made)}/min`} tone={row.made < row.used ? level : undefined} />
            <Tile label="Used" value={`${fmt(row.used)}/min`} />
            <Lasts left={left} trend={trend} row={row} level={level} />
          </dl>
        )}

        <MadeUsedChart id={shown.id} />
        <NetChart id={shown.id} trend={trend} />

        <Sources
          id={shown.id}
          title="Made by and used by"
          produced="Made by"
          consumed="Used by"
          columns
          emptyMade={supply?.cause ? <span className={LEVEL_TEXT[supply.level]}>{supply.cause}</span> : undefined}
        />
      </div>
    </>
  )
}

/** The product's numbers from the same stats as the Products page, so they match there; what the page gave until then. */
function useProductRow(shown: { id: string; name: string }, fallback: ProductSheetProduct): ProductSheetProduct & Partial<ProductRow> {
  const { data } = useStats()
  const names = useNames()
  const speed = useSpeed()
  const rows = useMemo(() => (data ? productRows(data, names, "lastMonth", undefined, speed) : []), [data, names, speed])
  const row = rows.find((r) => r.id === shown.id)
  if (row) return row
  return shown.id === fallback.id ? fallback : { id: shown.id, name: shown.name, stored: 0, made: 0, used: 0 }
}

/**
 * The product as a supply on Vitals, the worst where it feeds more than one chain, with its vital (for Show on map);
 * undefined when it is none.
 */
function useWorstSupply(id: string): (VitalsSupply & { area: string }) | undefined {
  const { data } = useVitals()
  return useMemo(
    () =>
      (data?.demands ?? [])
        .flatMap((d) => d.providers.flatMap((p) => p.supplies.map((s) => ({ ...s, area: d.area }))))
        .filter((s) => s.product === id && !s.members)
        .sort((a, b) => RANK[a.level] - RANK[b.level])[0],
    [data, id],
  )
}

function Tile({ label, value, sub, tone }: { label: string; value: ReactNode; sub?: ReactNode; tone?: VitalsLevel }) {
  return (
    <div className="flex flex-col gap-0.5 rounded-lg border px-3 py-2">
      <dt className="text-xs text-muted-foreground">{label}</dt>
      <dd className={cn("text-lg font-semibold tabular-nums", tone && LEVEL_TEXT[tone])}>{value}</dd>
      {sub && <dd className="text-xs text-muted-foreground">{sub}</dd>}
    </div>
  )
}

/** How long the stock lasts: the trend's countdown, coloured only when it is short; else that it holds. */
function Lasts({ left, trend, row, level }: { left: TimeLeft | null; trend: Trend | undefined; row: ProductSheetProduct; level: VitalsLevel }) {
  if (left) {
    return (
      <Tile
        label="Lasts"
        value={
          <span className="inline-flex items-center gap-1.5">
            <HourglassIcon className="size-4" aria-hidden />
            {fmtMinutes(left.minutes)}
          </span>
        }
        sub={left.confirmed ? "if the trend keeps going" : "not confirmed yet"}
        tone={level === "ok" ? undefined : level}
      />
    )
  }
  const holds = !!trend || row.made >= row.used
  return <Tile label="Lasts" value={holds ? "Holds" : "–"} sub={holds ? "does not run out at this rate" : "too little history"} />
}

// ---------------------------------------------------------------- made vs used, last 12 months

const MADE_USED_CONFIG = {
  made: { label: "Made", color: "var(--chart-1)" },
  used: { label: "Used", color: "var(--chart-2)" },
  madeTrend: { label: "Made trend", color: "var(--chart-1)" },
  usedTrend: { label: "Used trend", color: "var(--chart-2)" },
  madeForecast: { label: "Made, next months", color: "var(--chart-1)" },
  usedForecast: { label: "Used, next months", color: "var(--chart-2)" },
} satisfies ChartConfig

const KEYS = ["made", "used"] as const
type Key = (typeof KEYS)[number]
type MonthPoint = Record<string, string | number | boolean | null | undefined> & { month: string; future?: boolean }

/** "57-7-1" plus n months, as "Y57 M7". */
function monthLabel(start: string, offset: number) {
  const [y, m] = start.split("-").map(Number)
  const index = m - 1 + offset
  return `Y${y + Math.floor(index / 12)} M${(index % 12) + 1}`
}

/**
 * Each series' trend: the fitted line over the months it fits (dashed), then on (dotted) for the next months. No
 * line for a single delivery or one load (not a rate), as the forecast everywhere else.
 */
function trendLine(values: readonly number[]): { fit: number[]; next: number[] } | null {
  const t = trendOf(values)
  if (!t || t.loads === 1 || (t.batches > 0 && t.loads < 2)) return null
  const clamp = (v: number) => Math.round(Math.max(0, v) * 10) / 10
  return { fit: fittedLine(t).map(clamp), next: project(t, CHART_FORECAST).map(clamp) }
}

function MadeUsedChart({ id }: { id: string }) {
  const { data, error } = useHistory([id], 12)
  const { points, lines } = useMemo(() => {
    const series = data?.products[id]
    if (!data || !series) return { points: [] as MonthPoint[], lines: [] as Key[] }
    // The last value is the month in progress: left out, so the line does not dip at the end.
    const values: Record<Key, number[]> = {
      made: (series.produced ?? []).slice(0, -1).map((v) => v ?? 0),
      used: (series.consumed ?? []).slice(0, -1).map((v) => v ?? 0),
    }
    const n = values.made.length
    const pts: MonthPoint[] = values.made.map((v, i) => ({ month: monthLabel(data.start, i), made: v, used: values.used[i] ?? 0 }))
    const drawn: Key[] = []
    for (const key of KEYS) {
      const line = trendLine(values[key])
      if (!line) continue
      drawn.push(key)
      line.fit.forEach((v, i) => (pts[n - line.fit.length + i][`${key}Trend`] = v))
      if (line.next.length > 0) pts[n - 1][forecastKey(key)] = line.fit[line.fit.length - 1]
      line.next.forEach((v, k) => {
        const at = n + k
        pts[at] ??= { month: monthLabel(data.start, at), future: true }
        pts[at][forecastKey(key)] = v
      })
    }
    return { points: pts, lines: drawn }
  }, [data, id])
  const now = points.some((p) => p.future) ? points.findLast((p) => !p.future)?.month : undefined

  return (
    <ChartBlock
      title="Made vs used, last 12 months"
      legend={
        <>
          <Swatch color="var(--chart-1)">Made</Swatch>
          <Swatch color="var(--chart-2)">Used</Swatch>
          {lines.length > 0 && (
            <>
              <Swatch color="var(--muted-foreground)" dash="4 3">
                Trend
              </Swatch>
              <Swatch color="var(--muted-foreground)" dash="1 3">
                Next {CHART_FORECAST} months
              </Swatch>
            </>
          )}
        </>
      }
      error={!!error}
      loading={!data}
    >
      <ChartContainer config={MADE_USED_CONFIG} className="aspect-auto h-56 w-full">
        <LineChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
          <CartesianGrid vertical={false} />
          <XAxis dataKey="month" tickLine={false} axisLine={false} tickMargin={8} minTickGap={24} />
          <YAxis tickLine={false} axisLine={false} width={40} tickFormatter={(v: number) => fmt(v, 0)} />
          <ChartTooltip cursor={{ strokeWidth: 1 }} content={<ChartTooltipContent indicator="line" />} />
          {typeof now === "string" && <ReferenceLine x={now} stroke="var(--muted-foreground)" strokeOpacity={0.6} />}
          {/* Straight lines: the game counts once a month, so a curve would draw values that never were. */}
          {KEYS.map((key) => (
            <Line key={key} dataKey={key} type="linear" stroke={`var(--color-${key})`} strokeWidth={2} dot={false} activeDot={{ r: 4 }} />
          ))}
          {lines.map((key) => (
            <Line key={`${key}Trend`} dataKey={`${key}Trend`} type="linear" stroke={`var(--color-${key})`} strokeWidth={1.5} strokeDasharray="4 3" dot={false} isAnimationActive={false} />
          ))}
          {lines.map((key) => (
            <Line key={forecastKey(key)} dataKey={forecastKey(key)} type="linear" stroke={`var(--color-${key})`} strokeWidth={2} strokeDasharray="1 3" dot={false} isAnimationActive={false} />
          ))}
        </LineChart>
      </ChartContainer>
    </ChartBlock>
  )
}

// ---------------------------------------------------------------- made − used, last 48 minutes

const NET_CONFIG = {
  net: { label: "Made − used", color: "var(--chart-1)" },
  fit: { label: "Trend", color: "var(--muted-foreground)" },
} satisfies ChartConfig

const signed = (v: number) => `${v > 0 ? "+" : ""}${fmt(v)}`

/** Made − used each game minute: blue when making wins, orange when use wins (the colours of Made and Used), the trend in grey. */
function NetChart({ id, trend }: { id: string; trend: Trend | undefined }) {
  const { data, error } = useTrends()
  const points = useMemo(() => {
    const net = netPoints(data?.products[id])
    const fit = trend ? fittedLine(trend).map((v) => Math.round(v * 10) / 10) : []
    const from = net.length - fit.length
    // x is minutes before now: -47 … 0 (0 is the last finished minute).
    return net.map((v, i) => ({ minute: i - net.length + 1, net: v, fit: i >= from ? fit[i - from] : null }))
  }, [data, id, trend])
  const changeAt = trend?.changedMinutesAgo != null ? -trend.changedMinutesAgo + 0.5 : null

  return (
    <ChartBlock
      title={`Made − used, last ${TREND_MINUTES} min`}
      legend={
        <>
          <Swatch color="var(--chart-1)" bar>
            More made
          </Swatch>
          <Swatch color="var(--chart-2)" bar>
            More used
          </Swatch>
          <Swatch color="var(--muted-foreground)">Trend</Swatch>
        </>
      }
      error={!!error}
      loading={!data}
    >
      <ChartContainer config={NET_CONFIG} className="aspect-auto h-48 w-full">
        <ComposedChart data={points} margin={{ left: 0, right: 8, top: 16 }}>
          <CartesianGrid vertical={false} />
          <XAxis dataKey="minute" type="number" domain={["dataMin", "dataMax"]} tickLine={false} axisLine={false} tickMargin={8} tickFormatter={(v: number) => (v === 0 ? "now" : `${v}m`)} />
          <YAxis tickLine={false} axisLine={false} width={40} tickFormatter={(v: number) => fmt(v, 0)} />
          <ChartTooltip cursor={{ strokeWidth: 1 }} content={<ChartTooltipContent indicator="line" labelFormatter={(_, p) => `${p[0]?.payload?.minute ?? ""} min`} />} />
          <ReferenceLine y={0} stroke="var(--border)" />
          {changeAt !== null && <ReferenceLine x={changeAt} stroke="var(--muted-foreground)" strokeDasharray="4 4" label={{ value: "changed", position: "top", fontSize: 11, fill: "var(--muted-foreground)" }} />}
          <Bar dataKey="net" radius={2}>
            {points.map((p) => (
              <Cell key={p.minute} fill={p.net >= 0 ? "var(--chart-1)" : "var(--chart-2)"} />
            ))}
          </Bar>
          <Line dataKey="fit" type="linear" stroke="var(--color-fit)" strokeWidth={2} dot={false} connectNulls={false} />
        </ComposedChart>
      </ChartContainer>
      {trend && <TrendFacts trend={trend} />}
    </ChartBlock>
  )
}

/** The trend as a few labelled facts, in place of one long sentence. */
function TrendFacts({ trend: t }: { trend: Trend }) {
  const facts: { label: string; value: string; warn?: boolean }[] = [
    t.changedMinutesAgo !== null
      ? { label: "Changed", value: `${t.changedMinutesAgo} min ago${t.changedSide ? `, ${t.changedSide}` : ""}` }
      : { label: "Changed", value: `not in ${t.n} min` },
    t.meanBefore !== null
      ? { label: "Made − used", value: `${signed(t.meanBefore)} → ${signed(t.rate)}/min` }
      : { label: "Made − used", value: `${signed(t.rate)}/min` },
    isRecent(t)
      ? { label: "Confirmed", value: "too new to tell", warn: true }
      : t.warning
        ? { label: "Confirmed", value: `not yet: ${t.warning.what} ${fmt(t.warning.before)} → ${fmt(t.warning.after)}/min, ${t.warning.minutes} min ago`, warn: true }
        : { label: "Confirmed", value: "yes" },
  ]
  if (t.usesStock) facts.push({ label: "Follows", value: `the stock, ${signed(t.stockRate ?? 0)}/min` })
  else if (slopeCounts(t)) facts.push({ label: "Getting", value: `${t.slope > 0 ? "better" : "worse"} by ${fmt(Math.abs(t.slope))}/min each minute`, warn: t.slope < 0 })
  if (t.batches >= 2) facts.push({ label: "Comes in", value: `${t.batches} batches, averaged over whole cycles` })

  return (
    <dl className="grid grid-cols-1 gap-x-4 gap-y-1 text-xs sm:grid-cols-[auto_1fr]">
      {facts.map((f) => (
        <div key={f.label} className="contents">
          <dt className="text-muted-foreground">{f.label}</dt>
          <dd className={cn("tabular-nums", f.warn && "text-status-warning")}>{f.value}</dd>
        </div>
      ))}
    </dl>
  )
}

// ---------------------------------------------------------------- shared bits

function ChartBlock({ title, legend, error, loading, children }: { title: string; legend: ReactNode; error: boolean; loading: boolean; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-2">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
        <h3 className="text-sm font-medium">{title}</h3>
        <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">{legend}</div>
      </div>
      {error ? <p className="text-sm text-muted-foreground">History is not available.</p> : loading ? <Skeleton className="h-48 w-full" /> : children}
    </div>
  )
}

/** A legend key: a short line (solid, dashed or dotted) or a block for bars. */
function Swatch({ color, dash, bar, children }: { color: string; dash?: string; bar?: boolean; children: ReactNode }) {
  return (
    <span className="inline-flex items-center gap-1.5">
      {bar ? (
        <span aria-hidden className="size-2.5 rounded-sm" style={{ background: color }} />
      ) : (
        <svg aria-hidden width="16" height="4" className="shrink-0">
          <line x1="0" y1="2" x2="16" y2="2" stroke={color} strokeWidth="2" strokeDasharray={dash} />
        </svg>
      )}
      {children}
    </span>
  )
}

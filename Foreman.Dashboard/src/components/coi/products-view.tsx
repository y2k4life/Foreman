"use client"

import { useMemo, useState } from "react"
import { ArrowDownRightIcon, ArrowUpRightIcon, HourglassIcon, MinusIcon, TriangleAlertIcon } from "lucide-react"
import { Bar, CartesianGrid, ComposedChart, Line, LineChart, ReferenceLine, XAxis, YAxis } from "recharts"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Badge } from "@/components/ui/badge"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { ChartContainer, ChartLegend, ChartLegendContent, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from "@/components/ui/sheet"
import { Skeleton } from "@/components/ui/skeleton"
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useHistory, useNames, useNetwork, useRunOutMinutes, useSpeed, useStats, useTrends } from "@/hooks/use-coi"
import { CHART_FORECAST, forecastKey, forecastKeys, withForecast } from "@/lib/coi/chart-forecast"
import { fmt, fmtMinutes, fmtSpeed, productRows, storageTotals, storagesOf, timeLeft, type ProductRow, type TimeLeft } from "@/lib/coi/derive"
import { describeTrend, fittedLine, isRecent, netPoints, TREND_MINUTES, type Trend } from "@/lib/coi/trend"
import type { Period } from "@/lib/coi/types"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { Sources } from "./source-list"
import { Hint } from "./hint"
import { StatusBadge } from "./status"

type Span = Extract<Period, "lastMonth" | "lastYear">

type Show = "all" | "runningOut" | "unconfirmed" | "piling" | "stored"
type Column = "name" | "stored" | "fill" | "made" | "used" | "net" | "trend" | "left"

/** Why a short product has no countdown: what check_base would say about it. */
const TREND_NOTE: Record<Exclude<ProductRow["trend"], null>, { label: string; title: string }> = {
  runningOut: { label: "By ship", title: "Short last month and over the year; arrives in cargo ship loads, see Ships" },
  delivery: { label: "Storage full", title: "Short, but one of its storages is full: its makers wait on full output, so move it rather than build more" },
  drift: { label: "Slow drift", title: "Short last month and over the year, but the stock lasts 10+ hours" },
  uneven: { label: "Uneven", title: "Short last month or over the year, not both: harvests, mining and ship loads come in batches" },
}

function TrendNote({ row }: { row: ProductRow }) {
  if (!row.trend) return <span className="text-muted-foreground">–</span>
  const note = row.trend === "runningOut" && !row.imported ? { label: "Empty", title: "Out of stock and short last month and over the year" } : TREND_NOTE[row.trend]
  return (
    <Hint text={note.title}>
      <Badge variant="outline" className="text-muted-foreground">
        {note.label}
      </Badge>
    </Hint>
  )
}

export function ProductsView() {
  const { data, error, isLoading } = useStats()
  const { data: network, graph } = useNetwork()
  const names = useNames()
  const totals = useMemo(() => (network && graph ? storageTotals(storagesOf(network, graph)) : undefined), [network, graph])
  const [span, setSpan] = useState<Span>("lastMonth")
  const [query, setQuery] = useState("")
  const [show, setShow] = useState<Show>("all")
  const [selected, setSelected] = useState<ProductRow | null>(null)
  const { trends } = useTrends()
  const speed = useSpeed()
  const { yellow } = useRunOutMinutes()

  const all = useMemo(() => {
    const rows = data ? productRows(data, names, span, totals, speed) : []
    return rows.map((r) => ({ ...r, left: timeLeft(r, trends?.[r.id], speed) }))
  }, [data, names, span, totals, trends, speed])
  type Row = (typeof all)[number]
  const keeps = (r: Row, s: Show) =>
    s === "all" ||
    (s === "runningOut" && !!r.left && r.left.minutes < yellow) ||
    (s === "unconfirmed" && !!r.left && !r.left.confirmed) ||
    (s === "piling" && r.net > 0.5) ||
    (s === "stored" && r.stored > 0)
  const rows = useMemo(
    () =>
      all
        .filter((r) => keeps(r, show) && matches(query, r.name))
        .sort((a, b) => (a.left?.minutes ?? Infinity) - (b.left?.minutes ?? Infinity) || a.name.localeCompare(b.name)),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [all, query, show],
  )
  const columns = useMemo<SortColumns<Row, Column>>(
    () => ({
      name: (r) => r.name,
      stored: (r) => r.stored,
      fill: (r) => (r.inStorage && r.inStorage.capacity > 0 ? r.inStorage.quantity / r.inStorage.capacity : null),
      made: (r) => r.made,
      used: (r) => r.used,
      net: (r) => r.net,
      trend: (r) => {
        const t = trends?.[r.id]
        return t ? (t.warning ? t.warning.rate : t.rate) : null
      },
      left: (r) => r.left?.minutes,
    }),
    [trends],
  )
  const sorted = useSorted(rows, columns)
  const shows: { value: Show; label: string; count: number }[] = (
    [
      ["all", "All products"],
      ["runningOut", "Running out"],
      ["unconfirmed", "Not confirmed yet"],
      ["piling", "Piling up"],
      ["stored", "In stock"],
    ] as const
  ).map(([value, label]) => ({ value, label, count: all.filter((r) => keeps(r, value)).length }))

  const runningOut = all.filter((r) => r.left && r.left.minutes < yellow)
  const unconfirmed = all.filter((r) => r.left && !r.left.confirmed)
  const growing = all.filter((r) => r.net > 0.5)
  const soonest = [...runningOut].sort((a, b) => a.left!.minutes - b.left!.minutes)[0]

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard loading={!data} label="Products in stock" value={all.filter((r) => r.stored > 0).length} headline={`${all.length} with any activity`} detail="Stored anywhere in the base" />
        <StatCard
          loading={!data}
          label="Running out"
          value={runningOut.length}
          badge={soonest?.left && <TimeLeftBadge left={soonest.left} />}
          headline={soonest ? `${soonest.name} first` : "Nothing shrinking fast"}
          detail={
            trends
              ? `Empty within ${yellow} real minutes at ${fmtSpeed(speed)}, from the trend of the last ${TREND_MINUTES} game months`
              : `Short last month and over the year, empty within ${yellow} real minutes at ${fmtSpeed(speed)}`
          }
        />
        <StatCard
          loading={!data}
          label="Not confirmed yet"
          value={unconfirmed.length}
          headline={unconfirmed[0] ? `${unconfirmed[0].name}${unconfirmed.length > 1 ? ` and ${unconfirmed.length - 1} more` : ""}` : "No recent change"}
          detail="Changed in the last few minutes and would run out if it holds"
        />
        <StatCard loading={!data} label="Piling up" value={growing.length} headline="Made faster than used" detail="Their storages will fill" />
      </SectionCards>
      <Section>
        <Card>
          <CardHeader>
            <CardTitle>Products</CardTitle>
            <CardDescription>Stock and flow per minute of game time. Select a product for its history and sources.</CardDescription>
            <CardAction className="flex flex-wrap justify-end gap-2">
              <TableSearch value={query} onChange={setQuery} placeholder="Filter products" />
              <FilterSelect value={show} onChange={setShow} options={shows} label="Show" />
              <ToggleGroup type="single" variant="outline" size="sm" value={span} onValueChange={(v) => v && setSpan(v as Span)}>
                <ToggleGroupItem value="lastMonth">Month</ToggleGroupItem>
                <ToggleGroupItem value="lastYear">Year</ToggleGroupItem>
              </ToggleGroup>
            </CardAction>
          </CardHeader>
          <CardContent>
            <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={10}>
              <div className="overflow-hidden rounded-lg border">
                <Table>
                  <TableHeader className="sticky top-0 z-10 bg-muted">
                    <TableRow>
                      <SortableHead sorter={sorted.sorter} column="name">
                        Product
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="stored" align="right">
                        Stored
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="fill" className="w-64">
                        Storages
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="made" align="right">
                        Made /min
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="used" align="right">
                        Used /min
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="net" align="right">
                        Net /min
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="trend" align="right">
                        Trend /min
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="left" align="right">
                        Time left
                      </SortableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {sorted.rows.length === 0 && (
                      <TableRow>
                        <TableCell colSpan={8} className="h-24 text-center text-muted-foreground">
                          No product matches.
                        </TableCell>
                      </TableRow>
                    )}
                    {sorted.rows.map((r) => (
                      <TableRow
                        key={r.id}
                        tabIndex={0}
                        className="cursor-pointer"
                        onClick={() => setSelected(r)}
                        onKeyDown={(e) => (e.key === "Enter" || e.key === " ") && setSelected(r)}
                      >
                        <TableCell>
                          <span className="inline-flex items-center gap-2">
                            <ProtoIcon id={r.id} />
                            {r.name}
                          </span>
                        </TableCell>
                        <TableCell className="text-right tabular-nums">{fmt(r.stored, 0)}</TableCell>
                        <TableCell>
                          {r.inStorage ? (
                            <FillMeter quantity={r.inStorage.quantity} capacity={r.inStorage.capacity} />
                          ) : (
                            <span className="text-xs text-muted-foreground">No storage</span>
                          )}
                        </TableCell>
                        <TableCell className="text-right tabular-nums">{fmt(r.made)}</TableCell>
                        <TableCell className="text-right tabular-nums">{fmt(r.used)}</TableCell>
                        <TableCell className="text-right">
                          <Net value={r.net} />
                        </TableCell>
                        <TableCell className="text-right">
                          <TrendCell trend={trends?.[r.id]} stored={r.stored} />
                        </TableCell>
                        <TableCell className="text-right">
                          <TimeLeftCell row={r} left={r.left} trend={trends?.[r.id]} />
                        </TableCell>
                      </TableRow>
                    ))}
                  </TableBody>
                </Table>
              </div>
            </LiveState>
          </CardContent>
        </Card>
      </Section>
      <ProductSheet product={selected} onClose={() => setSelected(null)} />
    </>
  )
}

function Net({ value }: { value: number }) {
  const Icon = value > 0.05 ? ArrowUpRightIcon : value < -0.05 ? ArrowDownRightIcon : MinusIcon
  return (
    <span className="inline-flex items-center justify-end gap-1 tabular-nums">
      <Icon aria-hidden className="size-3.5 text-muted-foreground" />
      {value > 0 ? "+" : ""}
      {fmt(value)}
    </span>
  )
}

/** The trend's current net flow, with a note when it changed recently or a change is not confirmed yet. */
function TrendCell({ trend, stored }: { trend: Trend | undefined; stored: number }) {
  if (!trend) return <span className="text-muted-foreground">–</span>
  const unconfirmed = !!trend.warning || isRecent(trend)
  const rate = trend.warning ? trend.warning.rate : trend.rate
  return (
    <Hint text={describeTrend(trend, stored)}>
      <span className="inline-flex items-center justify-end gap-1.5">
        {unconfirmed ? (
          <TriangleAlertIcon aria-label="Not confirmed yet" className="size-3.5 text-status-warning" />
        ) : trend.changedMinutesAgo !== null ? (
          <span className="text-xs text-muted-foreground">{trend.changedMinutesAgo}m ago</span>
        ) : null}
        <Net value={rate} />
      </span>
    </Hint>
  )
}

/** The trend's countdown when there is one; without a trend, the totals' countdown or why there is none. */
function TimeLeftCell({ row, left, trend }: { row: ProductRow; left: TimeLeft | null; trend: Trend | undefined }) {
  if (left) return <TimeLeftBadge left={left} />
  if (trend) {
    return (
      <Hint text={describeTrend(trend, row.stored)}>
        <span className="text-xs text-muted-foreground">Holds</span>
      </Hint>
    )
  }
  return <TrendNote row={row} />
}

/** Real minutes left: red and yellow at the save's minutes (30 / 60 by default), as on Vitals; the hint gives the game months. */
export function TimeLeftBadge({ left }: { left: TimeLeft }) {
  const { minutes, months, confirmed } = left
  const { yellow, red } = useRunOutMinutes()
  const Icon = confirmed ? HourglassIcon : TriangleAlertIcon
  const months1 = Math.round(months * 10) / 10
  const hint = `${months1} game months left${confirmed ? "" : "; not confirmed yet: a change in the last few game months, if it holds"}`
  return (
    <Hint text={hint}>
      <StatusBadge icon={Icon} tone={minutes < red ? "critical" : minutes < yellow ? "warning" : undefined} className="tabular-nums">
        {confirmed ? "" : "~"}
        {fmtMinutes(minutes).replace(/^~/, "")}
      </StatusBadge>
    </Hint>
  )
}

// ---------------------------------------------------------------- detail sheet

const HISTORY_CONFIG = {
  produced: { label: "Produced", color: "var(--chart-1)" },
  consumed: { label: "Consumed", color: "var(--chart-2)" },
  producedForecast: { label: "Produced (forecast)", color: "var(--chart-1)" },
  consumedForecast: { label: "Consumed (forecast)", color: "var(--chart-2)" },
} satisfies ChartConfig

/** The product flyout: stock, made and used, trend, history and sources. Any page can open it with these five numbers. */
export type ProductSheetProduct = Pick<ProductRow, "id" | "name" | "stored" | "made" | "used">

export function ProductSheet({ product, onClose }: { product: ProductSheetProduct | null; onClose: () => void }) {
  return (
    <Sheet open={!!product} onOpenChange={(open) => !open && onClose()}>
      <SheetContent className="w-full gap-0 sm:max-w-xl">
        {product && (
          <>
            <SheetHeader className="border-b">
              <SheetTitle className="flex items-center gap-2">
                <ProtoIcon id={product.id} className="size-5" />
                {product.name}
              </SheetTitle>
              <SheetDescription>
                {fmt(product.stored, 0)} stored · {fmt(product.made)} made and {fmt(product.used)} used per minute
              </SheetDescription>
            </SheetHeader>
            <div className="flex flex-col gap-6 overflow-y-auto p-4">
              <TrendChart id={product.id} stored={product.stored} />
              <HistoryChart id={product.id} />
              <Sources id={product.id} />
            </div>
          </>
        )}
      </SheetContent>
    </Sheet>
  )
}

/** "57-7-1" plus n months, as "Y57 M7". */
function monthLabel(start: string, offset: number) {
  const [y, m] = start.split("-").map(Number)
  const index = (m - 1) + offset
  return `Y${y + Math.floor(index / 12)} M${(index % 12) + 1}`
}

function HistoryChart({ id }: { id: string }) {
  const { data, error } = useHistory([id], 12)
  const points = useMemo(() => {
    const series = data?.products[id]
    if (!data || !series) return []
    const produced = series.produced ?? []
    const consumed = series.consumed ?? []
    // The last value is the month in progress: leave it out so the line does not dip at the end.
    const real = produced.slice(0, -1).map((p, i) => ({ month: monthLabel(data.start, i), produced: p ?? 0, consumed: consumed[i] ?? 0 }))
    // Then the next months dotted, if made and used keep their trend.
    return withForecast(real, ["produced", "consumed"], (k) => ({ month: monthLabel(data.start, real.length - 1 + k) }))
  }, [data, id])
  const dotted = useMemo(() => forecastKeys(points, ["produced", "consumed"]), [points])
  const now = dotted.length > 0 ? points.findLast((p) => !p.future)?.month : undefined

  return (
    <div className="flex flex-col gap-2">
      <div>
        <h3 className="text-sm font-medium">Last 12 months</h3>
        <p className="text-xs text-muted-foreground">
          Amount per game month (one minute at 1×){dotted.length > 0 && `; dotted, the next ${CHART_FORECAST} months if the trend keeps going`}
        </p>
      </div>
      {error ? (
        <p className="text-sm text-muted-foreground">History is not available.</p>
      ) : !data ? (
        <Skeleton className="h-56 w-full" />
      ) : (
        <ChartContainer config={HISTORY_CONFIG} className="aspect-auto h-56 w-full">
          <LineChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
            <CartesianGrid vertical={false} />
            <XAxis dataKey="month" tickLine={false} axisLine={false} tickMargin={8} minTickGap={24} />
            <YAxis tickLine={false} axisLine={false} width={40} tickFormatter={(v: number) => fmt(v, 0)} />
            <ChartTooltip cursor={{ strokeWidth: 1 }} content={<ChartTooltipContent indicator="line" />} />
            <Line dataKey="produced" type="monotone" stroke="var(--color-produced)" strokeWidth={2} dot={false} activeDot={{ r: 4 }} />
            <Line dataKey="consumed" type="monotone" stroke="var(--color-consumed)" strokeWidth={2} dot={false} activeDot={{ r: 4 }} />
            {typeof now === "string" && <ReferenceLine x={now} stroke="var(--muted-foreground)" strokeOpacity={0.6} />}
            {dotted.map((key) => (
              <Line
                key={forecastKey(key)}
                dataKey={forecastKey(key)}
                type="linear"
                stroke={`var(--color-${key})`}
                strokeWidth={2}
                strokeDasharray="2 3"
                dot={false}
                legendType="none"
                isAnimationActive={false}
              />
            ))}
            <ChartLegend content={<ChartLegendContent />} />
          </LineChart>
        </ChartContainer>
      )}
    </div>
  )
}

const TREND_CONFIG = {
  net: { label: "Made − used", color: "var(--chart-1)" },
  fit: { label: "Trend", color: "var(--chart-2)" },
} satisfies ChartConfig

/** Made − used for each of the last minutes, the fitted trend line since the last change, and where it changed. */
function TrendChart({ id, stored }: { id: string; stored: number }) {
  const { data, error, trends } = useTrends()
  const trend = trends?.[id]
  const points = useMemo(() => {
    const net = netPoints(data?.products[id])
    const fit = trend ? fittedLine(trend) : []
    const from = net.length - fit.length
    // x is minutes before now: -47 … 0 (0 is the last finished minute).
    return net.map((v, i) => ({ minute: i - net.length + 1, net: v, fit: i >= from ? fit[i - from] : null }))
  }, [data, id, trend])
  const changeAt = trend?.changedMinutesAgo != null ? -trend.changedMinutesAgo + 0.5 : null

  return (
    <div className="flex flex-col gap-2">
      <div>
        <h3 className="text-sm font-medium">Trend, last {TREND_MINUTES} game months</h3>
        <p className="text-xs text-muted-foreground">{trend ? describeTrend(trend, stored) : "Made − used per game minute"}</p>
      </div>
      {error ? (
        <p className="text-sm text-muted-foreground">History is not available.</p>
      ) : !data ? (
        <Skeleton className="h-56 w-full" />
      ) : (
        <ChartContainer config={TREND_CONFIG} className="aspect-auto h-56 w-full">
          <ComposedChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
            <CartesianGrid vertical={false} />
            <XAxis dataKey="minute" type="number" domain={["dataMin", "dataMax"]} tickLine={false} axisLine={false} tickMargin={8} tickFormatter={(v: number) => (v === 0 ? "now" : `${v}m`)} />
            <YAxis tickLine={false} axisLine={false} width={40} tickFormatter={(v: number) => fmt(v, 0)} />
            <ChartTooltip cursor={{ strokeWidth: 1 }} content={<ChartTooltipContent indicator="line" labelFormatter={(_, p) => `${p[0]?.payload?.minute ?? ""} min`} />} />
            <ReferenceLine y={0} stroke="var(--border)" />
            {changeAt !== null && <ReferenceLine x={changeAt} stroke="var(--muted-foreground)" strokeDasharray="4 4" label={{ value: "change", position: "insideTopLeft", fontSize: 11 }} />}
            <Bar dataKey="net" fill="var(--color-net)" radius={2} />
            <Line dataKey="fit" type="linear" stroke="var(--color-fit)" strokeWidth={2} dot={false} connectNulls={false} />
            <ChartLegend content={<ChartLegendContent />} />
          </ComposedChart>
        </ChartContainer>
      )}
    </div>
  )
}

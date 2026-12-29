"use client"

import { useMemo, useState } from "react"
import { ArrowDownRightIcon, ArrowUpRightIcon, HourglassIcon, MinusIcon, TriangleAlertIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Badge } from "@/components/ui/badge"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useNames, useNetwork, useRunOutMinutes, useSpeed, useStats, useTrends } from "@/hooks/use-coi"
import { fmt, fmtMinutes, fmtSpeed, productRows, storageTotals, storagesOf, timeLeft, type ProductRow, type TimeLeft } from "@/lib/coi/derive"
import { describeTrend, isRecent, TREND_MINUTES, type Trend } from "@/lib/coi/trend"
import type { Period } from "@/lib/coi/types"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { usePanel } from "./detail-panel"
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
  const { open } = usePanel()
  const openRow = (r: ProductRow) => open({ kind: "product", id: r.id, name: r.name, stored: r.stored, made: r.made, used: r.used })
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
                        onClick={() => openRow(r)}
                        onKeyDown={(e) => (e.key === "Enter" || e.key === " ") && openRow(r)}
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

"use client"

import { useMemo, useState, type ReactNode } from "react"
import Link from "next/link"
import { FactoryIcon, MapPinIcon, XIcon } from "lucide-react"
import { Bar, BarChart, CartesianGrid, XAxis, YAxis } from "recharts"

import { ChartContainer, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { SheetDescription, SheetHeader, SheetTitle } from "@/components/ui/sheet"
import { Skeleton } from "@/components/ui/skeleton"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useGameData, useGameState, useMachineDetail, useNames, useRecipeNames } from "@/hooks/use-coi"
import { MACHINE_STATUS_LABEL, fmt, groupsOf, machineStatusOf, pct, totalTime, type MachineStatus } from "@/lib/coi/derive"
import { averageHistory, groupRate, pausedThroughout, perMinute } from "@/lib/coi/machine-history"
import { groupMapHref, selectMapHref } from "@/lib/coi/map-link"
import type { PanelItem } from "@/lib/coi/panel-trail"
import type { GameBuilding, GameRecipe, MachineDetail, Productivity } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { PanelChip } from "./panel-chip"
import { Tile } from "./product-sheet"
import { ProductivityBar } from "./productivity-bar"
import { ProtoIcon } from "./proto-icon"
import { DisposalBadge, FlagBadge, PausedBadge, StatusDot, TIME_STATES, TimeLegend, type Tone } from "./status"
import { ShowOnMap } from "./supply-block"

export type MachineItem = Extract<PanelItem, { kind: "machine" }>
type Period = "months" | "years"
type Machine = MachineDetail & { status: MachineStatus }

const STATUS_TONE: Partial<Record<MachineStatus, Tone>> = {
  ok: "good",
  backedUp: "warning",
  starved: "serious",
  idle: "serious",
  cannotWork: "critical",
}
// Buildings in trouble first, so the list answers "which one?" before "how many?".
const STATUS_ORDER: MachineStatus[] = ["cannotWork", "starved", "idle", "backedUp", "paused", "unbuilt", "ok"]
// The time states stacked bottom to top as the game draws them, worked first, in the status colours of the time bar.
const HISTORY_CONFIG = Object.fromEntries(TIME_STATES.map((s) => [s.key, { label: s.label, color: `var(--status-${s.tone})` }])) satisfies ChartConfig

/** A machine of the group: the same building, running one of the group's recipes (any recipe when none is given). */
const inGroup = (item: MachineItem, m: { building: string; recipes: string[] }) =>
  m.building === item.building && (item.recipes.length === 0 || m.recipes.some((r) => item.recipes.includes(r)))
const power = (kw: number) => (kw >= 1000 ? `${fmt(kw / 1000, 1)} MW` : `${fmt(kw, 0)} kW`)

/**
 * One machine group in the side panel (a building and its recipe, as the Machines page lists it), with the same three
 * answers as a product's (how it is now, since when, who is involved) and what it costs to run: the time bar, the
 * running costs, the months or years behind it, the products it makes and uses, and its buildings. A building in the
 * list is also the picker: a click shows its own history.
 */
export function MachinePanel({ item, onGo }: { item: MachineItem; onGo: (item: PanelItem) => void }) {
  const { data, error } = useMachineDetail()
  const { data: gameData } = useGameData()
  const { data: gameState } = useGameState()
  const names = useNames()
  const recipeName = useRecipeNames()
  const [period, setPeriod] = useState<Period>("months")
  const [pickedId, setPickedId] = useState<number>()

  const groups = useMemo(() => (data ? groupsOf(data).filter((g) => inGroup(item, g)) : []), [data, item])
  const machines = useMemo<Machine[]>(() => {
    const list = (data?.detail ?? []).filter((m) => inGroup(item, m)).map((m) => ({ ...m, status: machineStatusOf(m) }))
    return list.sort((a, b) => STATUS_ORDER.indexOf(a.status) - STATUS_ORDER.indexOf(b.status) || a.id - b.id)
  }, [data, item])
  const recipeIds = useMemo(() => (item.recipes.length > 0 ? item.recipes : [...new Set(groups.flatMap((g) => g.recipes))]), [item.recipes, groups])
  const recipes = useMemo(() => {
    // A recipe as this building runs it; any building's when the game data names it once (the same products).
    const all = (gameData?.recipes ?? []).filter((r) => recipeIds.includes(r.recipeId))
    const own = all.filter((r) => r.building === item.building)
    return own.length > 0 ? own : all
  }, [gameData, recipeIds, item.building])
  const building = gameData?.buildings?.find((b) => b.id === item.building)

  const flags = [...new Set(groups.flatMap((g) => g.flags))]
  const paused = machines.filter((m) => m.paused).length
  // Running buildings: built and not paused. They are the ones drawing power, crews and maintenance.
  const running = useMemo(() => machines.filter((m) => m.constructed && !m.paused), [machines])
  // Last month from the same buildings the list and the chart show, so the bar, the tile and the rows agree; the
  // group's own numbers only when no building has a full month yet.
  const time = useMemo(() => {
    const months = running.filter((m) => m.lastMonth).map((m) => [m.lastMonth!])
    return months.length > 0 ? averageHistory(months)[0] : groups.length > 0 ? totalTime(groups) : undefined
  }, [running, groups])
  const picked = machines.find((m) => m.id === pickedId)
  const history = useMemo(
    () => (picked ? (picked[period] ?? []) : averageHistory(machines.map((m) => m[period] ?? []))),
    [picked, machines, period],
  )

  const kw = Math.max(0, ...recipes.map((r) => r.electricityKw ?? 0)) || building?.electricityConsumedKw || 0
  const maintenance = building ? (building.maintenancePerMonth * (gameState?.multipliers.maintenanceConsumptionPct ?? 100)) / 100 : 0
  const ids = machines.map((m) => m.id)

  const flowChip = (product: string, side: "outputs" | "inputs") => {
    const oneBuilding = recipes.reduce((sum, r) => sum + r[side].filter((io) => io.product === product).reduce((s, io) => s + perMinute(io, r), 0), 0)
    const rate = groupRate(oneBuilding / Math.max(1, recipes.length), running.length, time?.working)
    return (
      <PanelChip
        key={product}
        id={product}
        name={names(product)}
        detail={rate.full > 0 ? `${rate.ran != null ? `${fmt(rate.ran)} of ` : ""}${fmt(rate.full)}/min` : undefined}
        onClick={() => onGo({ kind: "product", id: product, name: names(product) })}
      />
    )
  }
  const products = (side: "outputs" | "inputs") => [...new Set(recipes.flatMap((r) => r[side].map((io) => io.product)))]

  return (
    <>
      <SheetHeader className="border-b pr-12">
        <SheetTitle className="flex flex-wrap items-center gap-2">
          <ProtoIcon id={item.building} fallback={FactoryIcon} className="size-5" />
          {item.name}
          {data && <span className="font-normal text-muted-foreground">× {machines.length}</span>}
        </SheetTitle>
        <SheetDescription>{recipeIds.map(recipeName).join(", ") || "Machine group"} · last game month</SheetDescription>
      </SheetHeader>
      <div className="flex flex-col gap-6 overflow-y-auto p-4">
        {error && !data ? (
          <p className="text-sm text-muted-foreground">The machines could not be read.</p>
        ) : !data ? (
          <Skeleton className="h-40 w-full" />
        ) : (
          <>
            <div className="flex flex-col gap-2">
              <div className="flex flex-wrap items-center gap-2">
                {groups.some((g) => g.disposal) && <DisposalBadge />}
                <PausedBadge paused={paused} count={machines.length} />
                {flags.map((f) => (
                  <FlagBadge key={f} flag={f} />
                ))}
              </div>
              <ProductivityBar time={time} size="tall" />
              <TimeLegend />
            </div>

            <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <Tile
                label={picked ? `Working, #${picked.id}` : "Working"}
                value={workingText(picked ? picked.lastMonth : time)}
                sub={pausedSub(picked ? picked.lastMonth : time)}
              />
              <Tile label="Power" value={kw > 0 ? power(kw * running.length) : "None"} sub={kw > 0 ? `${running.length} × ${power(kw)}` : undefined} />
              <Tile
                label="Workers"
                value={building ? fmt(building.workers * running.length, 0) : "–"}
                sub={building && building.workers > 0 ? `${running.length} × ${building.workers}` : undefined}
              />
              <Tile
                label="Maintenance"
                value={maintenance > 0 ? `${fmt(maintenance * running.length)}/mo` : building ? "None" : "–"}
                sub={
                  building?.maintenanceProduct && maintenance > 0 ? (
                    <button
                      type="button"
                      className="underline decoration-muted-foreground/50 underline-offset-2 hover:decoration-foreground"
                      onClick={() => onGo({ kind: "product", id: building.maintenanceProduct!, name: names(building.maintenanceProduct) })}
                    >
                      {names(building.maintenanceProduct)}
                    </button>
                  ) : undefined
                }
              />
            </dl>

            <div className="flex flex-col gap-2">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <h3 className="flex items-center gap-2 text-sm font-medium">
                  {period === "months" ? "Each month" : "Each year"}
                  {picked ? (
                    <span className="inline-flex items-center gap-1 rounded-full border bg-muted/40 py-0.5 pr-1 pl-2.5 text-xs font-normal">
                      #{picked.id}
                      <button
                        type="button"
                        className="rounded-full p-0.5 hover:bg-muted"
                        onClick={() => setPickedId(undefined)}
                        aria-label="Back to all buildings"
                      >
                        <XIcon className="size-3" />
                      </button>
                    </span>
                  ) : (
                    <span className="text-xs font-normal text-muted-foreground">
                      {machines.length > 1 ? `average of ${machines.length} buildings; pick one below` : ""}
                    </span>
                  )}
                </h3>
                <ToggleGroup type="single" variant="outline" size="sm" value={period} onValueChange={(v) => v && setPeriod(v as Period)}>
                  <ToggleGroupItem value="months">Months</ToggleGroupItem>
                  <ToggleGroupItem value="years">Years</ToggleGroupItem>
                </ToggleGroup>
              </div>
              <HistoryChart history={history} period={period} />
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
              <ChipGroup title="Makes">{products("outputs").map((p) => flowChip(p, "outputs"))}</ChipGroup>
              <ChipGroup title="Uses">{products("inputs").map((p) => flowChip(p, "inputs"))}</ChipGroup>
            </div>

            <div className="flex flex-col gap-2">
              <div className="flex items-baseline gap-2">
                <h3 className="text-sm font-medium">Buildings</h3>
                {ids.length > 0 && <ShowOnMap href={groupMapHref(ids, item.name)} count={ids.length} />}
              </div>
              {machines.length === 0 ? (
                <p className="text-sm text-muted-foreground">None placed now.</p>
              ) : (
                <ul className="flex flex-col divide-y rounded-lg border">
                  {machines.map((m) => (
                    <BuildingRow
                      key={m.id}
                      machine={m}
                      period={period}
                      picked={m.id === pickedId}
                      onPick={() => setPickedId((id) => (id === m.id ? undefined : m.id))}
                    />
                  ))}
                </ul>
              )}
            </div>

            {building && <Footer building={building} recipes={recipes} names={names} onGo={onGo} />}
          </>
        )}
      </div>
    </>
  )
}

/** The bars of the game's productivity window, split by why the time went: worked, starved, output full, cannot work. */
function HistoryChart({ history, period }: { history: Productivity[]; period: Period }) {
  if (history.length === 0) {
    return <p className="text-sm text-muted-foreground">No full {period === "months" ? "month" : "year"} yet.</p>
  }
  const unit = period === "months" ? "month" : "year"
  const points = history.map((p, i) => {
    const age = history.length - 1 - i
    return { label: age === 0 ? `Last ${unit}` : `−${age}`, ...p }
  })
  return (
    <ChartContainer config={HISTORY_CONFIG} className="aspect-auto h-44 w-full">
      <BarChart data={points} margin={{ left: 0, right: 8, top: 8 }} barCategoryGap="18%">
        <CartesianGrid vertical={false} />
        <XAxis dataKey="label" tickLine={false} axisLine={false} tickMargin={8} minTickGap={8} />
        <YAxis tickLine={false} axisLine={false} width={40} domain={[0, 100]} ticks={[0, 25, 50, 75, 100]} tickFormatter={(v: number) => `${v}%`} />
        <ChartTooltip cursor={{ fillOpacity: 0.15 }} content={
            <ChartTooltipContent
              formatter={(value, name) => (
                <div className="flex w-full items-center gap-2">
                  <span className="size-2.5 shrink-0 rounded-[2px]" style={{ background: `var(--color-${name})` }} />
                  <span className="text-muted-foreground">{HISTORY_CONFIG[name as keyof typeof HISTORY_CONFIG]?.label ?? name}</span>
                  <span className="ml-auto font-mono font-medium tabular-nums">{fmt(Number(value), 0)}%</span>
                </div>
              )}
            />
          } />
        {TIME_STATES.map((s) => (
          <Bar key={s.key} dataKey={s.key} stackId="time" fill={`var(--color-${s.key})`} isAnimationActive={false} />
        ))}
      </BarChart>
    </ChartContainer>
  )
}

function ChipGroup({ title, children }: { title: string; children: ReactNode[] }) {
  return (
    <div className="flex flex-col gap-2">
      <span className="text-xs font-medium tracking-wide text-muted-foreground uppercase">{title}</span>
      {children.length === 0 ? <span className="text-sm text-muted-foreground">Nothing</span> : <div className="flex flex-wrap gap-2">{children}</div>}
    </div>
  )
}

/**
 * One building of the group, which is also the picker: its state, a strip of its months (to spot the odd one out),
 * how much of last month it worked, and a pin to find it on the map.
 */
function BuildingRow({ machine: m, period, picked, onPick }: { machine: Machine; period: Period; picked: boolean; onPick: () => void }) {
  const tone = STATUS_TONE[m.status]
  return (
    <li className={cn("flex items-center gap-2 pr-3 text-sm", picked && "bg-muted")}>
      <button
        type="button"
        onClick={onPick}
        aria-pressed={picked}
        className="flex min-w-0 flex-1 items-center gap-3 py-2 pl-3 text-left outline-none hover:bg-muted/60 focus-visible:ring-2 focus-visible:ring-ring"
      >
        {tone ? <StatusDot tone={tone} /> : <span className="size-2 shrink-0 rounded-full bg-muted-foreground/40" aria-hidden />}
        <span className="w-28 shrink-0">{MACHINE_STATUS_LABEL[m.status]}</span>
        <span className="w-14 shrink-0 text-muted-foreground tabular-nums">#{m.id}</span>
        <Strip history={m[period] ?? []} />
        <span className="ml-auto w-12 text-right text-muted-foreground tabular-nums">{workingText(m.lastMonth)}</span>
      </button>
      <Link
        href={selectMapHref(m.id)}
        className="inline-flex shrink-0 items-center gap-1 text-xs text-muted-foreground hover:text-foreground"
        aria-label={`Show #${m.id} on the map`}
      >
        <MapPinIcon className="size-3.5" />
        Map
      </Link>
    </li>
  )
}

/** Last month's working share of the time not paused, or "Paused" when it was paused throughout. */
function workingText(t: Productivity | undefined): string {
  return !t ? "–" : pausedThroughout(t) ? "Paused" : pct(t.working)
}

function pausedSub(t: Productivity | undefined): string {
  if (!t || !t.paused) return "last month"
  return pausedThroughout(t) ? "all last month" : `last month, of the time not paused (${pct(t.paused)} paused)`
}

/** Twelve tiny bars, newest on the right, each split like the chart: a glance at how a building's months went. */
function Strip({ history }: { history: Productivity[] }) {
  const slots = [...Array.from({ length: Math.max(0, 12 - history.length) }, () => undefined), ...history.slice(-12)]
  return (
    <span className="hidden h-4 items-end gap-px sm:flex" aria-hidden>
      {slots.map((p, i) => (
        <span key={i} className="flex h-full w-1.5 flex-col-reverse overflow-hidden rounded-[1px] bg-muted">
          {p &&
            TIME_STATES.map((s) => (
              <span key={s.key} style={{ height: `${p[s.key]}%`, background: `var(--status-${s.tone})` }} />
            ))}
        </span>
      ))}
    </span>
  )
}

/** What the building is: its tier, what it upgrades to (opens in the panel), and what one costs to build. */
function Footer({
  building,
  recipes,
  names,
  onGo,
}: {
  building: GameBuilding
  recipes: GameRecipe[]
  names: (id?: string) => string
  onGo: (item: PanelItem) => void
}) {
  return (
    <div className="flex flex-col gap-2 border-t pt-4 text-sm">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
        {building.tier != null && <span className="text-muted-foreground">Tier {building.tier}</span>}
        {building.nextTier && (
          <span className="flex items-center gap-2 text-muted-foreground">
            Upgrades to
            <PanelChip
              id={building.nextTier}
              name={names(building.nextTier)}
              fallback={FactoryIcon}
              onClick={() => onGo({ kind: "machine", building: building.nextTier!, recipes: recipes.map((r) => r.recipeId), name: names(building.nextTier) })}
            />
          </span>
        )}
      </div>
      {building.buildCosts.length > 0 && (
        <div className="flex flex-wrap items-center gap-2">
          <span className="text-muted-foreground">Build cost</span>
          {building.buildCosts.map((c) => (
            <PanelChip
              key={c.product}
              id={c.product}
              name={names(c.product)}
              detail={fmt(c.quantity, 0)}
              onClick={() => onGo({ kind: "product", id: c.product, name: names(c.product) })}
            />
          ))}
        </div>
      )}
    </div>
  )
}

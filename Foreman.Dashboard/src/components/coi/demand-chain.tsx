"use client"

import { CircleCheckIcon, ZapIcon } from "lucide-react"

import { fmt, fmtMinutes } from "@/lib/coi/derive"
import type { VitalsDemand, VitalsProvider, VitalsSupply } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { FillMeter } from "./fill-meter"
import { usePanel } from "./detail-panel"
import { ProtoIcon } from "./proto-icon"
import { ProductLink, ProviderBlock, RANK, SupplyBlock, TEXT, runsOut } from "./supply-block"

const mw = (kw: number) => `${(kw / 1000).toFixed(1)} MW`

/** An amount in the demand's unit: "1.6 MW", "330/min". `bare` drops the unit (the first of "0.4 / 0.8 MW"). */
const amount = (unit: VitalsDemand["unit"], v: number, bare = false) =>
  unit === "kW" ? (bare ? (v / 1000).toFixed(1) : mw(v)) : bare ? fmt(v, 0) : `${fmt(v, 0)}/min`

/** The demand line: what is asked against what can be given (power), or needs, makes and the stock between (maintenance). */
function DemandLine({ demand: d }: { demand: VitalsDemand }) {
  if (d.made == null || !d.stock) {
    const spare = d.available - d.used
    return (
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <span>
          Using <span className="font-medium tabular-nums">{amount(d.unit, d.used)}</span> of{" "}
          <span className="tabular-nums">{amount(d.unit, d.available)}</span>
        </span>
        <FillMeter quantity={d.used} capacity={d.available} showAmount={false} className="w-28 min-w-0" />
        <span className="text-xs tabular-nums text-muted-foreground">{spare > 0 ? `${amount(d.unit, spare)} spare` : "nothing spare"}</span>
      </div>
    )
  }
  const short = d.used - d.made
  const s = d.stock
  return (
    <div className="flex flex-col gap-1">
      <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
        <span>
          Needs <span className="font-medium tabular-nums">{amount(d.unit, d.used)}</span>
        </span>
        <span>
          Makes <span className="font-medium tabular-nums">{amount(d.unit, d.made)}</span>
        </span>
        {d.waiting ? (
          <span className="text-xs text-muted-foreground">storage full, it waits</span>
        ) : (
          short > 0.5 && <span className={cn("text-xs font-medium tabular-nums", TEXT[s.level])}>{amount(d.unit, short)} short</span>
        )}
      </div>
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-xs">
        <span className="flex items-center gap-1.5 text-muted-foreground">
          <ProtoIcon id={s.product} className="size-3.5" />
          {s.name} stock
        </span>
        {s.capacity ? (
          <FillMeter quantity={s.now} capacity={s.capacity} className="w-48 min-w-0" />
        ) : (
          <span className="tabular-nums">{s.text ?? fmt(s.now, 0)}</span>
        )}
        {s.realMinutesLeft != null && (
          <span className={cn("font-medium tabular-nums", TEXT[s.level])}>empty in {fmtMinutes(s.realMinutesLeft)}</span>
        )}
      </div>
    </div>
  )
}

/** A provider's worst supply first: the one that decides how it is doing. */
const worst = (p: VitalsProvider) =>
  [...p.supplies].sort((a, b) => RANK[a.level] - RANK[b.level] || (a.realMinutesLeft ?? Infinity) - (b.realMinutesLeft ?? Infinity))

/**
 * A vital read as one chain: what is asked (demand), who gives it (providers), what they burn (supplies) and where
 * that comes from. A provider in trouble opens into its supply block; the rest stay one line each. `compact`
 * (Overview) keeps the demand line and one line per supply in trouble.
 */
export function DemandChain({ demand, compact = false }: { demand: VitalsDemand; compact?: boolean }) {
  const { open } = usePanel()
  const allSupplies = demand.providers.flatMap((p) => p.supplies)
  // The supply's own numbers show until the product stats arrive.
  const show = (s: VitalsSupply) => open({ kind: "product", id: s.product, name: s.name, stored: s.stored, made: s.madePerMonth, used: s.usedPerMonth })
  const showId = (id: string, name: string) => {
    const s = allSupplies.find((x) => x.product === id)
    open({ kind: "product", id, name, stored: s?.stored, made: s?.madePerMonth, used: s?.usedPerMonth })
  }
  const providers = [...demand.providers].sort((a, b) => RANK[a.level] - RANK[b.level] || b.output - a.output)
  const problems = providers.flatMap((p) => p.supplies.filter((s) => s.level !== "ok").map((s) => ({ provider: p, supply: s })))
  // Buildings standing still (generators switched off) with nothing running out behind them.
  const stopped = providers.filter((p) => p.working < p.count && p.level !== "ok" && !p.supplies.some((s) => s.level !== "ok"))

  return (
    <>
      <div className="flex flex-col gap-2">
        <DemandLine demand={demand} />

        {compact ? (
          <ul className="flex flex-col gap-1">
            {problems.map(({ provider, supply }) => (
              <li key={`${provider.building}-${supply.product}`} className="flex items-center gap-2">
                <ProductLink supply={supply} onOpen={show} />
                <span className="truncate text-xs text-muted-foreground">for {provider.name}</span>
                <span className={cn("ml-auto shrink-0 text-xs font-medium tabular-nums", TEXT[supply.level])}>{runsOut(supply)}</span>
              </li>
            ))}
            {stopped.map((p) => (
              <li key={p.building} className="flex items-center gap-2">
                <span className="truncate text-sm font-medium">{p.name}</span>
                <span className="truncate text-xs text-muted-foreground">{p.cause ?? p.note}</span>
                <span className={cn("ml-auto shrink-0 text-xs font-medium tabular-nums", TEXT[p.level])}>
                  {p.working} of {p.count} working
                </span>
              </li>
            ))}
            {problems.length === 0 && stopped.length === 0 && (
              <li className="text-xs text-muted-foreground">
                All {providers.length} {providers.length === 1 ? "provider" : "providers"} working
              </li>
            )}
          </ul>
        ) : (
          <ul className="flex flex-col gap-2">
            {providers.map((p) => (
              <ProviderItem key={p.building} area={demand.area} provider={p} unit={demand.unit} onOpen={show} onOpenId={showId} />
            ))}
          </ul>
        )}
      </div>
    </>
  )
}

/** One kind of provider: name and count, what it gives of its most, how it is doing; its supply block when in trouble. */
function ProviderItem({
  area,
  provider: p,
  unit,
  onOpen,
  onOpenId,
}: {
  area: string
  provider: VitalsProvider
  unit: VitalsDemand["unit"]
  onOpen: (s: VitalsSupply) => void
  onOpenId: (id: string, name: string) => void
}) {
  const supplies = worst(p)
  const trouble = supplies.filter((s) => s.level !== "ok")
  return (
    <li className="flex flex-col gap-2">
      <div className="grid grid-cols-[minmax(0,1fr)_auto] items-center gap-x-3 gap-y-1 @xl/main:grid-cols-[minmax(0,14rem)_9rem_minmax(0,1fr)]">
        <span className="flex min-w-0 items-center gap-1.5">
          <ProtoIcon id={p.building} fallback={ZapIcon} />
          <span className="truncate font-medium">{p.name}</span>
          {p.count > 0 && <span className="shrink-0 text-xs tabular-nums text-muted-foreground">×{p.count}</span>}
        </span>
        <span className="text-right text-xs tabular-nums @xl/main:text-left">
          {/* No fixed most (a fuel station hands out what is asked): the rate alone. */}
          {p.max > 0 ? (
            <>
              <span className="font-medium">{amount(unit, p.output, true)}</span>
              <span className="text-muted-foreground"> / {amount(unit, p.max)}</span>
            </>
          ) : (
            <span className="font-medium">{amount(unit, p.output)}</span>
          )}
        </span>
        {/* The building's own state only: its supplies get their own labelled line, so the two are not read as one. */}
        <span className="col-span-2 flex min-w-0 flex-wrap items-center gap-x-2 gap-y-0.5 text-xs @xl/main:col-span-1">
          {p.working < p.count ? (
            <span className={cn("font-medium", p.level === "ok" ? "text-status-warning" : TEXT[p.level])}>
              {p.working} of {p.count} working
            </span>
          ) : (
            <span className="flex items-center gap-1 text-muted-foreground">
              <CircleCheckIcon className="size-3.5 text-status-good" aria-hidden />
              working
            </span>
          )}
          {p.note && <span className="text-muted-foreground">{p.note}</span>}
        </span>
      </div>
      {supplies.length > 0 && (
        <div className="ml-6 flex min-w-0 flex-wrap items-center gap-x-3 gap-y-0.5 text-xs">
          <span className="text-muted-foreground">Runs on</span>
          {supplies.map((s) => (
            <span key={s.product} className="flex items-center gap-1">
              <ProductLink supply={s} onOpen={onOpen} quiet />
              {s.level === "ok" ? (
                <span className="flex items-center gap-1 text-muted-foreground">
                  <CircleCheckIcon className="size-3 text-status-good" aria-hidden />
                  holding
                </span>
              ) : (
                <span className={cn("font-medium", TEXT[s.level])}>{runsOut(s)}</span>
              )}
            </span>
          ))}
        </div>
      )}
      {/* The buildings themselves first: a stopped generator is the cause, before anything it burns. */}
      {p.level !== "ok" && p.cause && (
        <div className="ml-6">
          <ProviderBlock area={area} provider={p} onOpenInput={onOpenId} />
        </div>
      )}
      {/* Nested under its provider: the supply belongs to it (common region), not to a list of its own. */}
      {trouble.map((s) => (
        <div key={s.product} className="ml-6">
          <SupplyBlock area={area} supply={s} onOpen={onOpen} onOpenInput={onOpenId} />
        </div>
      ))}
    </li>
  )
}

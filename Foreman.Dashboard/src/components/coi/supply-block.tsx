"use client"

import { useMemo } from "react"
import Link from "next/link"
import { ChevronRightIcon, MapPinIcon, CircleCheckIcon, HourglassIcon, OctagonAlertIcon, TriangleAlertIcon, UtensilsIcon, WrenchIcon } from "lucide-react"

import { useNames, useSpeed, useStats } from "@/hooks/use-coi"
import { fmt, fmtMinutes, productRows } from "@/lib/coi/derive"
import { vitalsMapHref } from "@/lib/coi/map-link"
import type { VitalsLevel, VitalsProvider, VitalsSupply, VitalsSupplyFix, VitalsSupplyMember } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import type { ProductSheetProduct } from "./product-sheet"
import { ProtoIcon } from "./proto-icon"
import { StatusBadge } from "./status"

const TONE = { critical: "critical", watch: "warning", ok: "good" } as const
export const TEXT: Record<VitalsLevel, string> = {
  critical: "text-status-critical",
  watch: "text-status-warning",
  ok: "text-muted-foreground",
}
const ICON = { critical: OctagonAlertIcon, watch: TriangleAlertIcon, ok: CircleCheckIcon }
export const RANK: Record<VitalsLevel, number> = { critical: 0, watch: 1, ok: 2 }

/**
 * When it runs out, in the fewest words: "empty in ~29 min", "empty now". A supply with no stock, or one the game cannot
 * store (steam: what sits in the pipes is not a stock), runs out when what its makers burn does, so its minutes come
 * first; made as fast as used it is "fed by pipe".
 */
export const runsOut = (s: VitalsSupply) =>
  s.realMinutesLeft != null
    ? `empty in ${fmtMinutes(s.realMinutesLeft)}`
    : s.fedStraight
      ? "fed by pipe"
      : s.stored <= 0
        ? "empty now"
        : "holding"

/**
 * The flyout's numbers from the same product stats as the Products page, so they match there; the supply's own
 * numbers until the stats arrive.
 */
export function useSheetProduct(open: { id: string; name: string } | null, supplies: VitalsSupply[]): ProductSheetProduct | null {
  const { data } = useStats()
  const names = useNames()
  const speed = useSpeed()
  const rows = useMemo(() => (data ? productRows(data, names, "lastMonth", undefined, speed) : []), [data, names, speed])
  if (!open) return null
  const row = rows.find((r) => r.id === open.id)
  if (row) return row
  const s = supplies.find((x) => x.product === open.id)
  return { id: open.id, name: open.name, stored: s?.stored ?? 0, made: s?.madePerMonth ?? 0, used: s?.usedPerMonth ?? 0 }
}

/** A product's icon and name that opens its flyout; a group (not a product, no flyout) as plain text. */
export function ProductLink({ supply: s, onOpen, quiet = false }: { supply: VitalsSupply; onOpen: (s: VitalsSupply) => void; quiet?: boolean }) {
  if (s.members) {
    return (
      <span className={cn("inline-flex min-w-0 items-center gap-1.5", quiet ? "text-xs" : "font-medium")}>
        <UtensilsIcon aria-hidden className={cn("shrink-0 text-muted-foreground", quiet ? "size-3.5" : "size-4")} />
        <span className="truncate">{s.name}</span>
      </span>
    )
  }
  return (
    <button
      type="button"
      onClick={() => onOpen(s)}
      className={cn(
        "inline-flex min-w-0 items-center gap-1.5 rounded-sm text-left underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring",
        quiet ? "text-xs" : "font-medium",
      )}
    >
      <ProtoIcon id={s.product} className={quiet ? "size-3.5" : undefined} />
      <span className="truncate">{s.name}</span>
    </button>
  )
}

/**
 * Show on map, next to the words that raised "where?": one click to the map with those buildings lit. "Show 4 on map"
 * says what the map will show; one building needs no number.
 */
export function ShowOnMap({ href, count }: { href: string; count: number }) {
  return (
    <Link
      href={href}
      className="ml-auto inline-flex shrink-0 items-center gap-1 rounded-sm text-xs font-medium text-primary underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
    >
      <MapPinIcon className="size-3.5" aria-hidden />
      {count > 1 ? `Show ${count} on map` : "Show on map"}
    </Link>
  )
}

export function SupplyBlock({
  area,
  supply: s,
  onOpen,
  onOpenInput,
}: {
  area: string
  supply: VitalsSupply
  onOpen: (s: VitalsSupply) => void
  onOpenInput: (id: string, name: string) => void
}) {
  const short = s.usedPerMonth - s.madePerMonth
  const ids = s.fix?.entities?.map((e) => e.id) ?? []
  const map = ids.length > 0 ? <ShowOnMap href={vitalsMapHref({ ids, vital: area, product: s.product })} count={ids.length} /> : undefined
  const Icon = s.stored <= 0 ? ICON[s.level] : HourglassIcon
  const CauseIcon = ICON[s.level]
  return (
    <div className={cn("flex flex-col gap-2 rounded-lg border-l-4 bg-muted/30 px-3 py-2.5", s.level === "critical" ? "border-l-status-critical" : "border-l-status-warning")}>
      {/* What, and when: the two things a glance must get. */}
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <ProductLink supply={s} onOpen={onOpen} />
        <span className="text-xs text-muted-foreground">for {s.usedBy}</span>
        <StatusBadge icon={Icon} tone={TONE[s.level]} className={cn("ml-auto font-medium tabular-nums", TEXT[s.level])}>
          {runsOut(s)}
        </StatusBadge>
      </div>

      {/* Why, right under what: the cause is read with the colour, before the numbers. */}
      {s.cause && (
        <p className={cn("flex flex-wrap items-center gap-x-1.5 gap-y-1 text-sm font-medium", TEXT[s.level])}>
          <CauseIcon className="size-4 shrink-0" aria-hidden />
          <span className="min-w-0">{s.cause}</span>
          {map}
        </p>
      )}

      {/* The numbers, labelled, side by side: the gap is visible without reading a sentence. */}
      <dl className="grid grid-cols-4 gap-2 text-sm">
        <Figure label="Make" value={`${fmt(s.madePerMonth)}/min`} />
        <Figure label={s.members ? "Eaten" : "Use"} value={`${fmt(s.usedPerMonth)}/min`} />
        <Figure label="Short" value={short > 0 ? `${fmt(short)}/min` : "–"} className={short > 0 ? TEXT[s.level] : undefined} />
        <Figure label="Stock" value={s.fedStraight ? (s.stored <= 0 ? "none, fed by pipe" : `${fmt(s.stored, 0)} in pipes`) : fmt(s.stored, 0)} />
      </dl>

      {/* A group of more than one: which to make more of, marked so the eye joins it to the fix. One alone would repeat the figures. */}
      {s.members && s.members.length > 1 && <MemberTable members={s.members} target={s.fix?.product} level={s.level} onOpen={onOpenInput} />}

      {/* Where it comes from, in the order it flows: upstream above, downstream below. */}
      {s.from && s.from.length > 0 && (
        <div className="flex flex-col gap-0.5 text-xs">
          <span className="text-muted-foreground">Comes from</span>
          <span className="flex flex-wrap items-center gap-1">
            {s.from.map((step) => (
              <span key={step.id} className="flex items-center gap-1">
                {step.kind === "product" ? (
                  <button
                    type="button"
                    onClick={() => onOpenInput(step.id, step.name)}
                    className="inline-flex items-center gap-1 rounded-sm underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
                  >
                    <ProtoIcon id={step.id} className="size-3.5" />
                    {step.name}
                  </button>
                ) : (
                  <span className="inline-flex items-center gap-1">
                    <ProtoIcon id={step.id} className="size-3.5" />
                    {step.name}
                  </span>
                )}
                <ChevronRightIcon className="size-3 text-muted-foreground" aria-hidden />
              </span>
            ))}
            <span className="font-medium">{s.name}</span>
          </span>
        </div>
      )}

      {/* What stops, in order: why it matters. */}
      {s.impact.length > 0 && (
        <div className="flex flex-col gap-0.5 text-xs">
          <span className="text-muted-foreground">If it runs out</span>
          <span className="flex flex-wrap items-center gap-1">
            {s.impact.map((step, i) => (
              <span key={step} className="flex items-center gap-1">
                {i > 0 && <ChevronRightIcon className="size-3 text-muted-foreground" aria-hidden />}
                {step}
              </span>
            ))}
          </span>
          {s.impactNote && <span className="text-muted-foreground">{s.impactNote}</span>}
        </div>
      )}

      {/* One action. */}
      {s.fix && <FixLine fix={s.fix} onOpenInput={onOpenInput} map={s.cause ? undefined : map} />}
    </div>
  )
}

/**
 * The products in a group, aligned so Make and Eaten compare down the columns. Only a short product gets colour; the
 * one the fix names gets the wrench.
 */
function MemberTable({
  members,
  target,
  level,
  onOpen,
}: {
  members: VitalsSupplyMember[]
  target?: string
  level: VitalsLevel
  onOpen: (id: string, name: string) => void
}) {
  return (
    <table className="w-full max-w-md text-xs">
      <thead className="text-muted-foreground">
        <tr>
          <th scope="col" className="py-0.5 text-left font-normal">
            In this group
          </th>
          <th scope="col" className="w-20 py-0.5 text-right font-normal">
            Make
          </th>
          <th scope="col" className="w-20 py-0.5 text-right font-normal">
            Eaten
          </th>
          <th scope="col" className="w-20 py-0.5 text-right font-normal">
            Stock
          </th>
        </tr>
      </thead>
      <tbody className="tabular-nums">
        {members.map((m) => {
          const short = m.usedPerMonth > m.madePerMonth + 0.01
          const isTarget = m.product === target
          return (
            <tr key={m.product} className={cn(isTarget && "font-medium")}>
              <td className="py-0.5">
                <span className="inline-flex items-center gap-1.5">
                  <button
                    type="button"
                    onClick={() => onOpen(m.product, m.name)}
                    className="inline-flex items-center gap-1.5 rounded-sm underline-offset-4 outline-none hover:underline focus-visible:ring-2 focus-visible:ring-ring"
                  >
                    <ProtoIcon id={m.product} className="size-3.5" />
                    {m.name}
                  </button>
                  {isTarget && <WrenchIcon className="size-3.5 text-primary" aria-label="the fix is about this one" />}
                </span>
              </td>
              <td className="py-0.5 text-right">{fmt(m.madePerMonth)}/min</td>
              <td className={cn("py-0.5 text-right", short && TEXT[level])}>{fmt(m.usedPerMonth)}/min</td>
              <td className="py-0.5 text-right">{fmt(m.stored, 0)}</td>
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

function Figure({ label, value, className }: { label: string; value: string; className?: string }) {
  return (
    <div className="flex min-w-0 flex-col">
      <dt className="text-xs text-muted-foreground">{label}</dt>
      <dd className={cn("truncate font-medium tabular-nums", className)}>{value}</dd>
    </div>
  )
}

/**
 * The buildings themselves in trouble (generators paused or off), framed like a supply in trouble so the eye reads
 * them the same way: what and how many, why, what happens meanwhile, the one fix.
 */
export function ProviderBlock({
  area,
  provider: p,
  onOpenInput,
}: {
  area: string
  provider: VitalsProvider
  onOpenInput: (id: string, name: string) => void
}) {
  const CauseIcon = ICON[p.level]
  const ids = p.fix?.entities?.map((e) => e.id) ?? []
  const map = ids.length > 0 ? <ShowOnMap href={vitalsMapHref({ ids, vital: area, building: p.building })} count={ids.length} /> : undefined
  return (
    <div className={cn("flex flex-col gap-2 rounded-lg border-l-4 bg-muted/30 px-3 py-2.5", p.level === "critical" ? "border-l-status-critical" : "border-l-status-warning")}>
      <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
        <span className="flex items-center gap-1.5 font-medium">
          <ProtoIcon id={p.building} />
          {p.name}
        </span>
        <StatusBadge icon={CauseIcon} tone={TONE[p.level]} className={cn("ml-auto font-medium tabular-nums", TEXT[p.level])}>
          {p.working} of {p.count} working
        </StatusBadge>
      </div>

      {p.cause && (
        <p className={cn("flex flex-wrap items-center gap-x-1.5 gap-y-1 text-sm font-medium", TEXT[p.level])}>
          <CauseIcon className="size-4 shrink-0" aria-hidden />
          <span className="min-w-0">{p.cause}</span>
          {map}
        </p>
      )}

      {p.impact && p.impact.length > 0 && (
        <div className="flex flex-col gap-0.5 text-xs">
          <span className="text-muted-foreground">Until then</span>
          <span className="flex flex-wrap items-center gap-1">
            {p.impact.map((step, i) => (
              <span key={step} className="flex items-center gap-1">
                {i > 0 && <ChevronRightIcon className="size-3 text-muted-foreground" aria-hidden />}
                {step}
              </span>
            ))}
          </span>
        </div>
      )}

      {p.fix && <FixLine fix={p.fix} onOpenInput={onOpenInput} map={p.cause ? undefined : map} />}
    </div>
  )
}

/** The one action; `map` is Show on map, here only when there is no cause line to carry it. */
function FixLine({ fix, onOpenInput, map }: { fix: VitalsSupplyFix; onOpenInput: (id: string, name: string) => void; map?: React.ReactNode }) {
  const of = fix.of != null && fix.of > 1 ? ` (${fix.count} of ${fix.of})` : ""
  let body: React.ReactNode
  switch (fix.action) {
    case "feedInput":
      body = (
        <>
          Get more{" "}
          {fix.input ? (
            <button
              type="button"
              onClick={() => onOpenInput(fix.input!, fix.inputName ?? fix.input!)}
              className="inline-flex items-center gap-1 rounded-sm font-medium underline underline-offset-4 outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              <ProtoIcon id={fix.input} className="size-3.5" />
              {fix.inputName}
            </button>
          ) : (
            "its input"
          )}
          {" "}to {fix.buildingName}
          {of}
        </>
      )
      break
    case "unpause":
      body = `Unpause ${fix.count} ${fix.buildingName}${of}`
      break
    case "restore":
      body = `${fix.buildingName}${of}: ${fix.reason ?? "start it again"}`
      break
    case "addBuildings":
      body = `Build ${fix.count} more ${fix.buildingName}: ${fix.of === 1 ? "the one there works" : "the ones there work"} flat out`
      break
    case "build":
      body = `Build a ${fix.buildingName}: nothing makes it yet`
      break
    case "finishBuilding":
      body = `Finish building ${fix.count} ${fix.buildingName}: placed, not built yet${fix.reason ? `; ${fix.reason}` : ""}`
      break
    // Made but stuck in its maker: get it to where it is needed, by trucks (keep-full) or a pipe/belt.
    case "addStorage":
      body = fix.consumerName
        ? `Put a ${fix.productName} storage next to the ${fix.consumerName}, connect it to them, and raise its keep-full slider so trucks bring ${fix.productName} from the ${fix.buildingName}`
        : `Build a ${fix.productName} storage and raise its keep-full slider so trucks bring ${fix.productName} from the ${fix.buildingName}; vehicles refuel there`
      break
    case "raiseKeepFull":
      body = `Raise the keep-full slider on ${fix.storageName} (now ${fix.keepFullPercent ?? 0}%) so trucks bring ${fix.productName} from the ${fix.buildingName}`
      break
    case "storageFull":
      body = `${fix.storageName} is full and nothing takes from it: connect it to the ${fix.consumerName ?? "buildings that need it"}, or lower its export slider so trucks take ${fix.productName} there`
      break
  }
  return (
    <div className="flex items-start gap-2 rounded-md border bg-background px-2.5 py-1.5 text-sm">
      <WrenchIcon className="mt-0.5 size-4 shrink-0 text-primary" aria-hidden />
      <span>
        <span className="font-medium">Fix: </span>
        {/* Which food to make more of, when the fix is more buildings; a stopped one names its building already. */}
        {fix.product && (fix.action === "addBuildings" || fix.action === "build" || fix.action === "finishBuilding") && (
          <>
            make more{" "}
            <button
              type="button"
              onClick={() => onOpenInput(fix.product!, fix.productName ?? fix.product!)}
              className="inline-flex items-center gap-1 rounded-sm font-medium underline underline-offset-4 outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              <ProtoIcon id={fix.product} className="size-3.5" />
              {fix.productName}
            </button>
            .{" "}
          </>
        )}
        {body}
      </span>
      {map}
    </div>
  )
}

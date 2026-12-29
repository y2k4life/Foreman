"use client"

import type { ReactNode } from "react"

import { Skeleton } from "@/components/ui/skeleton"
import { useSources } from "@/hooks/use-coi"
import { fmt, readableId } from "@/lib/coi/derive"
import type { ProductSources, SourceRow, SourcesSide } from "@/lib/coi/types"

/** Where a product came from and went last month, by building and recipe (the game's sources route). */
export function Sources({
  id,
  title = "Where it comes from and goes",
  produced = "Produced by",
  consumed = "Consumed by",
  columns = false,
  emptyMade,
  onOpenMachine,
}: {
  id: string
  title?: string
  produced?: string
  consumed?: string
  /** Made and used side by side (on a wide panel) instead of one above the other. */
  columns?: boolean
  /** Shown under "Nothing last month" when nothing made it: why (its makers starved, paused, ...). */
  emptyMade?: ReactNode
  /** Makes each machine row a link (to its panel): the building, the recipe and the name shown. */
  onOpenMachine?: (building: string, recipe: string | undefined, name: string) => void
}) {
  const { data, error } = useSources(id, "lastMonth")
  const entry = data?.products[id]
  return (
    <div className="flex flex-col gap-4">
      <div>
        <h3 className="text-sm font-medium">{title}</h3>
        <p className="text-xs text-muted-foreground">Last month, by building and recipe</p>
      </div>
      {error ? (
        <p className="text-sm text-muted-foreground">Sources are not available.</p>
      ) : !data || !entry ? (
        <Skeleton className="h-32 w-full" />
      ) : (
        <div className={columns ? "grid gap-6 sm:grid-cols-2" : "flex flex-col gap-4"}>
          <SourceList title={produced} side={entry.produced} names={data.names} color="var(--chart-1)" empty={emptyMade} onOpenMachine={onOpenMachine} />
          <SourceList title={consumed} side={entry.consumed} names={data.names} color="var(--chart-2)" onOpenMachine={onOpenMachine} />
        </div>
      )}
    </div>
  )
}

function sourceLabel(row: SourceRow, names: ProductSources["names"]) {
  const name = (key?: string) => (key ? (names[key] ?? readableId(key)) : undefined)
  if (row.type === "recipe") return { who: name(row.machine) ?? "Machine", how: name(row.recipe) }
  if (row.entity) return { who: name(row.entity)!, how: undefined }
  return { who: row.type.charAt(0).toUpperCase() + readableId(row.type).slice(1).toLowerCase(), how: undefined }
}

/** Each source as a share bar of the side's total, largest first. */
function SourceList({
  title,
  side,
  names,
  color,
  empty,
  onOpenMachine,
}: {
  title: string
  side: SourcesSide
  names: ProductSources["names"]
  color: string
  empty?: ReactNode
  onOpenMachine?: (building: string, recipe: string | undefined, name: string) => void
}) {
  const rows = [...side.rows].sort((a, b) => b.quantity - a.quantity)
  // The game leaves dumped products out of the consumed total but still lists the dump as a row.
  const total = Math.max(side.total, rows.reduce((sum, r) => sum + r.quantity, 0))
  return (
    <div className="flex flex-col gap-2">
      <div className="flex items-baseline justify-between text-xs text-muted-foreground">
        <span className="font-medium uppercase tracking-wide">{title}</span>
        <span className="tabular-nums">{fmt(total)} total</span>
      </div>
      {rows.length === 0 && (
        <p className="flex flex-col gap-0.5 text-sm text-muted-foreground">
          Nothing last month.
          {empty}
        </p>
      )}
      {rows.map((row, i) => {
        const { who, how } = sourceLabel(row, names)
        const share = total > 0 ? (100 * row.quantity) / total : 0
        return (
          <div key={i} className="flex flex-col gap-1">
            <div className="flex items-baseline gap-2 text-sm">
              {onOpenMachine && row.type === "recipe" && row.machine ? (
                <button
                  type="button"
                  className="truncate font-medium underline decoration-muted-foreground/50 underline-offset-2 hover:decoration-foreground"
                  onClick={() => onOpenMachine(row.machine!, row.recipe, who)}
                >
                  {who}
                </button>
              ) : (
                <span className="truncate">{who}</span>
              )}
              {how && <span className="truncate text-xs text-muted-foreground">{how}</span>}
              <span className="ml-auto tabular-nums">{fmt(row.quantity)}</span>
            </div>
            <div className="h-1.5 w-full rounded-full bg-muted">
              <div className="h-full rounded-full" style={{ width: `${share}%`, background: color }} />
            </div>
          </div>
        )
      })}
    </div>
  )
}

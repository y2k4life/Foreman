"use client"

import { useMemo } from "react"
import { WarehouseIcon } from "lucide-react"

import { useNetwork } from "@/hooks/use-coi"
import { fmt, nodeName, storagesOf } from "@/lib/coi/derive"
import { groupMapHref } from "@/lib/coi/map-link"
import type { PanelItem } from "@/lib/coi/panel-trail"

import { FillMeter } from "./fill-meter"
import { ProtoIcon } from "./proto-icon"
import { StorageBadge } from "./status"
import { ShowOnMap } from "./supply-block"

/**
 * The storages holding a product, fullest last so the one about to run dry is first: each with its fill, and a click
 * opens its panel. "Show N on map" lights them all.
 */
export function StoredIn({ id, onGo }: { id: string; onGo: (item: PanelItem) => void }) {
  const { data: network, graph } = useNetwork()
  const storages = useMemo(
    () => (network && graph ? storagesOf(network, graph).filter((s) => s.node.product === id).sort((a, b) => a.fill - b.fill || a.node.id - b.node.id) : []),
    [network, graph, id],
  )
  if (!network) return null
  return (
    <div className="flex flex-col gap-2">
      <div className="flex items-baseline gap-2">
        <h3 className="text-sm font-medium">Stored in</h3>
        {storages.length > 0 && (
          <span className="text-xs text-muted-foreground">
            {storages.length} {storages.length === 1 ? "storage" : "storages"}, {fmt(storages.reduce((sum, s) => sum + (s.node.capacity ?? 0), 0), 0)} room
          </span>
        )}
        {storages.length > 0 && <ShowOnMap href={groupMapHref(storages.map((s) => s.node.id), "Stored in")} count={storages.length} />}
      </div>
      {storages.length === 0 ? (
        <p className="text-sm text-muted-foreground">No storage holds it.</p>
      ) : (
        <ul className="flex flex-col divide-y rounded-lg border">
          {storages.map((s) => (
            <li key={s.node.id}>
              <button
                type="button"
                onClick={() => onGo({ kind: "storage", id: s.node.id, name: nodeName(s.node) })}
                className="flex w-full items-center gap-3 px-3 py-2 text-left text-sm outline-none hover:bg-muted/60 focus-visible:ring-2 focus-visible:ring-ring"
              >
                <ProtoIcon id={s.node.building} fallback={WarehouseIcon} />
                <span className="min-w-0 flex-1 truncate font-medium">{nodeName(s.node)}</span>
                <span className="w-14 shrink-0 text-muted-foreground tabular-nums">#{s.node.id}</span>
                <FillMeter quantity={s.node.quantity ?? 0} capacity={s.node.capacity ?? 0} className="w-48 shrink-0" />
                <span className="w-20 shrink-0">{s.status !== "ok" && <StorageBadge status={s.status} />}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

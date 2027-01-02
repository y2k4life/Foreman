"use client"

import { useMemo } from "react"
import Link from "next/link"
import { MapPinIcon, TruckIcon, WarehouseIcon } from "lucide-react"

import { SheetDescription, SheetHeader, SheetTitle } from "@/components/ui/sheet"
import { Skeleton } from "@/components/ui/skeleton"
import { useNames, useNetwork } from "@/hooks/use-coi"
import { fmt, nodeName, pct, storagesOf, type StorageView } from "@/lib/coi/derive"
import { groupMapHref, selectMapHref } from "@/lib/coi/map-link"
import type { PanelItem } from "@/lib/coi/panel-trail"
import { storageGroupsOf, type StorageGroup } from "@/lib/coi/storage-groups"
import { storageInfo, storageLabel } from "@/lib/coi/storage-info"

import { FillMeter } from "./fill-meter"
import { NodeLink, PANEL_LINK } from "./node-link"
import { PanelChip } from "./panel-chip"
import { Tile } from "./product-sheet"
import { ProtoIcon } from "./proto-icon"
import { StatusBadge, StorageBadge } from "./status"
import { ShowOnMap } from "./supply-block"

export type StorageGroupItem = Extract<PanelItem, { kind: "storages" }>

const ROMAN = ["", "I", "II", "III", "IV"]
const KIND_NAME = { Unit: "Unit storage", Loose: "Loose storage", Fluid: "Fluid storage", Other: "Storage" } as const

/** "5 × I, 2 × II": the tier mix of a group; "Tier II" for a group of one. */
export const tierMix = (g: StorageGroup) =>
  g.storages.length === 1 && g.tiers[0] ? `Tier ${ROMAN[g.tiers[0][0]] ?? g.tiers[0][0]}` : g.tiers.map(([tier, count]) => `${count} × ${ROMAN[tier] ?? tier}`).join(", ")
/** "Loose storage": what a group is, by its storages' kind. */
export const groupKindName = (g: StorageGroup) => KIND_NAME[g.kind]

/**
 * The storages holding one product, as the machine panel shows a machine group: the totals, what limits them, and each
 * storage with its fill and what feeds it and what it feeds, trouble first. A storage opens its own panel.
 */
export function StorageGroupPanel({ item, onGo }: { item: StorageGroupItem; onGo: (item: PanelItem) => void }) {
  const { data: network, graph, error } = useNetwork()
  const names = useNames()
  const group = useMemo(
    () => (network && graph ? storageGroupsOf(storagesOf(network, graph)).find((g) => g.product === item.product) : undefined),
    [network, graph, item.product],
  )
  const power = group ? group.storages.reduce((sum, s) => sum + storageInfo(s.node.building).powerKw, 0) : 0
  const ids = group?.storages.map((s) => s.node.id) ?? []

  return (
    <>
      <SheetHeader className="border-b pr-12">
        <SheetTitle className="flex flex-wrap items-center gap-2">
          <ProtoIcon id={item.product ?? ""} fallback={WarehouseIcon} className="size-5" />
          {item.name}
          {group && <span className="font-normal text-muted-foreground">× {group.storages.length}</span>}
        </SheetTitle>
        <SheetDescription>{group ? `${groupKindName(group)} · ${tierMix(group)}` : "Storages"}</SheetDescription>
      </SheetHeader>
      <div className="flex flex-col gap-6 overflow-y-auto p-4">
        {error && !network ? (
          <p className="text-sm text-muted-foreground">The storages could not be read.</p>
        ) : !network ? (
          <Skeleton className="h-40 w-full" />
        ) : !group ? (
          <p className="text-sm text-muted-foreground">No storage holds it now.</p>
        ) : (
          <>
            <div className="flex flex-col gap-3">
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-sm text-muted-foreground">Holds</span>
                {group.product ? (
                  <PanelChip id={group.product} name={names(group.product)} onClick={() => onGo({ kind: "product", id: group.product!, name: names(group.product) })} />
                ) : (
                  <span className="text-sm text-muted-foreground">Nothing assigned</span>
                )}
                <GroupStatus group={group} />
              </div>
              <FillMeter quantity={group.quantity} capacity={group.capacity} />
            </div>

            <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <Tile label="Fill" value={pct(group.fill)} sub={`${fmt(group.quantity, 0)} of ${fmt(group.capacity, 0)}`} />
              <Tile label="Storages" value={group.storages.length} sub={tierMix(group)} />
              <Tile label="Port limit" value={group.portLimitPerMinute > 0 ? `${fmt(group.portLimitPerMinute, 0)}/min` : "–"} sub="all their belts in, together" />
              <Tile label="Power" value={power > 0 ? `${power} kW` : "None"} sub={power > 0 ? "only while moving goods" : undefined} />
            </dl>

            <div className="flex flex-col gap-2">
              <div className="flex items-baseline gap-2">
                <h3 className="text-sm font-medium">Storages</h3>
                <span className="text-xs text-muted-foreground">trouble first</span>
                <ShowOnMap href={groupMapHref(ids, item.name)} count={ids.length} />
              </div>
              <ul className="flex flex-col divide-y rounded-lg border">
                {group.storages.map((s) => (
                  <StorageRow key={s.node.id} storage={s} onGo={onGo} />
                ))}
              </ul>
            </div>
          </>
        )}
      </div>
    </>
  )
}

/** "2 Full · 1 Empty": how many storages are in each state that needs a look; none when all are fine. */
export function GroupStatus({ group }: { group: StorageGroup }) {
  const shown = (["empty", "full", "low"] as const).filter((s) => group.counts[s] > 0)
  if (shown.length === 0) return <span className="text-sm text-muted-foreground">All fine</span>
  return (
    <span className="flex flex-wrap gap-1">
      {shown.map((s) => (
        <StorageBadge key={s} status={s} count={group.storages.length > 1 ? group.counts[s] : undefined} />
      ))}
    </span>
  )
}

/** One storage of the group: its name (opens its panel), tier, fill, what feeds it and what it feeds, and a map pin. */
function StorageRow({ storage: s, onGo }: { storage: StorageView; onGo: (item: PanelItem) => void }) {
  const info = storageInfo(s.node.building)
  return (
    <li className="flex flex-col gap-2 px-3 py-2.5 text-sm">
      <div className="flex items-center gap-3">
        <button type="button" className={`${PANEL_LINK} min-w-0 font-medium`} onClick={() => onGo({ kind: "storage", id: s.node.id, name: nodeName(s.node) })}>
          {nodeName(s.node)}
        </button>
        <span className="shrink-0 text-xs text-muted-foreground tabular-nums">
          #{s.node.id} · {info.kind === "Other" ? storageLabel(info) : ROMAN[info.tier]}
        </span>
        <FillMeter quantity={s.node.quantity ?? 0} capacity={s.node.capacity ?? 0} className="ml-auto w-44 shrink-0" />
        <span className="w-16 shrink-0">{s.status !== "ok" && <StorageBadge status={s.status} />}</span>
        <Link
          href={selectMapHref(s.node.id)}
          className="inline-flex shrink-0 items-center gap-1 text-xs text-muted-foreground hover:text-foreground"
          aria-label={`Show #${s.node.id} on the map`}
        >
          <MapPinIcon className="size-3.5" />
          Map
        </Link>
      </div>
      {s.trucksOnly ? (
        <StatusBadge icon={TruckIcon} className="self-start">
          Trucks only
        </StatusBadge>
      ) : (
        <div className="grid gap-x-4 gap-y-1 text-xs sm:grid-cols-2">
          <Links title="Fed by" nodes={s.fedBy} onGo={onGo} />
          <Links title="Feeds" nodes={s.feeds} onGo={onGo} />
        </div>
      )}
    </li>
  )
}

function Links({ title, nodes, onGo }: { title: string; nodes: StorageView["fedBy"]; onGo: (item: PanelItem) => void }) {
  return (
    <div className="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1">
      <span className="text-muted-foreground">{title}</span>
      {nodes.length === 0 ? <span className="text-muted-foreground">–</span> : nodes.map((n) => <NodeLink key={n.id} node={n} onGo={onGo} className="text-xs" />)}
    </div>
  )
}

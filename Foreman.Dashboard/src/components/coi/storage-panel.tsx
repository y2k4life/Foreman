"use client"

import { useMemo, type ReactNode } from "react"
import Link from "next/link"
import { FactoryIcon, MapPinIcon, TruckIcon, WarehouseIcon } from "lucide-react"
import { CartesianGrid, Line, LineChart, XAxis, YAxis } from "recharts"

import { ChartContainer, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { SheetDescription, SheetHeader, SheetTitle } from "@/components/ui/sheet"
import { Skeleton } from "@/components/ui/skeleton"
import { useHistory, useNames, useNetwork, useStats } from "@/hooks/use-coi"
import { fmt, nodeName, pct, storagesOf } from "@/lib/coi/derive"
import { selectMapHref } from "@/lib/coi/map-link"
import type { PanelItem } from "@/lib/coi/panel-trail"
import { storageInfo, storageLabel } from "@/lib/coi/storage-info"
import type { NetworkNode } from "@/lib/coi/types"

import { FillMeter } from "./fill-meter"
import { PanelChip } from "./panel-chip"
import { Tile } from "./product-sheet"
import { ProtoIcon } from "./proto-icon"
import { StatusBadge, StorageBadge } from "./status"

export type StorageItem = Extract<PanelItem, { kind: "storage" }>

const STORED_CONFIG = { stored: { label: "Stored", color: "var(--chart-1)" } } satisfies ChartConfig

/**
 * One storage in the side panel, for the moment "this one is full or empty: why, and what do I do?": how full it is,
 * what limits it (its port intake a minute, its power), its share of the product's stock, what feeds it and what it
 * feeds (each opens in the panel), the product's stock over the year, and a pin to find it on the map.
 */
export function StoragePanel({ item, onGo }: { item: StorageItem; onGo: (item: PanelItem) => void }) {
  const { data: network, graph, error } = useNetwork()
  const { data: stats } = useStats()
  const names = useNames()
  const storage = useMemo(
    () => (network && graph ? storagesOf(network, graph).find((s) => s.node.id === item.id) : undefined),
    [network, graph, item.id],
  )
  const node = storage?.node
  const info = storageInfo(node?.building ?? "")
  const product = node?.product
  const allStored = product ? stats?.products[product]?.stored : undefined
  const share = allStored && node?.quantity != null ? (100 * node.quantity) / allStored : undefined

  // A link to another building: a machine opens its group, a storage its own panel; anything else is only named.
  const linkOf = (n: NetworkNode) => {
    if (n.kind === "storage") {
      return (
        <PanelChip
          key={n.id}
          id={n.product ?? n.building}
          name={nodeName(n)}
          detail={`#${n.id}`}
          fallback={WarehouseIcon}
          onClick={() => onGo({ kind: "storage", id: n.id, name: nodeName(n) })}
        />
      )
    }
    if (n.kind === "machine") {
      return (
        <PanelChip
          key={n.id}
          id={n.building}
          name={nodeName(n)}
          detail={`#${n.id}`}
          fallback={FactoryIcon}
          onClick={() => onGo({ kind: "machine", building: n.building, recipes: n.recipes ?? [], name: n.name })}
        />
      )
    }
    return (
      <span key={n.id} className="inline-flex items-center gap-1.5 rounded-full border px-2.5 py-1 text-sm text-muted-foreground">
        {nodeName(n)} <span className="text-xs tabular-nums">#{n.id}</span>
      </span>
    )
  }

  return (
    <>
      <SheetHeader className="border-b pr-12">
        <SheetTitle className="flex flex-wrap items-center gap-2">
          <ProtoIcon id={product ?? node?.building ?? ""} fallback={WarehouseIcon} className="size-5" />
          {node ? nodeName(node) : item.name}
          <span className="font-normal text-muted-foreground">#{item.id}</span>
          {storage && <StorageBadge status={storage.status} />}
        </SheetTitle>
        <SheetDescription>{node ? storageLabel(info) : "Storage"}</SheetDescription>
      </SheetHeader>
      <div className="flex flex-col gap-6 overflow-y-auto p-4">
        {error && !network ? (
          <p className="text-sm text-muted-foreground">The storages could not be read.</p>
        ) : !network ? (
          <Skeleton className="h-40 w-full" />
        ) : !storage || !node ? (
          <p className="text-sm text-muted-foreground">This storage is no longer there.</p>
        ) : (
          <>
            <div className="flex flex-col gap-3">
              <div className="flex flex-wrap items-center gap-2">
                <span className="text-sm text-muted-foreground">Holds</span>
                {product ? (
                  <PanelChip id={product} name={names(product)} onClick={() => onGo({ kind: "product", id: product, name: names(product) })} />
                ) : (
                  <span className="text-sm text-muted-foreground">Nothing assigned</span>
                )}
                <Link
                  href={selectMapHref(node.id)}
                  className="ml-auto inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground"
                  aria-label={`Show #${node.id} on the map`}
                >
                  <MapPinIcon className="size-4" />
                  Show on map
                </Link>
              </div>
              <FillMeter quantity={node.quantity ?? 0} capacity={node.capacity ?? 0} />
            </div>

            <dl className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <Tile label="Fill" value={pct(storage.fill)} sub={`${fmt(node.quantity ?? 0, 0)} of ${fmt(node.capacity ?? 0, 0)}`} />
              <Tile
                label="Port limit"
                value={info.portLimitPerMinute ? `${fmt(info.portLimitPerMinute, 0)}/min` : "–"}
                sub={info.portLimitPerMinute ? "all belts in, together" : undefined}
              />
              <Tile label="Power" value={info.powerKw > 0 ? `${info.powerKw} kW` : "None"} sub={info.powerKw > 0 ? "only while moving goods" : undefined} />
              <Tile
                label="Share of stock"
                value={share != null ? pct(Math.min(share, 100)) : "–"}
                sub={product && allStored != null ? `of ${fmt(allStored, 0)} ${names(product)}` : undefined}
              />
            </dl>

            {storage.trucksOnly ? (
              <StatusBadge icon={TruckIcon}>
                {storage.placedFrom.length + storage.placedTo.length > 0
                  ? "Belt or pipe placed, not built yet: only trucks until it is"
                  : "No belt or pipe: only trucks reach it"}
              </StatusBadge>
            ) : (
              <div className="grid gap-4 sm:grid-cols-2">
                <LinkGroup title="Fed by">{storage.fedBy.map(linkOf)}</LinkGroup>
                <LinkGroup title="Feeds">{storage.feeds.map(linkOf)}</LinkGroup>
              </div>
            )}
            {storage.placedFrom.length + storage.placedTo.length > 0 && (
              <div className="grid gap-4 sm:grid-cols-2">
                {storage.placedFrom.length > 0 && <LinkGroup title="Placed, not built yet: from">{storage.placedFrom.map(linkOf)}</LinkGroup>}
                {storage.placedTo.length > 0 && <LinkGroup title="Placed, not built yet: to">{storage.placedTo.map(linkOf)}</LinkGroup>}
              </div>
            )}

            {product && <StoredChart id={product} name={names(product)} />}
          </>
        )}
      </div>
    </>
  )
}

function LinkGroup({ title, children }: { title: string; children: ReactNode[] }) {
  return (
    <div className="flex flex-col gap-2">
      <span className="text-xs font-medium tracking-wide text-muted-foreground uppercase">{title}</span>
      {children.length === 0 ? <span className="text-sm text-muted-foreground">Nothing by belt or pipe</span> : <div className="flex flex-wrap gap-2">{children}</div>}
    </div>
  )
}

/** The game keeps no history per storage, so the product's whole stock: said in the title, so it is not misread. */
function StoredChart({ id, name }: { id: string; name: string }) {
  const { data, error } = useHistory([id], 12, ["stored"])
  // The last value is the month in progress: left out, as on the product panel.
  const points = useMemo(() => (data?.products[id]?.stored ?? []).slice(0, -1).map((v, i, all) => ({ month: i - (all.length - 1), stored: v })), [data, id])
  return (
    <div className="flex flex-col gap-2">
      <h3 className="text-sm font-medium">All {name} stored, last 12 months</h3>
      {error ? (
        <p className="text-sm text-muted-foreground">History is not available.</p>
      ) : !data ? (
        <Skeleton className="h-40 w-full" />
      ) : (
        <ChartContainer config={STORED_CONFIG} className="aspect-auto h-44 w-full">
          <LineChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
            <CartesianGrid vertical={false} />
            <XAxis dataKey="month" tickLine={false} axisLine={false} tickMargin={8} tickFormatter={(m: number) => (m === 0 ? "Last month" : `${m}`)} />
            <YAxis tickLine={false} axisLine={false} width={48} allowDecimals={false} tickFormatter={(v: number) => fmt(v, 0)} />
            <ChartTooltip cursor={{ strokeWidth: 1 }} content={<ChartTooltipContent indicator="line" />} />
            {/* Straight lines: the game counts once a month, so a curve would draw values that never were. */}
            <Line dataKey="stored" type="linear" stroke="var(--color-stored)" strokeWidth={2} dot={false} />
          </LineChart>
        </ChartContainer>
      )}
    </div>
  )
}

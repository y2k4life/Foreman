"use client"

import { useMemo, useState } from "react"
import { TruckIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useNames, useNetwork } from "@/hooks/use-coi"
import { pct, storagesOf, type StorageStatus, type StorageView } from "@/lib/coi/derive"
import type { NetworkNode } from "@/lib/coi/types"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { NodeLabel, ProtoIcon } from "./proto-icon"
import { StatusBadge, StorageBadge } from "./status"

type Filter = "attention" | "full" | "empty" | "low" | "all"
const ORDER: Record<StorageStatus, number> = { empty: 0, full: 1, low: 2, ok: 3 }

export function StoragesView() {
  const { data: network, graph, error, isLoading } = useNetwork()
  const names = useNames()
  const [filter, setFilter] = useState<Filter>("attention")
  const [query, setQuery] = useState("")
  const keeps = (s: StorageView, f: Filter) => (f === "all" ? true : f === "attention" ? s.status !== "ok" : s.status === f)

  const storages = useMemo(() => (network && graph ? storagesOf(network, graph) : []), [network, graph])
  const count = (s: StorageStatus) => storages.filter((x) => x.status === s).length
  const rows = useMemo(
    () =>
      storages
        .filter((s) => keeps(s, filter) && matches(query, s.node.title, s.node.name, names(s.node.product)))
        .sort((a, b) => ORDER[a.status] - ORDER[b.status] || b.fill - a.fill || names(a.node.product).localeCompare(names(b.node.product))),
    [storages, filter, names, query],
  )
  const columns = useMemo<SortColumns<StorageView, "storage" | "holds" | "fill" | "status">>(
    () => ({
      storage: (s) => s.node.title ?? s.node.name,
      holds: (s) => (s.node.product ? names(s.node.product) : null),
      fill: (s) => s.fill,
      status: (s) => -ORDER[s.status],
    }),
    [names],
  )
  const sorted = useSorted(rows, columns)
  const filters = (
    [
      ["attention", "Needs a look"],
      ["full", "Full"],
      ["empty", "Empty"],
      ["low", "Low"],
      ["all", "All storages"],
    ] as const
  ).map(([value, label]) => ({ value, label, count: storages.filter((s) => keeps(s, value)).length }))
  const average = storages.length ? storages.reduce((sum, s) => sum + Math.min(s.fill, 100), 0) / storages.length : 0

  return (
    <>
      <SectionCards offline={!!error && !network}>
        <StatCard loading={!network} label="Storages" value={storages.length} headline={`${pct(average)} full on average`} detail="Built storages of every kind" />
        <StatCard
          loading={!network}
          label="Full"
          value={count("full")}
          badge={<StorageBadge status="full" />}
          headline="At 95% or more"
          detail="Whatever feeds them stops when they top out"
        />
        <StatCard
          loading={!network}
          label="Empty"
          value={count("empty")}
          badge={<StorageBadge status="empty" />}
          headline="Nothing stored"
          detail="Machines they feed are waiting"
        />
        <StatCard loading={!network} label="Low" value={count("low")} badge={<StorageBadge status="low" />} headline="Under 15% full" detail="Likely to run dry next" />
      </SectionCards>
      <Section>
        <Card>
          <CardHeader>
            <CardTitle>Storages</CardTitle>
            <CardDescription>Contents, fill and what each one is connected to by belt or pipe</CardDescription>
            <CardAction className="flex flex-wrap justify-end gap-2">
              <TableSearch value={query} onChange={setQuery} placeholder="Filter storage or product" />
              <FilterSelect value={filter} onChange={setFilter} options={filters} label="Show" />
            </CardAction>
          </CardHeader>
          <CardContent>
            <LiveState error={error} isLoading={isLoading} hasData={!!network} rows={8}>
              <div className="overflow-hidden rounded-lg border">
                <Table>
                  <TableHeader className="sticky top-0 z-10 bg-muted">
                    <TableRow>
                      <SortableHead sorter={sorted.sorter} column="storage">
                        Storage
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="holds">
                        Holds
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="fill" className="w-64">
                        Fill
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="status">
                        Status
                      </SortableHead>
                      <TableHead>Fed by</TableHead>
                      <TableHead>Feeds</TableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {rows.length === 0 ? (
                      <TableRow>
                        <TableCell colSpan={6} className="h-24 text-center text-muted-foreground">
                          No storages match this filter.
                        </TableCell>
                      </TableRow>
                    ) : (
                      sorted.rows.map((s) => <StorageRow key={s.node.id} storage={s} names={names} />)
                    )}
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

function StorageRow({ storage: s, names }: { storage: StorageView; names: (id?: string) => string }) {
  return (
    <TableRow>
      <TableCell className="max-w-56">
        <NodeLabel node={s.node} />
      </TableCell>
      <TableCell>
        <span className="inline-flex items-center gap-2">
          {s.node.product && <ProtoIcon id={s.node.product} />}
          <span className={s.node.product ? undefined : "text-muted-foreground"}>{s.node.product ? names(s.node.product) : "Nothing assigned"}</span>
        </span>
      </TableCell>
      <TableCell>
        <FillMeter quantity={s.node.quantity ?? 0} capacity={s.node.capacity ?? 0} />
      </TableCell>
      <TableCell>
        <StorageBadge status={s.status} />
      </TableCell>
      <TableCell>{s.trucksOnly ? <TrucksOnly /> : <Links nodes={s.fedBy} />}</TableCell>
      <TableCell>{s.trucksOnly ? null : <Links nodes={s.feeds} />}</TableCell>
    </TableRow>
  )
}

function TrucksOnly() {
  return (
    <StatusBadge icon={TruckIcon}>Trucks only</StatusBadge>
  )
}

/** Connected buildings, up to two by name and the rest as a count. */
function Links({ nodes }: { nodes: NetworkNode[] }) {
  if (nodes.length === 0) return <span className="text-muted-foreground">–</span>
  const shown = nodes.slice(0, 2)
  return (
    <div className="flex max-w-64 flex-col gap-1">
      {shown.map((n) => (
        <NodeLabel key={n.id} node={n} className="text-sm" />
      ))}
      {nodes.length > shown.length && <span className="text-xs text-muted-foreground">+{nodes.length - shown.length} more</span>}
    </div>
  )
}

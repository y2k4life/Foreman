"use client"

import { useMemo, useState } from "react"
import { WarehouseIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table"
import { useNames, useNetwork } from "@/hooks/use-coi"
import { pct, storagesOf, type StorageStatus } from "@/lib/coi/derive"
import { STORAGE_ORDER, storageGroupsOf, type StorageGroup } from "@/lib/coi/storage-groups"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { usePanel } from "./detail-panel"
import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { PANEL_LINK } from "./node-link"
import { ProtoIcon } from "./proto-icon"
import { GroupStatus, groupKindName, tierMix } from "./storage-group-panel"
import { StorageBadge } from "./status"

type Filter = "attention" | "full" | "empty" | "low" | "all"

/** The worst state among a group's storages: what its row sorts and filters by first. */
const worst = (g: StorageGroup): StorageStatus => (["empty", "full", "low", "ok"] as const).find((s) => g.counts[s] > 0) ?? "ok"
const keeps = (g: StorageGroup, f: Filter) => (f === "all" ? true : f === "attention" ? worst(g) !== "ok" : g.counts[f] > 0)

/**
 * Storages grouped by what they hold, one row per product as Machines has one per building and recipe: 7 Coal storages
 * are one row. What feeds each one and what it feeds are in the group's panel, a click away.
 */
export function StoragesView() {
  const { data: network, graph, error, isLoading } = useNetwork()
  const names = useNames()
  const [filter, setFilter] = useState<Filter>("attention")
  const [query, setQuery] = useState("")

  const storages = useMemo(() => (network && graph ? storagesOf(network, graph) : []), [network, graph])
  const groups = useMemo(() => storageGroupsOf(storages), [storages])
  const count = (s: StorageStatus) => storages.filter((x) => x.status === s).length
  const rows = useMemo(() => {
    const nameOf = (g: StorageGroup) => (g.product ? names(g.product) : "Nothing assigned")
    return groups
      .filter((g) => keeps(g, filter) && matches(query, nameOf(g), groupKindName(g), ...g.storages.map((s) => s.node.title)))
      .sort((a, b) => STORAGE_ORDER[worst(a)] - STORAGE_ORDER[worst(b)] || b.fill - a.fill || nameOf(a).localeCompare(nameOf(b)))
  }, [groups, filter, names, query])
  const columns = useMemo<SortColumns<StorageGroup, "storage" | "holds" | "count" | "fill" | "status">>(
    () => ({
      storage: (g) => groupKindName(g),
      holds: (g) => (g.product ? names(g.product) : null),
      count: (g) => g.storages.length,
      fill: (g) => g.fill,
      status: (g) => -STORAGE_ORDER[worst(g)],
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
  ).map(([value, label]) => ({ value, label, count: groups.filter((g) => keeps(g, value)).length }))
  const average = storages.length ? storages.reduce((sum, s) => sum + Math.min(s.fill, 100), 0) / storages.length : 0

  return (
    <>
      <SectionCards offline={!!error && !network}>
        <StatCard
          loading={!network}
          label="Storages"
          value={storages.length}
          headline={`${pct(average)} full on average`}
          detail={`Holding ${groups.filter((g) => g.product).length} products`}
        />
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
            <CardDescription>By what they hold; click one for each storage, what feeds it and what it feeds</CardDescription>
            <CardAction className="flex flex-wrap justify-end gap-2">
              <TableSearch value={query} onChange={setQuery} placeholder="Search storage or product" />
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
                      <SortableHead sorter={sorted.sorter} column="count" align="right">
                        Count
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="fill" className="w-64">
                        Fill
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="status">
                        Status
                      </SortableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {rows.length === 0 ? (
                      <TableRow>
                        <TableCell colSpan={5} className="h-24 text-center text-muted-foreground">
                          No storages match this filter.
                        </TableCell>
                      </TableRow>
                    ) : (
                      sorted.rows.map((g) => <GroupRow key={g.product ?? ""} group={g} name={g.product ? names(g.product) : "Nothing assigned"} />)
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

/** One product's storages: the kind (opens the group's panel), the product (its panel), how many, their fill and states. */
function GroupRow({ group: g, name }: { group: StorageGroup; name: string }) {
  const { open } = usePanel()
  return (
    <TableRow>
      <TableCell>
        <span className="flex items-center gap-2">
          <ProtoIcon id={g.storages[0]?.node.building ?? ""} fallback={WarehouseIcon} />
          <span className="flex min-w-0 flex-col">
            <button type="button" className={`${PANEL_LINK} font-medium`} onClick={() => open({ kind: "storages", product: g.product, name })}>
              {groupKindName(g)}
            </button>
            <span className="text-xs text-muted-foreground">{tierMix(g)}</span>
          </span>
        </span>
      </TableCell>
      <TableCell>
        {g.product ? (
          <span className="inline-flex items-center gap-2">
            <ProtoIcon id={g.product} />
            <button type="button" className={PANEL_LINK} onClick={() => open({ kind: "product", id: g.product!, name })}>
              {name}
            </button>
          </span>
        ) : (
          <span className="text-muted-foreground">Nothing assigned</span>
        )}
      </TableCell>
      <TableCell className="text-right tabular-nums">{g.storages.length}</TableCell>
      <TableCell>
        <FillMeter quantity={g.quantity} capacity={g.capacity} />
      </TableCell>
      <TableCell>
        <GroupStatus group={g} />
      </TableCell>
    </TableRow>
  )
}

"use client"

import { useMemo, useState } from "react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Progress } from "@/components/ui/progress"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { usePopulation } from "@/hooks/use-coi"
import { fmt } from "@/lib/coi/derive"
import type { Health, Settlement, WorkersByBuilding } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { Verdict } from "./status"

/** Below this many minutes of stock in the food markets, a food is flagged as running low. */
const LOW_FOOD_MINUTES = 10

export function PopulationView() {
  const { data, error, isLoading } = usePopulation()
  const workers = useMemo(() => data?.workersByBuilding ?? [], [data])
  const settlements = useMemo(() => data?.settlements ?? [], [data])
  const free = data?.freeWorkersOrMissing ?? 0
  const change = data?.populationChangeLastMonth ?? 0
  const short = workers.filter((w) => w.assigned < w.needed)

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard
          loading={!data}
          label="Workers"
          value={data ? fmt(data.population, 0) : "–"}
          headline={change === 0 ? "No change last month" : `${change > 0 ? "+" : ""}${fmt(change, 0)} last month`}
          detail={data && data.homeless > 0 ? `${fmt(data.homeless, 0)} homeless` : "Everyone housed"}
        />
        <StatCard
          loading={!data}
          label="Housing"
          value={data ? `${fmt(data.population, 0)} / ${fmt(data.housingCapacity, 0)}` : "–"}
          badge={<Verdict ok={(data?.freeHousing ?? 0) > 0 && (data?.homeless ?? 0) === 0} okText="Room" badText="Full" />}
          headline={data ? `${fmt(data.freeHousing, 0)} free beds` : undefined}
          detail="Build housing before the workers can grow"
        />
        <StatCard
          loading={!data}
          label={free >= 0 ? "Free workers" : "Missing workers"}
          value={fmt(Math.abs(free), 0)}
          badge={<Verdict ok={free >= 0} okText="Enough" badText="Short" />}
          headline={data?.workersNeeded != null ? `${fmt(data.workersNeeded, 0)} needed, ${fmt(data.workersAssigned ?? 0, 0)} working` : undefined}
          detail={short.length > 0 ? `${short.length} building types short` : "Every building has its workers"}
        />
        <StatCard
          loading={!data}
          label="Food"
          value={data ? `${fmt(data.monthsOfFood, 0)} months` : "–"}
          badge={<Verdict ok={!data?.starving} okText="Fed" badText="Starving" />}
          headline={data && data.starvedLastMonth > 0 ? `${fmt(data.starvedLastMonth, 0)} starved last month` : "Nobody starved"}
          detail="Stock in the food markets at current eating"
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          <div className="flex flex-col gap-4">
            {data?.health && <HealthCard health={data.health} />}
            {settlements.map((s) => (
              <SettlementCard key={s.id} settlement={s} count={settlements.length} />
            ))}
            <WorkersCard workers={workers} />
          </div>
        </LiveState>
      </Section>
    </>
  )
}

function SettlementCard({ settlement: s, count }: { settlement: Settlement; count: number }) {
  // Group housing by type: "4 × Housing I, 456 / 480".
  const housing = useMemo(() => {
    const byName = new Map<string, { count: number; population: number; capacity: number }>()
    for (const h of s.housing) {
      const g = byName.get(h.name) ?? { count: 0, population: 0, capacity: 0 }
      byName.set(h.name, { count: g.count + 1, population: g.population + h.population, capacity: g.capacity + h.capacity })
    }
    return [...byName.entries()]
  }, [s.housing])
  const foods = s.foods.filter((f) => f.perMonth > 0 || f.stored > 0)

  return (
    <Card>
      <CardHeader>
        <CardTitle>{count > 1 ? `Settlement ${s.id}` : "Settlement"}</CardTitle>
        <CardDescription>
          {fmt(s.population, 0)} of {fmt(s.housingCapacity, 0)} workers, {fmt(s.monthsOfFood, 0)} months of food
          {s.starving && " · workers are starving"}
        </CardDescription>
      </CardHeader>
      <CardContent className="grid gap-6 @3xl/main:grid-cols-2">
        <div className="flex flex-col gap-3">
          <h3 className="text-sm font-medium">Housing</h3>
          {housing.map(([name, g]) => (
            <div key={name} className="flex flex-col gap-1 text-sm">
              <span>
                {g.count} × {name}
              </span>
              <FillMeter quantity={g.population} capacity={g.capacity} />
            </div>
          ))}
          <h3 className="mt-2 text-sm font-medium">Needs met last month</h3>
          {s.needs.map((n) => (
            <div key={n.need} className="flex items-center gap-2 text-sm">
              <span className="w-40 shrink-0">{n.name}</span>
              <Progress value={n.metLastMonth} aria-label={`${n.name} ${n.metLastMonth}% met`} className="h-2" />
              <span className="w-10 shrink-0 text-right text-xs tabular-nums">{n.metLastMonth}%</span>
            </div>
          ))}
        </div>
        <div className="flex flex-col gap-3">
          <h3 className="text-sm font-medium">Food in the markets</h3>
          {foods.length === 0 ? (
            <p className="text-sm text-muted-foreground">No food delivered.</p>
          ) : (
            <div className="overflow-hidden rounded-lg border">
              <Table>
                <TableHeader className="bg-muted">
                  <TableRow>
                    <TableHead>Food</TableHead>
                    <TableHead className="text-right">Eaten /min</TableHead>
                    <TableHead className="w-40">Stock</TableHead>
                    <TableHead className="text-right">Lasts</TableHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {foods.map((f) => {
                    const minutes = f.perMonth > 0 ? f.stored / f.perMonth : Infinity
                    const low = !f.satisfied || minutes < LOW_FOOD_MINUTES
                    return (
                      <TableRow key={f.product}>
                        <TableCell>
                          <span className="inline-flex items-center gap-2">
                            <ProtoIcon id={f.product} />
                            {f.name}
                          </span>
                        </TableCell>
                        <TableCell className="text-right tabular-nums">{fmt(f.perMonth)}</TableCell>
                        <TableCell>
                          <FillMeter quantity={f.stored} capacity={f.capacity} />
                        </TableCell>
                        <TableCell className={cn("text-right tabular-nums", low && "text-status-serious")}>
                          {Number.isFinite(minutes) ? `${fmt(minutes)} min` : "–"}
                          {!f.satisfied && <div className="text-xs">not met</div>}
                        </TableCell>
                      </TableRow>
                    )
                  })}
                </TableBody>
              </Table>
            </div>
          )}
        </div>
      </CardContent>
    </Card>
  )
}

type WorkerShow = "all" | "short"
const WORKER_COLUMNS: SortColumns<WorkersByBuilding, "name" | "count" | "needed" | "assigned"> = {
  name: (w) => w.name,
  count: (w) => w.count,
  needed: (w) => w.needed,
  assigned: (w) => w.assigned - w.needed,
}

function WorkersCard({ workers }: { workers: WorkersByBuilding[] }) {
  const [query, setQuery] = useState("")
  const [show, setShow] = useState<WorkerShow>("all")
  const short = workers.filter((w) => w.assigned < w.needed)
  const shown = useMemo(
    () => (show === "short" ? workers.filter((w) => w.assigned < w.needed) : workers).filter((w) => matches(query, w.name)),
    [workers, show, query],
  )
  const sorted = useSorted(shown, WORKER_COLUMNS)
  return (
    <Card>
      <CardHeader>
        <CardTitle>Workers by building</CardTitle>
        <CardDescription>Who uses your workers, vehicles included. Paused buildings need none.</CardDescription>
        <CardAction className="flex flex-wrap justify-end gap-2">
          <TableSearch value={query} onChange={setQuery} placeholder="Filter buildings" />
          <FilterSelect
            value={show}
            onChange={setShow}
            options={[
              { value: "all", label: "All buildings", count: workers.length },
              { value: "short", label: "Short of workers", count: short.length },
            ]}
            label="Show"
          />
        </CardAction>
      </CardHeader>
      <CardContent>
        <div className="overflow-hidden rounded-lg border">
          <Table>
            <TableHeader className="bg-muted">
              <TableRow>
                <SortableHead sorter={sorted.sorter} column="name">
                  Building
                </SortableHead>
                <SortableHead sorter={sorted.sorter} column="count" align="right">
                  Count
                </SortableHead>
                <SortableHead sorter={sorted.sorter} column="needed" align="right">
                  Needed
                </SortableHead>
                <SortableHead sorter={sorted.sorter} column="assigned" align="right">
                  Working
                </SortableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {sorted.rows.length === 0 ? (
                <TableRow>
                  <TableCell colSpan={4} className="h-24 text-center text-muted-foreground">
                    {workers.length === 0 ? "No buildings need workers." : "No building matches."}
                  </TableCell>
                </TableRow>
              ) : (
                sorted.rows.map((w) => (
                  <TableRow key={w.building}>
                    <TableCell>
                      <span className="inline-flex items-center gap-2 font-medium">
                        <ProtoIcon id={w.building} />
                        {w.name}
                      </span>
                    </TableCell>
                    <TableCell className="text-right tabular-nums">{w.count}</TableCell>
                    <TableCell className="text-right tabular-nums">{w.needed}</TableCell>
                    <TableCell
                      className={cn("text-right tabular-nums", w.assigned < w.needed && "text-status-serious")}
                    >
                      {w.assigned}
                      {w.assigned < w.needed && <div className="text-xs">short {w.needed - w.assigned}</div>}
                    </TableCell>
                  </TableRow>
                ))
              )}
            </TableBody>
          </Table>
        </div>
      </CardContent>
    </Card>
  )
}

function HealthCard({ health }: { health: Health }) {
  const max = Math.max(1, ...health.causes.map((c) => Math.abs(c.change)))
  return (
    <Card>
      <CardHeader>
        <CardTitle>Health {health.lastMonth > 0 ? "+" : ""}{fmt(health.lastMonth)}%</CardTitle>
        <CardDescription>
          What raised and lowered health last month
          {health.disease && ` · disease: ${health.disease}, ${health.diseaseMonthsLeft ?? 0} months left`}
        </CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-2">
        {health.causes.length === 0 ? (
          <p className="text-sm text-muted-foreground">No health changes recorded yet.</p>
        ) : (
          health.causes.map((c) => (
            <div key={c.category} className="flex items-center gap-3 text-sm">
              <span className="w-48 shrink-0">{c.name}</span>
              <div className="h-2 flex-1 overflow-hidden rounded-full bg-muted">
                <div
                  className={cn("h-full rounded-full", c.change >= 0 ? "bg-status-good" : "bg-status-serious")}
                  style={{ width: `${(Math.abs(c.change) / max) * 100}%` }}
                />
              </div>
              <span className="w-28 shrink-0 text-right tabular-nums">
                {c.change > 0 ? "+" : ""}
                {fmt(c.change)}%
                {c.change > 0 && c.max > c.change && <span className="text-xs text-muted-foreground"> / {fmt(c.max)}</span>}
              </span>
            </div>
          ))
        )}
      </CardContent>
    </Card>
  )
}

"use client"

import { useMemo, useState } from "react"
import { DropletsIcon, TriangleAlertIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Progress } from "@/components/ui/progress"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useFarms, useNames, useStats } from "@/hooks/use-coi"
import { fmt, harvestsOf, productRows, readableId, type HarvestView, type Names } from "@/lib/coi/derive"
import type { Farm } from "@/lib/coi/types"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { Verdict } from "./status"

const cropName = (id: string | null) => (id ? readableId(id.replace(/^Crop_/, "")) : "Empty")

type Show = "all" | "growing" | "dry" | "empty" | "paused"
const SHOWS: [Show, string][] = [
  ["all", "All farms"],
  ["growing", "Growing"],
  ["dry", "Missing water"],
  ["empty", "No crop"],
  ["paused", "Paused"],
]
const keeps = (f: Farm, show: Show) =>
  show === "all" ||
  (show === "growing" && !!f.crop?.started) ||
  (show === "dry" && !!f.crop?.missingWater) ||
  (show === "empty" && !f.crop) ||
  (show === "paused" && f.paused)

const COLUMNS: SortColumns<Farm, "farm" | "crop" | "growth" | "harvest" | "water" | "fertilizer" | "fertility"> = {
  farm: (f) => f.title ?? f.name,
  crop: (f) => f.crop?.name,
  growth: (f) => f.crop?.growth,
  harvest: (f) => (f.crop?.product ? f.crop.monthsToHarvest : null),
  water: (f) => (f.irrigationWaterCapacity ? (f.irrigationWater ?? 0) / f.irrigationWaterCapacity : null),
  fertilizer: (f) => (f.fertilizerCapacity ? (f.fertilizer ?? 0) / f.fertilizerCapacity : null),
  fertility: (f) => f.fertility,
}

export function FarmsView() {
  const { data, error, isLoading } = useFarms()
  const { data: stats } = useStats()
  const names = useNames()
  const farms = useMemo(() => data?.farms ?? [], [data])
  const products = useMemo(() => (stats ? productRows(stats, names) : []), [stats, names])
  const harvests = useMemo(() => harvestsOf(farms, products), [farms, products])
  const [query, setQuery] = useState("")
  const [show, setShow] = useState<Show>("all")
  const shown = useMemo(
    () => farms.filter((f) => keeps(f, show) && matches(query, f.title, f.name, f.crop?.name, f.crop?.product && names(f.crop.product))),
    [farms, show, query, names],
  )
  const sorted = useSorted(shown, COLUMNS)
  const growing = farms.filter((f) => f.crop?.started)
  const dry = farms.filter((f) => f.crop?.missingWater)
  const next = farms.filter((f) => f.crop?.product).sort((a, b) => a.crop!.monthsToHarvest - b.crop!.monthsToHarvest)[0]

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard loading={!data} label="Farms" value={farms.length} headline={`${growing.length} growing`} detail="Crop farms built" />
        <StatCard
          loading={!data}
          label="Next harvest"
          value={next ? `${fmt(next.crop!.monthsToHarvest)} min` : "–"}
          headline={next ? `${next.crop!.product ? names(next.crop!.product) : next.crop!.name} at ${next.title ?? next.name}` : "Nothing growing"}
          detail={next ? `About ${fmt(next.crop!.harvestEstimate)} expected` : "Assign crops to the farms"}
        />
        <StatCard
          loading={!data}
          label="Missing water"
          value={dry.length}
          badge={<Verdict ok={dry.length === 0} okText="All watered" badText="Drying" />}
          headline={dry[0] ? `${dry[0].title ?? dry[0].name} first` : "Every crop has water"}
          detail="Crops die if dry too long"
        />
        <StatCard
          loading={!data}
          label="Harvest gaps"
          value={harvests.filter((h) => h.gap).length}
          badge={<Verdict ok={!harvests.some((h) => h.gap)} okText="Stock lasts" badText="Gap" />}
          headline="Stock running out before harvest"
          detail="Compares stock and use with the next harvest"
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          <div className="flex flex-col gap-4">
            {harvests.length > 0 && <HarvestCard harvests={harvests} names={names} />}
            <Card>
              <CardHeader>
                <CardTitle>Farms</CardTitle>
                <CardDescription>Current crop, growth, harvest, irrigation water, fertilizer and fertility</CardDescription>
                <CardAction className="flex flex-wrap justify-end gap-2">
                  <TableSearch value={query} onChange={setQuery} placeholder="Filter farm or crop" />
                  <FilterSelect
                    value={show}
                    onChange={setShow}
                    options={SHOWS.map(([value, label]) => ({ value, label, count: farms.filter((f) => keeps(f, value)).length }))}
                    label="Show"
                  />
                </CardAction>
              </CardHeader>
              <CardContent>
                <div className="overflow-hidden rounded-lg border">
                  <Table>
                    <TableHeader className="bg-muted">
                      <TableRow>
                        <SortableHead sorter={sorted.sorter} column="farm">
                          Farm
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="crop">
                          Crop
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="growth" className="w-40">
                          Growth
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="harvest" align="right">
                          Harvest in
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="water" className="w-44">
                          Irrigation tank
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="fertilizer" className="w-44">
                          Fertilizer
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="fertility" align="right">
                          Fertility
                        </SortableHead>
                        <TableHead>Rotation</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {sorted.rows.length === 0 ? (
                        <TableRow>
                          <TableCell colSpan={8} className="h-24 text-center text-muted-foreground">
                            {farms.length === 0 ? "No crop farms built." : "No farm matches."}
                          </TableCell>
                        </TableRow>
                      ) : (
                        sorted.rows.map((f) => <FarmRow key={f.id} farm={f} names={names} />)
                      )}
                    </TableBody>
                  </Table>
                </div>
              </CardContent>
            </Card>
          </div>
        </LiveState>
      </Section>
    </>
  )
}

function HarvestCard({ harvests, names }: { harvests: HarvestView[]; names: Names }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>Stock until harvest</CardTitle>
        <CardDescription>Does what is stored last until the next harvest at last month&apos;s use?</CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-3">
        {harvests.map((h) => (
          <div key={h.product} className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm">
            <span className="inline-flex min-w-40 items-center gap-2 font-medium">
              <ProtoIcon id={h.product} />
              {names(h.product)}
            </span>
            <span className="text-muted-foreground">
              next harvest in {fmt(h.nextHarvest ?? Infinity)} min on {h.farms.length} farm{h.farms.length === 1 ? "" : "s"}
            </span>
            <span className="text-muted-foreground">{h.minutesLeft != null ? `stock lasts ${fmt(h.minutesLeft)} min` : "stock not falling"}</span>
            <Verdict ok={!h.gap} okText="Lasts" badText="Runs out first" />
          </div>
        ))}
      </CardContent>
    </Card>
  )
}

function FarmRow({ farm: f, names }: { farm: Farm; names: Names }) {
  const c = f.crop
  return (
    <TableRow>
      <TableCell className="font-medium">
        {f.title ?? f.name}
        <div className="text-xs text-muted-foreground">
          {f.paused ? "Paused" : readableId(f.state)}
          {f.waiting.length > 0 && ` · ${f.waiting.map((w) => `${fmt(w.quantity)} ${names(w.product)}`).join(", ")} waiting`}
        </div>
      </TableCell>
      <TableCell>
        {c ? (
          <span className="inline-flex items-center gap-2">
            {c.product && <ProtoIcon id={c.product} />}
            {c.product ? names(c.product) : c.name}
          </span>
        ) : (
          <span className="text-muted-foreground">Nothing growing</span>
        )}
      </TableCell>
      <TableCell>
        {c ? (
          <div className="flex items-center gap-2">
            <Progress value={c.growth} aria-label={`${c.growth}% grown`} className="h-2" />
            <span className="w-10 text-right text-xs tabular-nums">{c.growth}%</span>
          </div>
        ) : (
          "–"
        )}
      </TableCell>
      <TableCell className="text-right tabular-nums">
        {c ? (
          <>
            {fmt(c.monthsToHarvest)} min
            <div className="text-xs text-muted-foreground">~{fmt(c.harvestEstimate)}</div>
          </>
        ) : (
          "–"
        )}
      </TableCell>
      <TableCell>
        {f.irrigationWaterCapacity ? (
          <FillMeter quantity={f.irrigationWater ?? 0} capacity={f.irrigationWaterCapacity} showAmount={false} />
        ) : (
          <span className="text-muted-foreground">–</span>
        )}
        {c?.missingWater && (
          <div className="mt-1 flex items-center gap-1 text-xs text-status-serious">
            {c.willDrySoon ? <TriangleAlertIcon className="size-3" /> : <DropletsIcon className="size-3" />}
            {c.willDrySoon ? "Will dry out soon" : `No water for ${c.daysMissingWater} days`}
          </div>
        )}
      </TableCell>
      <TableCell>
        {f.fertilizerCapacity ? <FillMeter quantity={f.fertilizer ?? 0} capacity={f.fertilizerCapacity} showAmount={false} /> : <span className="text-muted-foreground">–</span>}
      </TableCell>
      <TableCell className="text-right tabular-nums">
        {f.fertility}%
        {f.fertilityTarget > 0 && <div className="text-xs text-muted-foreground">target {f.fertilityTarget}%</div>}
      </TableCell>
      <TableCell className="max-w-56 text-sm">
        {f.rotation.map((r, i) => (
          <span key={i} className={i === f.rotationIndex ? "font-medium" : "text-muted-foreground"}>
            {i > 0 && " → "}
            {cropName(r)}
          </span>
        ))}
      </TableCell>
    </TableRow>
  )
}

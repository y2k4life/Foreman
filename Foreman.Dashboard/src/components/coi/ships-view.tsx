"use client"

import { useMemo } from "react"
import { AnchorIcon, FuelIcon, ShipIcon, TriangleAlertIcon, WavesIcon, type LucideIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useNames, useNetwork, useShips, useStats } from "@/hooks/use-coi"
import { fmt, holdOf, importsOf, type ImportScenario, type ImportView, type Names } from "@/lib/coi/derive"
import type { CargoDepot, CargoShip, WorldMine } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { Verdict } from "./status"

const label = (x: { title?: string; name: string; id: number }) => `${x.title ?? x.name} (${x.id})`

export function ShipsView() {
  const { data: ships, error, isLoading } = useShips()
  const { data: stats } = useStats()
  const { data: network } = useNetwork()
  const names = useNames()

  const imports = useMemo(() => (ships ? importsOf(ships, stats, network) : []), [ships, stats, network])
  const short = imports.filter((i) => i.now && (!i.now.enough || !i.now.storageOk)).length
  const atSea = ships?.ships.filter((s) => s.atWorld).length ?? 0
  const idle = ships?.ships.filter((s) => s.job === "none").length ?? 0
  const rigs = ships?.mines.filter((m) => m.repaired) ?? []

  return (
    <>
      <SectionCards offline={!!error && !ships}>
        <StatCard
          loading={!ships}
          label="Cargo ships"
          value={ships?.ships.length ?? 0}
          headline={`${atSea} at sea`}
          detail={idle > 0 ? `${idle} without a depot or job` : "Every ship has a depot"}
        />
        <StatCard
          loading={!ships}
          label="Imports"
          value={imports.length}
          badge={imports.length > 0 ? <Verdict ok={short === 0} okText="Keeping up" badText={`${short} short`} /> : undefined}
          headline={imports.length ? imports.map((i) => names(i.product)).join(", ") : "Nothing imported"}
          detail="Products hauled from mines and oil rigs"
        />
        <StatCard
          loading={!ships}
          label="Mines and oil rigs"
          value={rigs.length}
          headline={rigs.length ? `${fmt(rigs.reduce((sum, m) => sum + m.perMonth, 0))}/min in total` : "None owned yet"}
          detail="Owned on the world map"
        />
        <StatCard
          loading={!ships}
          label="Depots"
          value={ships?.depots.length ?? 0}
          headline={`${ships?.depots.filter((d) => d.shipId != null).length ?? 0} with a ship`}
          detail="One ship per cargo depot"
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!ships} rows={6}>
          <div className="flex flex-col gap-4">
            {imports.length === 0 ? (
              <Card>
                <CardHeader>
                  <CardTitle>Imports</CardTitle>
                  <CardDescription>No cargo depot is set to import from a mine or oil rig.</CardDescription>
                </CardHeader>
              </Card>
            ) : (
              imports.map((i) => <ImportCard key={i.product} view={i} names={names} />)
            )}
            <ShipsCard ships={ships?.ships ?? []} depots={ships?.depots ?? []} names={names} />
            <MinesCard mines={rigs} names={names} />
          </div>
        </LiveState>
      </Section>
    </>
  )
}

function ImportCard({ view: v, names }: { view: ImportView; names: Names }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <ProtoIcon id={v.product} />
          {names(v.product)}
        </CardTitle>
        <CardDescription>
          Uses {fmt(v.used)}/min · mines and rigs make {fmt(v.mineRate)}/min · {v.ships.length} ship{v.ships.length === 1 ? "" : "s"}, hold {fmt(v.hold)}
          {v.roundTrip ? `, round trip ${fmt(v.roundTrip)} min` : ""}
        </CardDescription>
      </CardHeader>
      <CardContent className="flex flex-col gap-4">
        <div className="flex flex-col gap-1.5">
          <div className="flex items-center justify-between text-sm">
            <span>Island storage (depot modules and tanks)</span>
            <span className="text-muted-foreground tabular-nums">lasts {fmt(v.used > 0 ? v.islandQuantity / v.used : Infinity)} min at this use</span>
          </div>
          <FillMeter quantity={v.islandQuantity} capacity={v.islandCapacity} />
        </div>
        {v.now ? (
          <div className="overflow-hidden rounded-lg border">
            <Table>
              <TableHeader className="bg-muted">
                <TableRow>
                  <TableHead>Case</TableHead>
                  <TableHead className="text-right">Brought in</TableHead>
                  <TableHead>Limited by</TableHead>
                  <TableHead className="text-right">Load every</TableHead>
                  <TableHead className="text-right">Used between loads</TableHead>
                  <TableHead>Supply</TableHead>
                  <TableHead>Storage</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                <ScenarioRow title="Now" s={v.now} capacity={v.islandCapacity} />
                {v.plusOne && <ScenarioRow title="With another depot and ship" s={v.plusOne} capacity={v.islandCapacity} />}
              </TableBody>
            </Table>
          </div>
        ) : (
          <p className="text-sm text-muted-foreground">
            {v.roundTrip ? "No owned, running mine or oil rig makes it." : "The round trip is known after the ship's first trip."}
          </p>
        )}
        {v.minutesLeft != null && (
          <p className="flex items-center gap-2 text-sm">
            <TriangleAlertIcon className="size-4 text-status-serious" />
            At this rate the {fmt(v.stored)} stored runs out in about {fmt(v.minutesLeft)} min.
          </p>
        )}
        {v.now && v.hold > v.islandCapacity && v.islandCapacity > 0 && (
          <p className="text-sm text-muted-foreground">
            A full load ({fmt(v.hold)}) is more than island storage ({fmt(v.islandCapacity)}), so the ship waits at the depot until there is room.
          </p>
        )}
      </CardContent>
    </Card>
  )
}

function ScenarioRow({ title, s, capacity }: { title: string; s: ImportScenario; capacity: number }) {
  return (
    <TableRow>
      <TableCell className="font-medium">
        {title} ({s.ships} ship{s.ships === 1 ? "" : "s"})
      </TableCell>
      <TableCell className="text-right tabular-nums">{fmt(s.supply)}/min</TableCell>
      <TableCell className="text-muted-foreground">{s.limitedBy === "ships" ? "Ship trips" : "Mine output"}</TableCell>
      <TableCell className="text-right tabular-nums">{fmt(s.gap)} min</TableCell>
      <TableCell className="text-right tabular-nums">
        {fmt(s.usedBetween)} <span className="text-muted-foreground">of {fmt(capacity)}</span>
      </TableCell>
      <TableCell>
        <Verdict ok={s.enough} okText="Enough" badText="Not enough" />
      </TableCell>
      <TableCell>
        <Verdict ok={s.storageOk} okText="Lasts" badText="Runs dry" />
      </TableCell>
    </TableRow>
  )
}

function ShipsCard({ ships, depots, names }: { ships: CargoShip[]; depots: CargoDepot[]; names: Names }) {
  const depotOf = (id?: number) => depots.find((d) => d.id === id)
  return (
    <Card>
      <CardHeader>
        <CardTitle>Cargo ships</CardTitle>
        <CardDescription>Where each ship is, its job, hold and fuel</CardDescription>
      </CardHeader>
      <CardContent>
        <div className="overflow-hidden rounded-lg border">
          <Table>
            <TableHeader className="bg-muted">
              <TableRow>
                <TableHead>Ship</TableHead>
                <TableHead>Where</TableHead>
                <TableHead>Job</TableHead>
                <TableHead>Status</TableHead>
                <TableHead>Hold</TableHead>
                <TableHead className="text-right">Round trip</TableHead>
                <TableHead>Fuel</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {ships.length === 0 ? (
                <TableRow>
                  <TableCell colSpan={7} className="h-24 text-center text-muted-foreground">
                    No cargo ships repaired yet.
                  </TableCell>
                </TableRow>
              ) : (
                ships.map((s) => <ShipRow key={s.id} ship={s} depot={depotOf(s.depotId)} names={names} />)
              )}
            </TableBody>
          </Table>
        </div>
      </CardContent>
    </Card>
  )
}

function ShipRow({ ship: s, depot, names }: { ship: CargoShip; depot?: CargoDepot; names: Names }) {
  const where: { icon: LucideIcon; text: string } = s.atWorld
    ? { icon: WavesIcon, text: s.worldMonthsLeft != null ? `At sea, ${fmt(s.worldMonthsLeft)} min left out there` : "At sea" }
    : s.docked
      ? { icon: AnchorIcon, text: "Docked" }
      : { icon: ShipIcon, text: "Near the island" }
  const products = [...new Set(s.cargo.map((c) => c.product).filter((p): p is string => !!p))]
  const lowFuel = s.fuel.perJourney != null && s.fuel.quantity < s.fuel.perJourney
  return (
    <TableRow>
      <TableCell className="font-medium">{label(s)}</TableCell>
      <TableCell>
        <span className="inline-flex items-center gap-2">
          <where.icon className="size-4 text-muted-foreground" />
          {where.text}
        </span>
      </TableCell>
      <TableCell>
        {s.job === "worldCargo" ? "Mine / oil rig import" : s.job === "contract" ? `Contract ${s.contract ?? ""}` : <span className="text-muted-foreground">No depot</span>}
        {depot && <div className="text-xs text-muted-foreground">{label(depot)}</div>}
      </TableCell>
      <TableCell className="max-w-56 text-muted-foreground">{s.paused ? "Paused" : (s.status ?? "–")}</TableCell>
      <TableCell>
        {products.length === 0 ? (
          <span className="text-muted-foreground">–</span>
        ) : (
          products.map((p) => (
            <div key={p} className="flex items-center gap-2 text-sm">
              <ProtoIcon id={p} />
              <span className="tabular-nums">
                {fmt(s.cargo.filter((c) => c.product === p).reduce((sum, c) => sum + c.quantity, 0))}/{fmt(holdOf(s, p))}
              </span>
              <span className="text-muted-foreground">{names(p)}</span>
            </div>
          ))
        )}
      </TableCell>
      <TableCell className="text-right tabular-nums">{s.roundTripMonths != null ? `${fmt(s.roundTripMonths)} min` : "–"}</TableCell>
      <TableCell>
        <span className="inline-flex items-center gap-2 tabular-nums">
          <FuelIcon className={cn("size-4", lowFuel && "text-status-serious")} />
          {fmt(s.fuel.quantity)}/{fmt(s.fuel.capacity)}
          {s.fuel.perJourney != null && <span className="text-muted-foreground">({fmt(s.fuel.perJourney)} a trip)</span>}
        </span>
      </TableCell>
    </TableRow>
  )
}

function MinesCard({ mines, names }: { mines: WorldMine[]; names: Names }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>Mines and oil rigs</CardTitle>
        <CardDescription>World map sites you own: output, stock waiting for a ship, and reserve</CardDescription>
      </CardHeader>
      <CardContent>
        <div className="overflow-hidden rounded-lg border">
          <Table>
            <TableHeader className="bg-muted">
              <TableRow>
                <TableHead>Site</TableHead>
                <TableHead>Product</TableHead>
                <TableHead className="text-right">Output</TableHead>
                <TableHead>Level</TableHead>
                <TableHead>State</TableHead>
                <TableHead className="w-56">Waiting stock</TableHead>
                <TableHead className="text-right">Reserve</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {mines.length === 0 ? (
                <TableRow>
                  <TableCell colSpan={7} className="h-24 text-center text-muted-foreground">
                    No mines or oil rigs repaired yet.
                  </TableCell>
                </TableRow>
              ) : (
                mines.map((m) => (
                  <TableRow key={m.id}>
                    <TableCell className="font-medium">{label(m)}</TableCell>
                    <TableCell>
                      <span className="inline-flex items-center gap-2">
                        <ProtoIcon id={m.product} />
                        {names(m.product)}
                      </span>
                    </TableCell>
                    <TableCell className="text-right tabular-nums">{fmt(m.perMonth)}/min</TableCell>
                    <TableCell className="tabular-nums">
                      {m.level} (step {m.productionStep}/{m.maxProductionSteps})
                    </TableCell>
                    <TableCell className="text-muted-foreground">
                      {m.paused ? "Paused" : m.state}
                      {m.penaltyPercent > 0 && ` · −${m.penaltyPercent}% low Unity`}
                    </TableCell>
                    <TableCell>
                      <FillMeter quantity={m.stock} capacity={m.stockCapacity} />
                    </TableCell>
                    <TableCell className="text-right tabular-nums">{m.reserveLeft != null ? fmt(m.reserveLeft) : "Unlimited"}</TableCell>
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

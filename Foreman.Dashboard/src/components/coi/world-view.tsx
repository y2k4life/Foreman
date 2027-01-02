"use client"

import { useMemo, useState } from "react"
import { CircleAlertIcon, CircleCheckIcon, CircleHelpIcon, SwordsIcon, TriangleAlertIcon, type LucideIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useNames, useWorld } from "@/hooks/use-coi"
import { scoreNow, verdictOf, type BattleOdds, type BattleVerdict } from "@/lib/coi/battle"
import { fmt, readableId, type Names } from "@/lib/coi/derive"
import type { MainShip, WorldLocation, WorldSite } from "@/lib/coi/types"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { StatusBadge, type Tone } from "./status"

type Filter = "sites" | "repair" | "enemies" | "all"

const FILTERS: [Filter, string][] = [
  ["sites", "With a site"],
  ["repair", "To repair"],
  ["enemies", "Enemies"],
  ["all", "All locations"],
]
const keeps = (l: WorldLocation, f: Filter) =>
  f === "all" || (f === "enemies" && !!l.enemy) || (f === "sites" && !!l.site) || (f === "repair" && l.site?.repaired === false)

const LOCATION_COLUMNS: SortColumns<WorldLocation, "location" | "site" | "enemy" | "trip"> = {
  location: (l) => l.name ?? l.id,
  site: (l) => l.site?.title ?? l.site?.name,
  enemy: (l) => l.enemy?.battleScore,
  trip: (l) => l.roundTrip?.months,
}

const ODDS: Record<BattleOdds, { label: string; tone?: Tone; icon: LucideIcon }> = {
  win: { label: "You should win", tone: "good", icon: CircleCheckIcon },
  risky: { label: "Close, risky", tone: "warning", icon: TriangleAlertIcon },
  stronger: { label: "Stronger than you", tone: "critical", icon: CircleAlertIcon },
  noWeapons: { label: "Your ship has no weapons", tone: "critical", icon: CircleAlertIcon },
  cannotSail: { label: "Repair to sail", tone: "serious", icon: CircleAlertIcon },
  unknown: { label: "Strength unknown", icon: CircleHelpIcon },
}

const siteName = (s: WorldSite, names: Names) =>
  s.kind === "mine" ? `${s.name} (${names(s.product)})` : s.kind === "cargoShipWreck" ? "Cargo ship wreck" : s.kind === "settlement" ? "Settlement" : s.name

export function WorldView() {
  const { data, error, isLoading } = useWorld()
  const names = useNames()
  const [filter, setFilter] = useState<Filter>("sites")
  const [query, setQuery] = useState("")

  const visible = useMemo(() => (data?.locations ?? []).filter((l) => l.state !== "Hidden" && l.id !== data?.homeId), [data])
  const hidden = useMemo(() => (data?.locations ?? []).filter((l) => l.state === "Hidden"), [data])
  const rows = useMemo(
    () =>
      visible
        .filter((l) => keeps(l, filter) && matches(query, l.name, l.site && siteName(l.site, names), l.site?.product && names(l.site.product)))
        .sort((a, b) => (a.roundTrip?.months ?? 999) - (b.roundTrip?.months ?? 999)),
    [visible, filter, query, names],
  )
  const sorted = useSorted(rows, LOCATION_COLUMNS)
  const enemies = visible.filter((l) => l.enemy)
  const toRepair = visible.filter((l) => l.site?.repaired === false)
  const hiddenSites = hidden.filter((l) => l.site)

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard
          loading={!data}
          label="Main ship"
          value={data?.ship ? `${fmt(data.ship.battleScore)}` : "–"}
          headline="Battle score"
          detail={data?.ship?.status ?? "No ship yet"}
        />
        <StatCard
          loading={!data}
          label="Enemies"
          value={enemies.length}
          headline={`${enemies.filter((l) => verdictOf(data?.ship, l.enemy?.battleScore).odds === "win").length} you should beat`}
          detail={
            data?.ship && data.ship.hp < data.ship.maxHp
              ? `With the ship at ${Math.round((100 * data.ship.hp) / Math.max(1, data.ship.maxHp))} % HP`
              : "On locations you can see"
          }
        />
        <StatCard
          loading={!data}
          label="To repair"
          value={toRepair.length}
          headline={toRepair.filter((l) => l.site?.kind === "cargoShipWreck").length + " cargo ship wrecks"}
          detail="Mines, oil rigs and wrecks found but not repaired"
        />
        <StatCard
          loading={!data}
          label="Not revealed"
          value={hidden.length}
          headline={hiddenSites.length ? `${hiddenSites.length} hold a site` : "Nothing more to find"}
          detail="Explore nearby locations to reveal them"
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          <div className="flex flex-col gap-4">
            {data?.ship && <ShipCard ship={data.ship} names={names} />}
            <Card>
              <CardHeader>
                <CardTitle>Locations</CardTitle>
                <CardDescription>What is there, repair cost, enemies against your ship, and the round trip from home</CardDescription>
                <CardAction className="flex flex-wrap justify-end gap-2">
                  <TableSearch value={query} onChange={setQuery} placeholder="Filter location or product" />
                  <FilterSelect
                    value={filter}
                    onChange={setFilter}
                    options={FILTERS.map(([value, label]) => ({ value, label, count: visible.filter((l) => keeps(l, value)).length }))}
                    label="Show"
                  />
                </CardAction>
              </CardHeader>
              <CardContent className="flex flex-col gap-3">
                <div className="overflow-hidden rounded-lg border">
                  <Table>
                    <TableHeader className="bg-muted">
                      <TableRow>
                        <SortableHead sorter={sorted.sorter} column="location">
                          Location
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="site">
                          Site
                        </SortableHead>
                        <TableHead>Repair</TableHead>
                        <SortableHead sorter={sorted.sorter} column="enemy">
                          Enemy
                        </SortableHead>
                        <SortableHead sorter={sorted.sorter} column="trip" align="right">
                          Round trip
                        </SortableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {rows.length === 0 ? (
                        <TableRow>
                          <TableCell colSpan={5} className="h-24 text-center text-muted-foreground">
                            No locations match this filter.
                          </TableCell>
                        </TableRow>
                      ) : (
                        sorted.rows.map((l) => <LocationRow key={l.id} location={l} ship={data?.ship} names={names} />)
                      )}
                    </TableBody>
                  </Table>
                </div>
                {hiddenSites.length > 0 && (
                  <p className="text-sm text-muted-foreground">
                    Still hidden: {summarize(hiddenSites.map((l) => siteName(l.site!, names)))}. Explore the locations next to the ones you know to find them.
                  </p>
                )}
              </CardContent>
            </Card>
          </div>
        </LiveState>
      </Section>
    </>
  )
}

function summarize(items: string[]) {
  const counts = new Map<string, number>()
  for (const i of items) counts.set(i, (counts.get(i) ?? 0) + 1)
  return [...counts.entries()].map(([k, n]) => `${n}× ${k}`).join(", ")
}

function ShipCard({ ship: s, names }: { ship: MainShip; names: Names }) {
  const lowHp = s.hp < s.minOperableHp
  return (
    <Card>
      <CardHeader>
        <CardTitle>{s.title ?? "Main ship"}</CardTitle>
        <CardDescription>
          {s.status}
          {s.atHome ? " · at home" : s.locationId != null ? ` · at location ${s.locationId}` : " · travelling"}
          {s.exploring && s.explorationProgress != null && ` · exploring ${s.explorationProgress}%`}
        </CardDescription>
        <CardAction>
          <StatusBadge icon={SwordsIcon}>
            Battle score {fmt(s.battleScore)}
            {s.hp < s.maxHp && ` · about ${fmt(scoreNow(s.battleScore, s.hp, s.maxHp))} with the damage`}
          </StatusBadge>
        </CardAction>
      </CardHeader>
      <CardContent className="grid grid-cols-1 gap-4 text-sm @xl/main:grid-cols-3">
        <div className="flex flex-col gap-1.5">
          <span className="font-medium">Hull</span>
          <FillMeter quantity={s.hp} capacity={s.maxHp} />
          <span className={lowHp ? "text-status-serious" : "text-muted-foreground"}>
            Needs {fmt(s.minOperableHp)} HP to sail{lowHp ? ": repair first" : ""}
          </span>
        </div>
        <div className="flex flex-col gap-1.5">
          <span className="font-medium">Fuel{s.fuelProduct ? ` (${names(s.fuelProduct)})` : ""}</span>
          <FillMeter quantity={s.fuel} capacity={s.fuelCapacity} />
          <span className="text-muted-foreground">
            Crew {s.crewRequired}
            {!s.hasCrew && <span className="text-status-serious"> · not enough crew</span>}
          </span>
        </div>
        <div className="flex flex-col gap-1.5">
          <span className="font-medium">Weapons</span>
          {s.weapons.length === 0 ? (
            <span className="text-muted-foreground">None fitted: add guns at the shipyard</span>
          ) : (
            <ul className="text-muted-foreground">
              {s.weapons.map((w, i) => (
                <li key={i}>
                  {w.name} · damage {w.damage}, range {w.range}
                </li>
              ))}
            </ul>
          )}
          <span className="text-xs text-muted-foreground">Parts: {s.parts.map(readableId).join(", ") || "–"}</span>
        </div>
      </CardContent>
    </Card>
  )
}

function LocationRow({ location: l, ship, names }: { location: WorldLocation; ship?: MainShip; names: Names }) {
  const s = l.site
  const verdict: BattleVerdict | null = l.enemy ? verdictOf(ship, l.enemy.known ? l.enemy.battleScore : undefined) : null
  const odds = verdict?.odds ?? null
  const myScore = ship?.battleScore
  return (
    <TableRow>
      <TableCell className="font-medium">
        {l.name ?? `Location ${l.id}`}
        <div className="text-xs text-muted-foreground">
          {l.state === "Explored" ? "Explored" : "Not explored"}
          {l.hasLoot && " · has loot"}
        </div>
      </TableCell>
      <TableCell>
        {s ? (
          <span className="inline-flex items-center gap-2">
            {s.product && <ProtoIcon id={s.product} />}
            <span>
              {siteName(s, names)}
              {s.kind === "mine" && s.perMonth != null && (
                <div className="text-xs text-muted-foreground">
                  {fmt(s.perMonth)}/min · level {s.level} · {fmt(s.unityPerMonth ?? 0)} Unity/min
                </div>
              )}
            </span>
          </span>
        ) : (
          <span className="text-muted-foreground">–</span>
        )}
      </TableCell>
      <TableCell className="text-sm">
        {!s || s.repaired == null ? (
          <span className="text-muted-foreground">–</span>
        ) : s.repaired ? (
          "Repaired"
        ) : s.beingRepaired ? (
          `Repairing ${s.repairProgress ?? 0}%`
        ) : (
          <span className="text-muted-foreground">{s.repairCost?.map((c) => `${fmt(c.quantity)} ${names(c.product)}`).join(", ") || "Not repaired"}</span>
        )}
      </TableCell>
      <TableCell>
        {odds ? (
          <span className="inline-flex flex-col gap-0.5 text-sm">
            <OddsBadge odds={odds} />
            {l.enemy?.known && (
              <span className="text-xs text-muted-foreground">
                score {fmt(l.enemy.battleScore ?? 0)} vs {fmt(myScore ?? 0)}
                {verdict && verdict.scoreNow < (myScore ?? 0) && ` (about ${fmt(verdict.scoreNow)} at ${verdict.hpPercent} % HP)`} · {l.enemy.ships} ships
              </span>
            )}
            {verdict?.repairChangesIt && (
              <span className="text-xs text-status-warning">Repair first: {ODDS[verdict.repaired].label.toLowerCase()} with a full hull</span>
            )}
          </span>
        ) : (
          <span className="text-muted-foreground">None</span>
        )}
      </TableCell>
      <TableCell className="text-right tabular-nums">
        {l.roundTrip ? (
          <>
            {fmt(l.roundTrip.months)} min
            <div className="text-xs text-muted-foreground">{fmt(l.roundTrip.fuel)} fuel</div>
          </>
        ) : (
          "–"
        )}
      </TableCell>
    </TableRow>
  )
}

function OddsBadge({ odds }: { odds: BattleOdds }) {
  const o = ODDS[odds]
  return (
    <StatusBadge icon={o.icon} tone={o.tone}>
      {o.label}
    </StatusBadge>
  )
}

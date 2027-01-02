"use client"

import { useCallback, useMemo, useRef, useState } from "react"
import { useRouter, useSearchParams } from "next/navigation"
import { CircleAlertIcon, CircleCheckIcon, CircleHelpIcon, MapPinIcon, SwordsIcon, TriangleAlertIcon, XIcon, type LucideIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Button } from "@/components/ui/button"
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
import { WorldMap, WorldMapLegend } from "./world-map"
import { usePanel } from "./detail-panel"
import { PANEL_LINK } from "./node-link"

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
  const router = useRouter()
  const selectParam = useSearchParams().get("select")
  const selected = selectParam != null && selectParam !== "" ? Number(selectParam) : undefined
  const select = useCallback((id: number) => router.replace(`/world?select=${id}`, { scroll: false }), [router])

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
  const describe = useCallback(
    (id: number) => {
      const l = data?.locations.find((x) => x.id === id)
      return l ? describeLocation(l, l.id === data?.homeId, data?.ship, names) : `Location ${id}`
    },
    [data, names],
  )

  // A row's "Map" link: select it and bring the map, with its card beside it, into view, so the click and its result
  // are on screen together (as the Map page's Show on map does).
  const mapCard = useRef<HTMLDivElement>(null)
  const showOnMap = (id: number) => {
    select(id)
    mapCard.current?.scrollIntoView({ block: "start", behavior: "smooth" })
  }
  const picked = selected != null ? data?.locations.find((l) => l.id === selected) : undefined
  const enemies = visible.filter((l) => l.enemy)
  const toRepair = visible.filter((l) => l.site?.repaired === false)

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
          headline={hidden.length ? "Explore nearby locations" : "Nothing more to find"}
          detail="What they hold shows once explored or scanned by radar"
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          <div className="flex flex-col gap-4">
            {data && data.mapWidth != null && (
              <Card ref={mapCard} className="scroll-mt-4">
                <CardHeader>
                  <CardTitle>Map</CardTitle>
                  <CardDescription>Laid out like the game&apos;s world map, with only what it shows</CardDescription>
                </CardHeader>
                <CardContent>
                  <div className="grid gap-4 @5xl/main:grid-cols-[1fr_20rem]">
                    <WorldMap
                      world={data}
                      selected={selected}
                      onSelect={select}
                      describe={describe}
                      nameOf={(id) => (id === data.homeId ? "Home" : (data.locations.find((l) => l.id === id)?.name ?? `Location ${id}`))}
                    />
                    <div className="flex flex-col gap-4">
                      <LocationCard
                        location={picked}
                        home={picked != null && picked.id === data.homeId}
                        ship={data.ship}
                        names={names}
                        onClose={() => router.replace("/world", { scroll: false })}
                      />
                      <WorldMapLegend />
                    </div>
                  </div>
                </CardContent>
              </Card>
            )}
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
                        sorted.rows.map((l) => (
                          <LocationRow key={l.id} location={l} ship={data?.ship} names={names} selected={l.id === selected} onSelect={showOnMap} />
                        ))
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

/**
 * The location picked on the map, beside it (as the Map page's details): what decides a trip, in that order. An enemy
 * first (danger stands out), then what is there and what the repair costs, then the round trip.
 */
function LocationCard({
  location: l,
  home,
  ship,
  names,
  onClose,
}: {
  location?: WorldLocation
  home: boolean
  ship?: MainShip
  names: Names
  onClose: () => void
}) {
  const { open } = usePanel()
  if (!l) return <div className="self-start rounded-lg border p-3 text-sm text-muted-foreground">Click a location to see what is there.</div>
  const s = l.site
  const verdict = l.enemy ? verdictOf(ship, l.enemy.known ? l.enemy.battleScore : undefined) : null
  const rows: [string, React.ReactNode][] = []
  if (verdict && l.enemy) {
    rows.push([
      "Enemy",
      <span key="enemy" className="flex flex-col items-start gap-1">
        <OddsBadge odds={verdict.odds} />
        {l.enemy.known && (
          <span className="text-xs text-muted-foreground">
            score {fmt(l.enemy.battleScore ?? 0)} vs yours {fmt(ship?.battleScore ?? 0)}
            {verdict.scoreNow < (ship?.battleScore ?? 0) && ` (about ${fmt(verdict.scoreNow)} at ${verdict.hpPercent} % HP)`} ·{" "}
            {shipsText(l.enemy.ships)}
          </span>
        )}
        {verdict.repairChangesIt && (
          <span className="text-xs text-status-warning">Repair first: {ODDS[verdict.repaired].label.toLowerCase()} with a full hull</span>
        )}
      </span>,
    ])
  }
  if (s) {
    rows.push([
      "Site",
      <span key="site" className="inline-flex items-center gap-2">
        {s.product && <ProtoIcon id={s.product} />}
        {s.kind === "mine" && s.product ? (
          <span>
            {s.name} (
            <button
              type="button"
              className={PANEL_LINK}
              onClick={() =>
                open({
                  kind: "product",
                  id: s.product!,
                  name: names(s.product),
                })
              }
            >
              {names(s.product)}
            </button>
            )
          </span>
        ) : (
          siteName(s, names)
        )}
      </span>,
    ])
    if (s.kind === "mine" && s.perMonth != null)
      rows.push(["Makes", `${fmt(s.perMonth)}/min · level ${s.level} · ${fmt(s.unityPerMonth ?? 0)} Unity/min`])
    if (s.repaired != null)
      rows.push([
        "Repair",
        s.repaired
          ? "Repaired"
          : s.beingRepaired
            ? `Repairing ${s.repairProgress ?? 0}%`
            : s.repairCost?.map((c) => `${fmt(c.quantity)} ${names(c.product)}`).join(", ") || "Not repaired",
      ])
  } else if (!home)
    rows.push([
      "Site",
      <span key="site" className="text-muted-foreground">
        {l.state === "Explored" ? "Nothing here" : "Explore to find out"}
      </span>,
    ])
  if (l.hasLoot) rows.push(["Loot", "Yes"])
  if (l.roundTrip) rows.push(["Round trip", `${fmt(l.roundTrip.months)} min · ${fmt(l.roundTrip.fuel)} fuel`])
  return (
    <div className="flex flex-col gap-2 self-start rounded-lg border p-3 text-sm">
      <div className="flex items-start justify-between gap-2">
        <span className="font-medium">
          {home ? "Home" : (l.name ?? `Location ${l.id}`)}
          {!home && <span className="block text-xs font-normal text-muted-foreground">{l.state === "Explored" ? "Explored" : "Not explored"}</span>}
        </span>
        <Button size="icon" variant="ghost" className="size-6" onClick={onClose} aria-label="Clear selection">
          <XIcon />
        </Button>
      </div>
      {rows.length > 0 && (
        <dl className="grid grid-cols-[5.5rem_1fr] gap-x-2 gap-y-1.5">
          {rows.map(([k, v]) => (
            <div key={k} className="contents">
              <dt className="text-muted-foreground">{k}</dt>
              <dd>{v}</dd>
            </div>
          ))}
        </dl>
      )}
    </div>
  )
}

const shipsText = (n?: number) => (n === 1 ? "1 ship" : `${n ?? 0} ships`)

/** One line for a location's marker: the same facts as its table row. */
function describeLocation(l: WorldLocation, home: boolean, ship: MainShip | undefined, names: Names): string {
  if (home) return "Home"
  const parts = [`${l.name ?? `Location ${l.id}`} · ${l.state === "Explored" ? "explored" : "not explored"}`]
  const s = l.site
  if (s) {
    const repair = s.repaired ? "repaired" : s.beingRepaired ? `repairing ${s.repairProgress ?? 0}%` : s.repaired === false ? "not repaired" : ""
    parts.push(siteName(s, names) + (repair ? `, ${repair}` : ""))
  }
  if (l.hasLoot) parts.push("has loot")
  if (l.enemy) parts.push(`Enemy: ${ODDS[verdictOf(ship, l.enemy.known ? l.enemy.battleScore : undefined).odds].label.toLowerCase()}`)
  if (l.roundTrip) parts.push(`Round trip ${fmt(l.roundTrip.months)} min, ${fmt(l.roundTrip.fuel)} fuel`)
  return parts.join("\n")
}

function LocationRow({
  location: l,
  ship,
  names,
  selected,
  onSelect,
}: {
  location: WorldLocation
  ship?: MainShip
  names: Names
  selected: boolean
  onSelect: (id: number) => void
}) {
  const s = l.site
  const verdict: BattleVerdict | null = l.enemy ? verdictOf(ship, l.enemy.known ? l.enemy.battleScore : undefined) : null
  const odds = verdict?.odds ?? null
  const myScore = ship?.battleScore
  return (
    <TableRow id={`location-${l.id}`} data-state={selected ? "selected" : undefined}>
      <TableCell className="font-medium">
        <span className="inline-flex items-center gap-2">
          {l.name ?? `Location ${l.id}`}
          <button
            type="button"
            className="inline-flex items-center gap-1 text-xs font-normal text-muted-foreground hover:text-foreground"
            onClick={() => onSelect(l.id)}
            aria-label={`Show ${l.name ?? `Location ${l.id}`} on the map`}
          >
            <MapPinIcon className="size-3.5" />
            Map
          </button>
        </span>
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
                {verdict && verdict.scoreNow < (myScore ?? 0) && ` (about ${fmt(verdict.scoreNow)} at ${verdict.hpPercent} % HP)`} · {shipsText(l.enemy.ships)}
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

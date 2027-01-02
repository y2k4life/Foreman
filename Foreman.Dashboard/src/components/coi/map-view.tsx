"use client"

import { useCallback, useEffect, useMemo, useRef, useState } from "react"
import dynamic from "next/dynamic"
import Link from "next/link"
import { useRouter, useSearchParams } from "next/navigation"
import { useTheme } from "next-themes"
import { ArrowLeftIcon, ChevronRightIcon, SearchIcon, XIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Button } from "@/components/ui/button"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Checkbox } from "@/components/ui/checkbox"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Skeleton } from "@/components/ui/skeleton"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useGameData, useIconUrl, useLayout, useMachineDetail, useNames, useNetwork, useTerrain, useVitals } from "@/hooks/use-coi"
import { FULL, LOW, MACHINE_STATUS_LABEL, fmt, machineStatusOf, readableId, type MachineStatus } from "@/lib/coi/derive"
import { findVitalsContext, groupMapHref, mapModeOf, vitalsMapHref, type MapMode, type VitalsMapContext } from "@/lib/coi/map-link"
import { PANEL_PARAM, type PanelItem } from "@/lib/coi/panel-trail"
import { outputsByRecipe, productsMade } from "@/lib/coi/recipe-outputs"
import type { LayoutBuilding, LayoutKind, LayoutTransport, MachineDetail, TerrainCell, VitalsLevel } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { usePanel } from "./detail-panel"
import { LiveState } from "./live-state"
import type { MapFocus, MapSelection, Rgba } from "./map-deck"
import { PANEL_LINK } from "./node-link"
import { OreCells, OreTotals, TERRAIN_OFF, TerrainLegend, TerrainSelect, useTerrainChoice, writeTerrain } from "./map-terrain"
import { oresOf } from "./terrain-shared"

// WebGL only runs in the browser.
const MapDeck = dynamic(() => import("./map-deck").then((m) => m.MapDeck), {
  ssr: false,
  loading: () => <Skeleton className="size-full" />,
})

type ColorBy = "kind" | "status"
type TransportKind = "flat" | "loose" | "pipe" | "molten"
type StorageStatus = "full" | "low" | "ok"

const KIND_COLOR: Record<LayoutKind, Rgba> = {
  machine: [99, 102, 241, 220],
  storage: [14, 165, 233, 220],
  balancer: [234, 179, 8, 230],
  lift: [148, 163, 184, 220],
  other: [148, 163, 184, 150],
}
const TRANSPORT_COLOR: Record<TransportKind, Rgba> = {
  flat: [161, 161, 170, 230],
  loose: [180, 125, 70, 230],
  pipe: [56, 189, 248, 230],
  molten: [249, 115, 22, 240],
}
// The dashboard's status palette (globals.css --status-*). Working is faint, so problems stand out (Von Restorff); a
// storage's own states get their own hues, so each colour means one thing.
const STATUS_COLOR: Record<MachineStatus | StorageStatus, Rgba> = {
  ok: [10, 172, 35, 90],
  backedUp: [251, 179, 21, 230],
  full: [139, 92, 246, 230],
  starved: [241, 138, 89, 230],
  low: [236, 72, 153, 230],
  idle: [241, 138, 89, 150],
  cannotWork: [220, 60, 61, 240],
  paused: [120, 120, 130, 180],
  unbuilt: [148, 163, 184, 60],
}
// The problem states also get a mark in the box's corner, so they do not rest on colour alone (WCAG 1.4.1).
const STATUS_MARK: Partial<Record<MachineStatus | StorageStatus, string>> = { cannotWork: "!", starved: "↓", backedUp: "■" }
const STATUS_LABEL: Record<MachineStatus | StorageStatus, string> = { ...MACHINE_STATUS_LABEL, full: "Storage full", low: "Storage low" }
const UNBUILT_ALPHA = 60
// Vitals mode: the card's buildings in its level colour, the rest of the base faded back (figure and ground).
const LEVEL_COLOR: Record<VitalsLevel, Rgba> = {
  critical: [220, 60, 61, 240],
  watch: [251, 179, 21, 240],
  ok: [10, 172, 35, 220],
}
const LEVEL_LABEL: Record<VitalsLevel, string> = { critical: "Critical", watch: "Watch", ok: "OK" }
const LEVEL_BORDER: Record<VitalsLevel, string> = {
  critical: "border-l-status-critical",
  watch: "border-l-status-warning",
  ok: "border-l-status-good",
}
const DIM: Rgba = [148, 163, 184, 45]
const DIM_ALPHA = 45
const PULSE_MS = 700
const SELECT_ZOOM = 4.5 // a building opened by id: close enough to read its neighbours' names

const transportKind = (t: LayoutTransport): TransportKind => {
  const s = `${t.building} ${t.name}`
  if (/pipe/i.test(s)) return "pipe"
  if (/molten/i.test(s)) return "molten"
  if (/loose|u-shape|ushape/i.test(s)) return "loose"
  return "flat"
}
const isSmall = (b: LayoutBuilding) => b.kind === "other" && b.minX === b.maxX && b.minY === b.maxY
const withAlpha = (c: Rgba, a: number): Rgba => [c[0], c[1], c[2], a]
const center = (b: LayoutBuilding) => ({ x: (b.minX + b.maxX + 1) / 2, y: (b.minY + b.maxY + 1) / 2 })
const boxOf = (list: LayoutBuilding[]) =>
  list.length === 0
    ? undefined
    : {
        x0: Math.min(...list.map((b) => b.minX)),
        y0: Math.min(...list.map((b) => b.minY)),
        x1: Math.max(...list.map((b) => b.maxX + 1)),
        y1: Math.max(...list.map((b) => b.maxY + 1)),
      }
/** POWER → Power, as the Vitals page writes it. */
const areaTitle = (area: string) => area.charAt(0) + area.slice(1).toLowerCase()

export function MapView() {
  const { data, error, isLoading } = useLayout()
  const { data: detail } = useMachineDetail()
  const { data: network } = useNetwork()
  const { resolvedTheme } = useTheme()
  const params = useSearchParams()
  const router = useRouter()
  // The map's own view from the URL; the side panel's ?panel= is left out, so opening a panel never moves the map.
  const key = useMemo(() => {
    const own = new URLSearchParams(params.toString())
    own.delete(PANEL_PARAM)
    return own.toString()
  }, [params])
  const mode = useMemo<MapMode>(() => mapModeOf(new URLSearchParams(key)), [key])
  const { data: vitals } = useVitals()
  const context = mode.kind === "vitals" ? findVitalsContext(vitals, mode) : undefined
  const lit = useMemo(() => new Set(mode.kind === "vitals" || mode.kind === "group" ? mode.ids : []), [mode])
  const vitalsMode = mode.kind === "vitals"
  // A building opened by id gets the same thick ring and one pulse as lit ones, on the normal map, so it is found at once.
  const ringed = useMemo(() => (mode.kind === "select" ? new Set([mode.id]) : lit), [mode, lit])
  // Vitals and group modes both light a few buildings and fade the rest; a group keeps their own status colours.
  const groupMode = mode.kind === "group"
  const litMode = vitalsMode || groupMode
  const level: VitalsLevel = context?.level ?? "watch"
  const [hoverId, setHoverId] = useState<number>()
  const [pulse, setPulse] = useState(false)

  const [colorBy, setColorBy] = useState<ColorBy>("status")
  const [show, setShow] = useState({ belts: true, pipes: true, unbuilt: true, small: false })
  const [selected, setSelected] = useState<MapSelection>()
  const [focus, setFocus] = useState<MapFocus>({ nonce: 0 })
  const [query, setQuery] = useState("")
  const [notFound, setNotFound] = useState(false)

  // The ground under the base, fetched only while on. Off in Vitals mode whatever the choice: the lit buildings are
  // the point there. `/map?terrain=depth` (the old Terrain page) turns it on.
  const [terrainChoice, setTerrainChoice] = useTerrainChoice()
  const terrainView = litMode ? TERRAIN_OFF : terrainChoice
  const terrainOn = terrainView !== TERRAIN_OFF
  const { data: terrainData, error: terrainError } = useTerrain(terrainOn)
  const terrain = terrainOn ? terrainData : undefined
  const ores = useMemo(() => (terrain ? oresOf(terrain) : []), [terrain])
  const ore = ores.find((o) => o.product === terrainView)
  useEffect(() => {
    const asked = new URLSearchParams(key).get("terrain")
    if (asked) writeTerrain(asked)
  }, [key])
  // Turning the terrain on frames the whole map (the islands are what it is for); a link to a building keeps its
  // own framing. Adjusted while rendering, like the link below.
  const [framedTerrain, setFramedTerrain] = useState(false)
  if (framedTerrain !== !!terrain) {
    setFramedTerrain(!!terrain)
    if (terrain && mode.kind === "plain") setFocus((f) => ({ nonce: f.nonce + 1, whole: true }))
  }
  const mapBox = useRef<HTMLDivElement>(null)
  const [markedCell, setMarkedCell] = useState<TerrainCell>()
  // A picked cell is outlined and shown with two cells of ground around it, so it is clear where on the map it is.
  const showCell = (c: TerrainCell) => {
    const m = 2 * (c.x1 - c.x0 + 1)
    setMarkedCell(c)
    setFocus((f) => ({ nonce: f.nonce + 1, box: { x0: c.x0 - m, y0: c.y0 - m, x1: c.x1 + 1 + m, y1: c.y1 + 1 + m } }))
    mapBox.current?.scrollIntoView({ behavior: "smooth", block: "center" })
  }

  const buildings = useMemo(() => data?.buildings ?? [], [data])
  const transports = useMemo(() => data?.transports ?? [], [data])

  // Follow the link once the layout is here, and again whenever it changes (a chain step, Exit): frame the card's
  // buildings with one pulse, or centre and select one building, or fit the whole base. Adjusted while rendering, as
  // React recommends over an effect, so it never moves the camera on a data refresh.
  const [appliedKey, setAppliedKey] = useState<string>()
  if (data && appliedKey !== key) {
    setAppliedKey(key)
    setHoverId(undefined)
    if (mode.kind === "select") {
      const hit = buildings.find((b) => b.id === mode.id)
      if (hit) {
        setSelected({ type: "building", item: hit })
        setFocus((f) => ({ nonce: f.nonce + 1, ...center(hit), zoom: SELECT_ZOOM }))
        setPulse(true)
      }
    } else if (mode.kind === "vitals" || mode.kind === "group") {
      setSelected(undefined)
      setFocus((f) => ({ nonce: f.nonce + 1, box: boxOf(buildings.filter((b) => lit.has(b.id))) }))
      setPulse(true)
    } else if (appliedKey !== undefined) {
      setSelected(undefined)
      setFocus((f) => ({ nonce: f.nonce + 1 }))
    }
  }
  // Arriving by a link, the map is what the player came for: bring it into view, its middle where the building is.
  const linked = mode.kind !== "plain" && !!data
  useEffect(() => {
    if (linked) mapBox.current?.scrollIntoView({ block: "center" })
  }, [linked, key])
  useEffect(() => {
    if (!pulse) return
    const timer = setTimeout(() => setPulse(false), PULSE_MS)
    return () => clearTimeout(timer)
  }, [pulse])

  const machines = useMemo(() => new Map<number, MachineDetail>((detail?.detail ?? []).map((m) => [m.id, m])), [detail])
  const storages = useMemo(() => {
    const fill = new Map<number, { product?: string; quantity: number; capacity: number }>()
    for (const n of network?.nodes ?? []) {
      if (n.kind === "storage" && n.capacity) fill.set(n.id, { product: n.product, quantity: n.quantity ?? 0, capacity: n.capacity })
    }
    return fill
  }, [network])

  const statusOf = useCallback(
    (b: LayoutBuilding): MachineStatus | StorageStatus | undefined => {
      if (!b.constructed) return "unbuilt"
      const m = machines.get(b.id)
      if (m) return machineStatusOf(m)
      const s = storages.get(b.id)
      if (s) {
        const pct = (s.quantity / s.capacity) * 100
        return pct >= FULL ? "full" : pct <= LOW ? "low" : "ok"
      }
      return undefined
    },
    [machines, storages],
  )

  const buildingColor = useCallback(
    (b: LayoutBuilding): Rgba => {
      if (vitalsMode) return lit.has(b.id) ? withAlpha(LEVEL_COLOR[level], b.constructed ? 240 : 150) : DIM
      if (groupMode && !lit.has(b.id)) return DIM
      // Status mode colors machines and storages by status; everything else keeps its type color.
      const status = (colorBy === "status" || groupMode) && b.constructed ? statusOf(b) : undefined
      const base = status ? STATUS_COLOR[status] : KIND_COLOR[b.kind]
      return b.constructed ? base : withAlpha(base, UNBUILT_ALPHA)
    },
    [colorBy, statusOf, vitalsMode, groupMode, lit, level],
  )
  // What a box is, in the game's own icon: a storage's product, a machine's building.
  const iconUrl = useIconUrl()
  const iconOf = useCallback(
    (b: LayoutBuilding) => {
      if (b.kind === "storage") {
        const product = storages.get(b.id)?.product
        return product ? iconUrl(product) : undefined
      }
      return b.kind === "machine" ? iconUrl(b.building) : undefined
    },
    [storages, iconUrl],
  )
  // Marks only where the box shows its status colour: status mode, or lit in a group.
  const markOf = useCallback(
    (b: LayoutBuilding) => {
      if (vitalsMode || (groupMode && !lit.has(b.id)) || (!groupMode && colorBy !== "status") || !b.constructed) return undefined
      const s = statusOf(b)
      return s ? STATUS_MARK[s] : undefined
    },
    [colorBy, statusOf, vitalsMode, groupMode, lit],
  )
  const transportColor = useCallback(
    (t: LayoutTransport): Rgba =>
      litMode
        ? withAlpha(TRANSPORT_COLOR[transportKind(t)], DIM_ALPHA)
        : t.constructed
          ? TRANSPORT_COLOR[transportKind(t)]
          : withAlpha(TRANSPORT_COLOR[transportKind(t)], UNBUILT_ALPHA),
    [litMode],
  )
  const labelColor: Rgba = resolvedTheme === "dark" ? [250, 250, 250, 235] : [24, 24, 27, 235]

  // The card's buildings are always drawn, even a placed one while "Not built" is off.
  const shownBuildings = useMemo(
    () => buildings.filter((b) => lit.has(b.id) || ((show.unbuilt || b.constructed) && (show.small || !isSmall(b)))),
    [buildings, show, lit],
  )
  const litBuildings = useMemo(
    () => (mode.kind === "vitals" || mode.kind === "group" ? mode.ids.map((id) => buildings.find((b) => b.id === id)).filter((b): b is LayoutBuilding => !!b) : []),
    [mode, buildings],
  )
  const exit = () => router.replace("/map", { scroll: false })
  const showBuilding = (b: LayoutBuilding) => {
    setSelected({ type: "building", item: b })
    setFocus((f) => ({ nonce: f.nonce + 1, ...center(b), zoom: 3 }))
  }
  const shownTransports = useMemo(
    () =>
      transports
        .filter((t) => (show.unbuilt || t.constructed) && (transportKind(t) === "pipe" ? show.pipes : show.belts))
        // Draw higher belts on top of lower ones.
        .sort((a, b) => Math.max(...a.pivots.map((p) => p[2])) - Math.max(...b.pivots.map((p) => p[2]))),
    [transports, show],
  )

  const tooltip = useCallback(
    (s: MapSelection) => {
      if (s.type === "transport") return `${s.item.name} (${s.item.id})\n${s.item.length} tiles${s.item.constructed ? "" : " · not built"}`
      const b = s.item
      const status = statusOf(b)
      const fill = storages.get(b.id)
      return [
        `${b.title ?? b.name} (${b.id})`,
        b.title ? b.name : undefined,
        b.recipes?.length ? b.recipes.map(readableId).join(", ") : undefined,
        fill ? `${fill.product ? readableId(fill.product.replace(/^Product_/, "")) + " " : ""}${fmt(fill.quantity, 0)}/${fmt(fill.capacity, 0)}` : undefined,
        status ? STATUS_LABEL[status] : undefined,
      ]
        .filter(Boolean)
        .join("\n")
    },
    [statusOf, storages],
  )

  const counts = useMemo(() => {
    const problems = buildings
      .filter((b) => {
        const s = statusOf(b)
        return s === "starved" || s === "backedUp" || s === "cannotWork" || s === "idle"
      })
      .map((b) => b.id)
    return {
      machines: buildings.filter((b) => b.kind === "machine").length,
      storages: buildings.filter((b) => b.kind === "storage").length,
      tiles: transports.reduce((sum, t) => sum + t.length, 0),
      unbuilt: buildings.filter((b) => !b.constructed && !isSmall(b)).length + transports.filter((t) => !t.constructed).length,
      problems,
    }
  }, [buildings, transports, statusOf])

  const search = () => {
    const q = query.trim().toLowerCase()
    if (!q) return
    const id = Number(q)
    const hit =
      buildings.find((b) => b.id === id) ??
      buildings.find((b) => b.title?.toLowerCase().includes(q)) ??
      buildings.find((b) => b.name.toLowerCase().includes(q) && b.kind !== "other")
    const transport = hit ? undefined : transports.find((t) => t.id === id)
    if (hit) {
      setSelected({ type: "building", item: hit })
      setFocus((f) => ({ nonce: f.nonce + 1, ...center(hit), zoom: 3 }))
    } else if (transport) {
      const [x, y] = transport.pivots[0]
      setSelected({ type: "transport", item: transport })
      setFocus((f) => ({ nonce: f.nonce + 1, x: x + 0.5, y: y + 0.5, zoom: 3 }))
    }
    setNotFound(!hit && !transport)
  }

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard loading={!data} label="Buildings" value={buildings.length} headline={`${counts.machines} machines, ${counts.storages} storages`} detail="Everything placed on the map" />
        <StatCard loading={!data} label="Belts and pipes" value={transports.length} headline={`${fmt(counts.tiles, 0)} tiles long`} detail="Belts, pipes and molten channels" />
        <StatCard loading={!data} label="Not built" value={counts.unbuilt} headline="Placed but not constructed" detail="Shown faded on the map" />
        <StatCard
          loading={!data || !detail}
          label="Need a look"
          value={counts.problems.length}
          headline="Starved, output full or cannot work"
          detail={
            counts.problems.length > 0 ? (
              <Link className={PANEL_LINK} href={groupMapHref(counts.problems, "Need a look")} scroll={false}>
                Light them on the map
              </Link>
            ) : (
              "Last month, none"
            )
          }
        />
      </SectionCards>
      <Section>
        <div className="flex flex-col gap-4">
          <Card>
            <CardHeader>
              <CardTitle>Base map</CardTitle>
              <CardDescription>Drag to pan, Ctrl + scroll to zoom. North is up. Click a building or belt for details.</CardDescription>
              {!litMode && (
                <CardAction className="flex flex-wrap justify-end gap-2">
                  <TerrainSelect value={terrainChoice} ores={ores} loaded={!!terrain} onChange={setTerrainChoice} />
                  <ToggleGroup type="single" variant="outline" size="sm" value={colorBy} onValueChange={(v) => v && setColorBy(v as ColorBy)}>
                    <ToggleGroupItem value="status">Status</ToggleGroupItem>
                    <ToggleGroupItem value="kind">Type</ToggleGroupItem>
                  </ToggleGroup>
                </CardAction>
              )}
            </CardHeader>
            <CardContent className="flex flex-col gap-4">
              {mode.kind === "vitals" && (
                <VitalsBanner
                  mode={mode}
                  context={context}
                  loaded={!!vitals}
                  onStep={(ids, step) => router.replace(vitalsMapHref({ ...mode, ids, step }), { scroll: false })}
                  onBack={() => (window.history.length > 1 ? router.back() : router.push("/vitals"))}
                  onExit={exit}
                />
              )}
              {mode.kind === "group" && (
                <div className="flex flex-wrap items-center gap-3 rounded-lg border border-l-4 border-l-foreground/40 bg-muted/30 px-4 py-2.5">
                  <span className="text-sm">
                    <span className="font-medium">{mode.label}</span>
                    <span className="text-muted-foreground">
                      {" "}
                      · {mode.ids.length} buildings, in their status colours
                    </span>
                  </span>
                  <Button size="sm" variant="ghost" className="ml-auto" onClick={exit}>
                    <XIcon />
                    Exit
                  </Button>
                </div>
              )}
              {mode.kind === "select" && (
                <div className="flex">
                  <span className="inline-flex items-center gap-1.5 rounded-full border bg-muted/40 py-0.5 pr-1 pl-3 text-xs">
                    {!data || buildings.some((b) => b.id === mode.id) ? `Showing #${mode.id}` : `#${mode.id} is not on the map`}
                    <Button size="icon" variant="ghost" className="size-5 rounded-full" onClick={exit} aria-label="Stop showing this building">
                      <XIcon className="size-3" />
                    </Button>
                  </span>
                </div>
              )}
              <div className="flex flex-wrap items-center gap-x-5 gap-y-3">
                <form
                  className="flex items-center gap-2"
                  onSubmit={(e) => {
                    e.preventDefault()
                    search()
                  }}
                >
                  <Input
                    value={query}
                    onChange={(e) => {
                      setQuery(e.target.value)
                      setNotFound(false)
                    }}
                    placeholder="Id or name, e.g. 9464 or Copper Lane"
                    aria-label="Find a building by id or name"
                    className="h-8 w-64"
                  />
                  <Button type="submit" size="sm" variant="outline" aria-label="Find">
                    <SearchIcon />
                  </Button>
                  {terrain && (
                    <Button type="button" size="sm" variant="outline" onClick={() => setFocus((f) => ({ nonce: f.nonce + 1, whole: true }))}>
                      Whole map
                    </Button>
                  )}
                  {notFound && <span className="text-sm text-muted-foreground">Not found</span>}
                </form>
                <Toggle id="belts" label="Belts" checked={show.belts} onChange={(v) => setShow((s) => ({ ...s, belts: v }))} />
                <Toggle id="pipes" label="Pipes" checked={show.pipes} onChange={(v) => setShow((s) => ({ ...s, pipes: v }))} />
                <Toggle id="unbuilt" label="Not built" checked={show.unbuilt} onChange={(v) => setShow((s) => ({ ...s, unbuilt: v }))} />
                <Toggle id="small" label="Pillars and connectors" checked={show.small} onChange={(v) => setShow((s) => ({ ...s, small: v }))} />
              </div>
              <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={8}>
                <div className="grid gap-4 @5xl/main:grid-cols-[1fr_20rem]">
                  <div ref={mapBox} className="relative h-[70vh] min-h-96 overflow-hidden rounded-lg border bg-muted/40">
                    <MapDeck
                      onFit={() => setFocus((f) => ({ nonce: f.nonce + 1 }))}
                      iconOf={iconOf}
                      markOf={markOf}
                      buildings={shownBuildings}
                      transports={shownTransports}
                      buildingColor={buildingColor}
                      transportColor={transportColor}
                      labelColor={labelColor}
                      selected={selected}
                      onSelect={setSelected}
                      focus={focus}
                      tooltip={tooltip}
                      ringed={ringed}
                      ringColor={labelColor}
                      hoverId={hoverId}
                      pulse={pulse}
                      terrain={terrain}
                      ore={ore}
                      markedCell={ore ? markedCell : undefined}
                    />
                    {terrainOn && !terrain && (
                      <span className="absolute top-3 left-3 rounded-md border bg-background/90 px-2.5 py-1 text-xs text-muted-foreground shadow-sm">
                        {terrainError ? "The terrain could not be read" : "Reading the terrain…"}
                      </span>
                    )}
                  </div>
                  <div className="flex flex-col gap-4">
                    {(mode.kind === "vitals" || mode.kind === "group") && (
                      <VitalsList
                        buildings={litBuildings}
                        missing={mode.ids.length - litBuildings.length}
                        stateOf={(b) => context?.states.get(b.id) ?? (statusOf(b) ? STATUS_LABEL[statusOf(b)!] : undefined)}
                        colorOf={(b) => (groupMode ? buildingColor(b) : LEVEL_COLOR[level])}
                        selectedId={selected?.item.id}
                        onHover={setHoverId}
                        onShow={showBuilding}
                      />
                    )}
                    <Details
                      selected={selected}
                      machine={selected?.type === "building" ? machines.get(selected.item.id) : undefined}
                      fill={selected?.type === "building" ? storages.get(selected.item.id) : undefined}
                      status={selected?.type === "building" ? statusOf(selected.item) : undefined}
                      onVitals={selected?.type === "building" ? context?.states.get(selected.item.id) : undefined}
                      onClose={() => setSelected(undefined)}
                    />
                    {vitalsMode ? <VitalsLegend level={level} /> : <Legend colorBy={groupMode ? "status" : colorBy} />}
                    {terrain && <TerrainLegend ore={ore} />}
                  </div>
                </div>
              </LiveState>
            </CardContent>
          </Card>
          {terrain &&
            (ore ? <OreCells terrain={terrain} ore={ore} buildings={buildings} onShow={showCell} /> : <OreTotals terrain={terrain} ores={ores} />)}
        </div>
      </Section>
    </>
  )
}

function Toggle({ id, label, checked, onChange }: { id: string; label: string; checked: boolean; onChange: (value: boolean) => void }) {
  return (
    <div className="flex items-center gap-2">
      <Checkbox id={`map-${id}`} checked={checked} onCheckedChange={(v) => onChange(v === true)} />
      <Label htmlFor={`map-${id}`} className="text-sm font-normal">
        {label}
      </Label>
    </div>
  )
}

const css = (c: Rgba) => `rgba(${c[0]}, ${c[1]}, ${c[2]}, ${c[3] / 255})`

function Swatch({ color, line }: { color: Rgba; line?: boolean }) {
  return line ? (
    <span className="inline-block h-1 w-5 shrink-0 rounded-full" style={{ background: css(color) }} />
  ) : (
    <span className="inline-block size-3.5 shrink-0 rounded-sm border" style={{ background: css(color) }} />
  )
}

/** A box as it looks on the map with its corner mark, for the legend. */
function MarkSwatch({ color, mark }: { color: Rgba; mark: string }) {
  return (
    <span className="relative inline-block size-6 shrink-0 rounded-sm border" style={{ background: css(color) }} aria-hidden>
      <span className="absolute top-0.5 left-0.5 rounded-[2px] bg-black/75 px-[3px] text-[10px] leading-3 font-bold text-white">{mark}</span>
    </span>
  )
}

function Legend({ colorBy }: { colorBy: ColorBy }) {
  const fills: [string, Rgba][] =
    colorBy === "status"
      ? (["ok", "starved", "backedUp", "cannotWork", "paused", "full", "low"] as const).map((s) => [STATUS_LABEL[s], STATUS_COLOR[s]])
      : (Object.entries(KIND_COLOR) as [LayoutKind, Rgba][]).map(([k, c]) => [readableId(k), c])
  return (
    <div className="flex flex-col gap-2 rounded-lg border p-3 text-sm">
      <span className="font-medium">{colorBy === "status" ? "Buildings by status" : "Buildings by type"}</span>
      {fills.map(([label, color]) => (
        <span key={label} className="flex items-center gap-2">
          <Swatch color={color} />
          {label}
        </span>
      ))}
      {colorBy === "status" && (
        <>
          <span className="text-xs text-muted-foreground">Other buildings use their type color.</span>
          <span className="mt-1 font-medium">Corner marks</span>
          {(["cannotWork", "starved", "backedUp"] as const).map((s) => (
            <span key={s} className="flex items-center gap-2">
              <MarkSwatch color={STATUS_COLOR[s]} mark={STATUS_MARK[s]!} />
              {STATUS_LABEL[s]}
            </span>
          ))}
          <span className="text-xs text-muted-foreground">
            The same problem without relying on colour. Zoom in for the game&apos;s icon of what each box is (a storage: its
            product), closer still for its name.
          </span>
        </>
      )}
      <span className="mt-1 font-medium">Transports</span>
      {(
        [
          ["Flat conveyor", TRANSPORT_COLOR.flat],
          ["U-shape conveyor", TRANSPORT_COLOR.loose],
          ["Pipe", TRANSPORT_COLOR.pipe],
          ["Molten channel", TRANSPORT_COLOR.molten],
        ] as [string, Rgba][]
      ).map(([label, color]) => (
        <span key={label} className="flex items-center gap-2">
          <Swatch color={color} line />
          {label}
        </span>
      ))}
      <span className="text-xs text-muted-foreground">Faded: placed but not built.</span>
    </div>
  )
}

/**
 * Why the player is here, carried from the card so they never go back to Vitals to remember: the vital and its level,
 * what the card said, and its chain to step along. Back and Exit, because a dimmed map must never be mistaken for the
 * real colours.
 */
function VitalsBanner({
  mode,
  context,
  loaded,
  onStep,
  onBack,
  onExit,
}: {
  mode: Extract<MapMode, { kind: "vitals" }>
  context?: VitalsMapContext
  loaded: boolean
  onStep: (ids: number[], step: string) => void
  onBack: () => void
  onExit: () => void
}) {
  // The step whose buildings are the ones lit; none when the card's own few are lit (a part of its step).
  const lit = [...mode.ids].sort((a, b) => a - b).join(",")
  const active = context?.chain.find((s) => s.entities.map((e) => e.id).sort((a, b) => a - b).join(",") === lit)?.id
  return (
    <div className={cn("flex flex-col gap-2 rounded-lg border border-l-4 bg-muted/30 px-3 py-2.5", LEVEL_BORDER[context?.level ?? "watch"])}>
      <div className="flex flex-wrap items-start gap-x-3 gap-y-2">
        <div className="flex min-w-0 flex-1 flex-col gap-0.5">
          {context ? (
            <>
              <span className="text-xs text-muted-foreground">
                From Vitals: {areaTitle(context.area)} · <span className="font-medium">{LEVEL_LABEL[context.level]}</span>
              </span>
              <span className="text-sm font-medium">
                {context.subject}
                {context.cause && <>: {context.cause}</>}
              </span>
            </>
          ) : (
            <span className="text-sm text-muted-foreground">
              {loaded ? "Vitals no longer shows this card: it may be fixed. The buildings it named are still lit." : "Reading Vitals…"}
            </span>
          )}
        </div>
        <div className="flex shrink-0 gap-2">
          <Button size="sm" variant="outline" onClick={onBack}>
            <ArrowLeftIcon />
            Vitals
          </Button>
          <Button size="sm" variant="ghost" onClick={onExit}>
            <XIcon />
            Exit
          </Button>
        </div>
      </div>
      {/* The chain, source first, as on the card: each step with buildings on the map lights them. */}
      {context && context.chain.length > 1 && (
        <nav aria-label="Supply chain" className="flex flex-wrap items-center gap-1 text-xs">
          {context.chain.map((step, i) => {
            const ids = step.entities.map((e) => e.id)
            return (
              <span key={step.id} className="flex items-center gap-1">
                {i > 0 && <ChevronRightIcon className="size-3 text-muted-foreground" aria-hidden />}
                {ids.length > 0 ? (
                  <Button
                    size="sm"
                    variant={step.id === active ? "secondary" : "ghost"}
                    className="h-6 px-2 text-xs"
                    aria-current={step.id === active ? "true" : undefined}
                    onClick={() => onStep(ids, step.id)}
                  >
                    {step.name}
                    <span className="tabular-nums text-muted-foreground">{ids.length}</span>
                    {step.cause && (
                      <span className={cn("text-[10px] font-semibold uppercase", context.level === "critical" ? "text-status-critical" : "text-status-warning")}>
                        starts here
                      </span>
                    )}
                  </Button>
                ) : (
                  <span className="px-2 text-muted-foreground">{step.name}</span>
                )}
              </span>
            )
          })}
        </nav>
      )}
    </div>
  )
}

/** The lit buildings to step through: hover lights one on the map, click centres it. Recognition, not recall. */
function VitalsList({
  buildings,
  missing,
  stateOf,
  colorOf,
  selectedId,
  onHover,
  onShow,
}: {
  buildings: LayoutBuilding[]
  missing: number
  stateOf: (b: LayoutBuilding) => string | undefined
  colorOf: (b: LayoutBuilding) => Rgba
  selectedId?: number
  onHover: (id: number | undefined) => void
  onShow: (b: LayoutBuilding) => void
}) {
  return (
    <div className="flex flex-col gap-1 rounded-lg border p-2 text-sm">
      <span className="px-1 font-medium">
        {buildings.length} {buildings.length === 1 ? "building" : "buildings"} lit
      </span>
      <ul className="flex flex-col" onMouseLeave={() => onHover(undefined)}>
        {buildings.map((b) => (
          <li key={b.id}>
            <button
              type="button"
              onMouseEnter={() => onHover(b.id)}
              onFocus={() => onHover(b.id)}
              onBlur={() => onHover(undefined)}
              onClick={() => onShow(b)}
              className={cn(
                "flex w-full items-start gap-2 rounded-md px-1 py-1 text-left outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring",
                b.id === selectedId && "bg-muted",
              )}
            >
              <span className="mt-1 size-2.5 shrink-0 rounded-sm" style={{ background: css(colorOf(b)) }} aria-hidden />
              <span className="flex min-w-0 flex-col">
                <span className="truncate font-medium">
                  {b.title ?? b.name} <span className="font-normal text-muted-foreground">#{b.id}</span>
                </span>
                {stateOf(b) && <span className="text-xs text-muted-foreground">{stateOf(b)}</span>}
              </span>
            </button>
          </li>
        ))}
      </ul>
      {missing > 0 && <span className="px-1 text-xs text-muted-foreground">{missing} no longer on the map (removed since)</span>}
    </div>
  )
}

function VitalsLegend({ level }: { level: VitalsLevel }) {
  return (
    <div className="flex flex-col gap-2 rounded-lg border p-3 text-sm">
      <span className="flex items-center gap-2">
        <Swatch color={LEVEL_COLOR[level]} />
        On the Vitals card
      </span>
      <span className="flex items-center gap-2">
        <Swatch color={DIM} />
        The rest of the base
      </span>
      <span className="text-xs text-muted-foreground">Exit for the usual status and type colours.</span>
    </div>
  )
}

function Details({
  selected,
  machine,
  fill,
  status,
  onVitals,
  onClose,
}: {
  selected?: MapSelection
  machine?: MachineDetail
  fill?: { product?: string; quantity: number; capacity: number }
  status?: MachineStatus | StorageStatus
  /** What the Vitals card says about it, in Vitals mode. */
  onVitals?: string
  onClose: () => void
}) {
  const { open } = usePanel()
  const names = useNames()
  const { data: gameData } = useGameData()
  const byRecipe = useMemo(() => outputsByRecipe(gameData?.recipes), [gameData])
  if (!selected) {
    return <div className="rounded-lg border p-3 text-sm text-muted-foreground">Click a building or belt to see its details.</div>
  }
  const rows: [string, React.ReactNode][] = []
  // The building's own panel: a machine opens its group (building and recipes), a storage its storage panel.
  let item: PanelItem | undefined
  if (selected.type === "building") {
    const b = selected.item
    if (b.kind === "machine") item = { kind: "machine", building: b.building, recipes: b.recipes ?? [], name: b.name }
    if (b.kind === "storage") item = { kind: "storage", id: b.id, name: b.title ?? b.name }
    rows.push(["Building", b.title ? `${b.name}` : b.building])
    rows.push(["Tiles", `x ${b.minX}..${b.maxX}, y ${b.minY}..${b.maxY}`])
    rows.push(["Size", `${b.maxX - b.minX + 1} × ${b.maxY - b.minY + 1}, height ${b.z}`])
    rows.push(["Rotation", `${b.rotation}°${b.reflected ? ", mirrored" : ""}`])
    const made = productsMade(b.recipes ?? [], byRecipe)
    if (made.length) {
      rows.push([
        "Makes",
        <span key="makes" className="flex flex-wrap gap-x-2">
          {made.map((id) => (
            <button key={id} type="button" className={PANEL_LINK} onClick={() => open({ kind: "product", id, name: names(id) })}>
              {names(id)}
            </button>
          ))}
        </span>,
      ])
    } else if (b.recipes?.length) rows.push(["Recipes", b.recipes.map(readableId).join(", ")])
    if (onVitals) rows.push(["On Vitals", onVitals])
    if (status) rows.push(["Status", STATUS_LABEL[status]])
    if (machine?.lastMonth) {
      const t = machine.lastMonth
      rows.push(["Last month", `${fmt(t.working, 0)}% working, ${fmt(t.missingInput, 0)}% missing input, ${fmt(t.fullOutput, 0)}% output full`])
    }
    if (fill) {
      const product = fill.product
      rows.push([
        "Stored",
        <span key="stored">
          {product && (
            <>
              <button type="button" className={PANEL_LINK} onClick={() => open({ kind: "product", id: product, name: names(product) })}>
                {names(product)}
              </button>
              {": "}
            </>
          )}
          {fmt(fill.quantity, 0)} / {fmt(fill.capacity, 0)}
        </span>,
      ])
    }
  } else {
    const t = selected.item
    const first = t.pivots[0]
    const last = t.pivots[t.pivots.length - 1]
    rows.push(["Length", `${t.length} tiles, ${Math.max(0, t.pivots.length - 1)} segments`])
    if (first && last) rows.push(["Runs", `${first[0]},${first[1]} → ${last[0]},${last[1]}`])
    rows.push(["Height", `${Math.min(...t.pivots.map((p) => p[2]))}–${Math.max(...t.pivots.map((p) => p[2]))}`])
    if (!t.constructed) rows.push(["Status", "Not built"])
  }
  const title = selected.type === "building" ? (selected.item.title ?? selected.item.name) : selected.item.name
  return (
    <div className="flex flex-col gap-2 rounded-lg border p-3 text-sm">
      <div className="flex items-start justify-between gap-2">
        <span className="font-medium">
          {item ? (
            <button type="button" className={PANEL_LINK} onClick={() => open(item)}>
              {title}
            </button>
          ) : (
            title
          )}{" "}
          <span className="text-muted-foreground">({selected.item.id})</span>
        </span>
        <Button size="icon" variant="ghost" className="size-6" onClick={onClose} aria-label="Clear selection">
          <XIcon />
        </Button>
      </div>
      <dl className="grid grid-cols-[5.5rem_1fr] gap-x-2 gap-y-1">
        {rows.map(([k, v]) => (
          <div key={k} className="contents">
            <dt className="text-muted-foreground">{k}</dt>
            <dd>{v}</dd>
          </div>
        ))}
      </dl>
    </div>
  )
}

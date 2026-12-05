"use client"

import { useCallback, useMemo, useState } from "react"
import dynamic from "next/dynamic"
import { useTheme } from "next-themes"
import { LocateFixedIcon, SearchIcon, XIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Button } from "@/components/ui/button"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Checkbox } from "@/components/ui/checkbox"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Skeleton } from "@/components/ui/skeleton"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useLayout, useMachineDetail, useNetwork } from "@/hooks/use-coi"
import { FULL, LOW, fmt, machineStatusOf, readableId, type MachineStatus } from "@/lib/coi/derive"
import type { LayoutBuilding, LayoutKind, LayoutTransport, MachineDetail } from "@/lib/coi/types"

import { LiveState } from "./live-state"
import type { MapFocus, MapSelection, Rgba } from "./map-deck"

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
// The dashboard's status palette (globals.css --status-*).
const STATUS_COLOR: Record<MachineStatus | StorageStatus, Rgba> = {
  ok: [10, 172, 35, 220],
  backedUp: [251, 179, 21, 230],
  full: [251, 179, 21, 230],
  starved: [241, 138, 89, 230],
  low: [241, 138, 89, 230],
  idle: [241, 138, 89, 150],
  cannotWork: [220, 60, 61, 240],
  paused: [120, 120, 130, 180],
  unbuilt: [148, 163, 184, 60],
}
const STATUS_LABEL: Record<MachineStatus | StorageStatus, string> = {
  ok: "Working",
  backedUp: "Output full",
  full: "Storage full",
  starved: "Starved",
  low: "Storage low",
  idle: "Idle, no input",
  cannotWork: "Cannot work",
  paused: "Paused",
  unbuilt: "Not built",
}
const UNBUILT_ALPHA = 60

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

export function MapView() {
  const { data, error, isLoading } = useLayout()
  const { data: detail } = useMachineDetail()
  const { data: network } = useNetwork()
  const { resolvedTheme } = useTheme()

  const [colorBy, setColorBy] = useState<ColorBy>("status")
  const [show, setShow] = useState({ belts: true, pipes: true, unbuilt: true, small: false })
  const [selected, setSelected] = useState<MapSelection>()
  const [focus, setFocus] = useState<MapFocus>({ nonce: 0 })
  const [query, setQuery] = useState("")
  const [notFound, setNotFound] = useState(false)

  const buildings = useMemo(() => data?.buildings ?? [], [data])
  const transports = useMemo(() => data?.transports ?? [], [data])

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
      // Status mode colors machines and storages by status; everything else keeps its type color.
      const status = colorBy === "status" && b.constructed ? statusOf(b) : undefined
      const base = status ? STATUS_COLOR[status] : KIND_COLOR[b.kind]
      return b.constructed ? base : withAlpha(base, UNBUILT_ALPHA)
    },
    [colorBy, statusOf],
  )
  const transportColor = useCallback(
    (t: LayoutTransport): Rgba => (t.constructed ? TRANSPORT_COLOR[transportKind(t)] : withAlpha(TRANSPORT_COLOR[transportKind(t)], UNBUILT_ALPHA)),
    [],
  )
  const labelColor: Rgba = resolvedTheme === "dark" ? [250, 250, 250, 235] : [24, 24, 27, 235]

  const shownBuildings = useMemo(
    () => buildings.filter((b) => (show.unbuilt || b.constructed) && (show.small || !isSmall(b))),
    [buildings, show],
  )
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
    const problems = buildings.filter((b) => {
      const s = statusOf(b)
      return s === "starved" || s === "backedUp" || s === "cannotWork" || s === "idle"
    }).length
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
          value={counts.problems}
          headline="Starved, output full or cannot work"
          detail="Last month, colored on the map in status mode"
        />
      </SectionCards>
      <Section>
        <Card>
          <CardHeader>
            <CardTitle>Base map</CardTitle>
            <CardDescription>Drag to pan, scroll to zoom. North is up. Click a building or belt for details.</CardDescription>
            <CardAction>
              <ToggleGroup type="single" variant="outline" size="sm" value={colorBy} onValueChange={(v) => v && setColorBy(v as ColorBy)}>
                <ToggleGroupItem value="status">Status</ToggleGroupItem>
                <ToggleGroupItem value="kind">Type</ToggleGroupItem>
              </ToggleGroup>
            </CardAction>
          </CardHeader>
          <CardContent className="flex flex-col gap-4">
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
                <Button type="button" size="sm" variant="outline" onClick={() => setFocus((f) => ({ nonce: f.nonce + 1 }))} aria-label="Fit the whole base">
                  <LocateFixedIcon />
                  Fit
                </Button>
                {notFound && <span className="text-sm text-muted-foreground">Not found</span>}
              </form>
              <Toggle id="belts" label="Belts" checked={show.belts} onChange={(v) => setShow((s) => ({ ...s, belts: v }))} />
              <Toggle id="pipes" label="Pipes" checked={show.pipes} onChange={(v) => setShow((s) => ({ ...s, pipes: v }))} />
              <Toggle id="unbuilt" label="Not built" checked={show.unbuilt} onChange={(v) => setShow((s) => ({ ...s, unbuilt: v }))} />
              <Toggle id="small" label="Pillars and connectors" checked={show.small} onChange={(v) => setShow((s) => ({ ...s, small: v }))} />
            </div>
            <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={8}>
              <div className="grid gap-4 @5xl/main:grid-cols-[1fr_20rem]">
                <div className="h-[70vh] min-h-96 overflow-hidden rounded-lg border bg-muted/40">
                  <MapDeck
                    buildings={shownBuildings}
                    transports={shownTransports}
                    buildingColor={buildingColor}
                    transportColor={transportColor}
                    labelColor={labelColor}
                    selected={selected}
                    onSelect={setSelected}
                    focus={focus}
                    tooltip={tooltip}
                  />
                </div>
                <div className="flex flex-col gap-4">
                  <Details
                    selected={selected}
                    machine={selected?.type === "building" ? machines.get(selected.item.id) : undefined}
                    fill={selected?.type === "building" ? storages.get(selected.item.id) : undefined}
                    status={selected?.type === "building" ? statusOf(selected.item) : undefined}
                    onClose={() => setSelected(undefined)}
                  />
                  <Legend colorBy={colorBy} />
                </div>
              </div>
            </LiveState>
          </CardContent>
        </Card>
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
      {colorBy === "status" && <span className="text-xs text-muted-foreground">Other buildings use their type color.</span>}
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

function Details({
  selected,
  machine,
  fill,
  status,
  onClose,
}: {
  selected?: MapSelection
  machine?: MachineDetail
  fill?: { product?: string; quantity: number; capacity: number }
  status?: MachineStatus | StorageStatus
  onClose: () => void
}) {
  if (!selected) {
    return <div className="rounded-lg border p-3 text-sm text-muted-foreground">Click a building or belt to see its details.</div>
  }
  const rows: [string, React.ReactNode][] = []
  if (selected.type === "building") {
    const b = selected.item
    rows.push(["Building", b.title ? `${b.name}` : b.building])
    rows.push(["Tiles", `x ${b.minX}..${b.maxX}, y ${b.minY}..${b.maxY}`])
    rows.push(["Size", `${b.maxX - b.minX + 1} × ${b.maxY - b.minY + 1}, height ${b.z}`])
    rows.push(["Rotation", `${b.rotation}°${b.reflected ? ", mirrored" : ""}`])
    if (b.recipes?.length) rows.push(["Recipes", b.recipes.map(readableId).join(", ")])
    if (status) rows.push(["Status", STATUS_LABEL[status]])
    if (machine?.lastMonth) {
      const t = machine.lastMonth
      rows.push(["Last month", `${fmt(t.working, 0)}% working, ${fmt(t.missingInput, 0)}% missing input, ${fmt(t.fullOutput, 0)}% output full`])
    }
    if (fill) rows.push(["Stored", `${fill.product ? readableId(fill.product.replace(/^Product_/, "")) + ": " : ""}${fmt(fill.quantity, 0)} / ${fmt(fill.capacity, 0)}`])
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
          {title} <span className="text-muted-foreground">({selected.item.id})</span>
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

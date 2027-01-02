"use client"

import { useEffect, useMemo, useRef, useState, type PointerEvent as ReactPointerEvent } from "react"
import {
  CircleHelpIcon,
  DropletIcon,
  GemIcon,
  HomeIcon,
  HouseIcon,
  MapPinIcon,
  PickaxeIcon,
  SailboatIcon,
  ShipIcon,
  SwordsIcon,
  type LucideIcon,
} from "lucide-react"

import { useIconUrl } from "@/hooks/use-coi"
import { CtrlZoomHint, useCtrlZoom } from "./ctrl-zoom"
import { MapZoomButtons, ZOOM_STEP } from "./map-zoom-buttons"
import type { MainShip, World } from "@/lib/coi/types"
import { markerOf, routesOf, type Marker, type MarkerIcon, type MarkerTone } from "@/lib/coi/world-map"

const ICONS: Record<MarkerIcon, LucideIcon> = {
  home: HomeIcon,
  enemy: SwordsIcon,
  oilRig: DropletIcon,
  mine: PickaxeIcon,
  wreck: ShipIcon,
  settlement: HouseIcon,
  treasure: GemIcon,
  site: MapPinIcon,
  unknown: CircleHelpIcon,
}

const COLOR: Record<MarkerTone, string> = {
  good: "var(--status-good)",
  warning: "var(--status-warning)",
  serious: "var(--status-serious)",
  critical: "var(--status-critical)",
  muted: "var(--muted-foreground)",
  home: "var(--foreground)",
}

type View = { x: number; y: number; w: number; h: number }

/** Marker radius on screen, in pixels: it stays the same size at any zoom. */
const RADIUS = 13
/** A name is drawn under a marker only when the nearest other marker is at least this far on screen (no overlap). */
const LABEL_ROOM = 72
/** The view's width to height when fitted: about the map's box on a wide screen (narrower ones letterbox). */
const ASPECT = 16 / 10

/**
 * The game's world map in its own layout: every revealed location at the place the game draws it, the routes between
 * revealed ones, and the ship. Nothing the game's map keeps hidden (the route leaves it out). Drag to pan, wheel or
 * the buttons to zoom. A marker's tooltip is `describe(id)`; clicking it calls `onSelect`.
 */
export function WorldMap({
  world,
  selected,
  onSelect,
  describe,
  nameOf,
}: {
  world: World
  selected?: number
  onSelect: (id: number) => void
  describe: (id: number) => string
  /** The short name drawn under a marker, as the game names the location. */
  nameOf: (id: number) => string
}) {
  const height = world.mapHeight ?? 0
  const markers = useMemo(() => world.locations.map((l) => markerOf(l, world.homeId, world.ship)).filter((m): m is Marker => !!m), [world])
  // A mine or oil rig shows the game's icon of what it gives (coal, crude oil), so the resource is seen without a click;
  // the lucide glyph stays when the icon is missing.
  const iconUrl = useIconUrl()
  const [noIcon, setNoIcon] = useState<ReadonlySet<string>>(new Set())
  const productOf = useMemo(
    () => new Map(world.locations.filter((l) => l.site?.product && l.site.kind === "mine").map((l) => [l.id, l.site!.product!])),
    [world],
  )
  const routes = useMemo(() => routesOf(world.routes ?? [], markers), [world.routes, markers])
  // The svg is there only with markers: the wheel listener is attached once it is.
  const hasMarkers = markers.length > 0
  const fit = useMemo(() => fitView(markers, world.ship, height), [markers, world.ship, height])
  const [view, setView] = useState<View>(fit)
  const box = useRef<HTMLDivElement>(null)
  const [size, setSize] = useState({ w: 900, h: 416 })
  const drag = useRef<{ id: number; x: number; y: number; view: View } | null>(null)
  const svg = useRef<SVGSVGElement>(null)
  // As on the Map page: a plain wheel scrolls the page (stopped before the map, with a hint), Ctrl + wheel zooms.
  const hint = useCtrlZoom(box)

  useEffect(() => {
    const el = box.current
    if (!el) return
    const observer = new ResizeObserver(([entry]) =>
      setSize({
        w: entry.contentRect.width || 900,
        h: entry.contentRect.height || 416,
      }),
    )
    observer.observe(el)
    return () => observer.disconnect()
  }, [])

  // Map units per screen pixel: the viewBox keeps its aspect ratio ("meet"), so the tighter side sets it.
  const unit = Math.max(view.w / size.w, view.h / size.h)
  const r = RADIUS * unit
  const svgY = (y: number) => height - y
  // Each marker's nearest neighbour, in map units: its name shows only with room for it at this zoom.
  const nearest = useMemo(
    () => new Map(markers.map((m) => [m.id, Math.min(Infinity, ...markers.filter((o) => o !== m).map((o) => Math.hypot(o.x - m.x, o.y - m.y)))])),
    [markers],
  )
  // The ship at a location is a ring around it (no icon over the marker); at sea it is drawn where it is.
  const ship = world.ship
  const shipAt = ship?.x != null && ship.y != null ? markers.find((m) => Math.hypot(m.x - ship.x!, m.y - ship.y!) < 1) : undefined

  const zoom = (factor: number) =>
    setView((v) => {
      const cx = v.x + v.w / 2
      const cy = v.y + v.h / 2
      return {
        x: cx - v.w / 2 / factor,
        y: cy - v.h / 2 / factor,
        w: v.w / factor,
        h: v.h / factor,
      }
    })

  // Ctrl + wheel (useCtrlZoom lets only that through, and stops the browser's page zoom) zooms at the pointer.
  useEffect(() => {
    const el = svg.current
    if (!el) return
    const onWheel = (e: WheelEvent) => {
      if (!e.ctrlKey && !e.metaKey) return
      const rect = el.getBoundingClientRect()
      const factor = e.deltaY < 0 ? ZOOM_STEP : 1 / ZOOM_STEP
      setView((v) => {
        const k = Math.max(v.w / rect.width, v.h / rect.height)
        const cx = v.x + v.w / 2 + (e.clientX - rect.left - rect.width / 2) * k
        const cy = v.y + v.h / 2 + (e.clientY - rect.top - rect.height / 2) * k
        return {
          x: cx - (cx - v.x) / factor,
          y: cy - (cy - v.y) / factor,
          w: v.w / factor,
          h: v.h / factor,
        }
      })
    }
    el.addEventListener("wheel", onWheel)
    return () => el.removeEventListener("wheel", onWheel)
  }, [hasMarkers])

  const onPointerDown = (e: ReactPointerEvent<SVGSVGElement>) => {
    if ((e.target as Element).closest("[data-marker]")) return
    e.currentTarget.setPointerCapture(e.pointerId)
    drag.current = { id: e.pointerId, x: e.clientX, y: e.clientY, view }
  }
  const onPointerMove = (e: ReactPointerEvent<SVGSVGElement>) => {
    const d = drag.current
    if (!d || d.id !== e.pointerId) return
    const rect = e.currentTarget.getBoundingClientRect()
    const k = Math.max(d.view.w / rect.width, d.view.h / rect.height)
    setView({
      ...d.view,
      x: d.view.x - (e.clientX - d.x) * k,
      y: d.view.y - (e.clientY - d.y) * k,
    })
  }
  const onPointerUp = () => (drag.current = null)

  if (markers.length === 0) return null

  return (
    <div ref={box} className="relative h-[70vh] min-h-96 overflow-hidden rounded-lg border bg-muted/40">
      <svg
        ref={svg}
        role="group"
        aria-label="World map"
        viewBox={`${view.x} ${view.y} ${view.w} ${view.h}`}
        preserveAspectRatio="xMidYMid meet"
        className="block size-full cursor-grab touch-none select-none active:cursor-grabbing"
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerUp}
      >
        {routes.map(({ key, a, b }) => (
          <line
            key={key}
            x1={a.x}
            y1={svgY(a.y)}
            x2={b.x}
            y2={svgY(b.y)}
            stroke="var(--muted-foreground)"
            strokeOpacity={0.5}
            strokeWidth={1.5 * unit}
            strokeDasharray={`${4 * unit} ${4 * unit}`}
          />
        ))}
        {markers.map((m) => {
          const Icon = ICONS[m.icon]
          const isSelected = m.id === selected
          const label = describe(m.id)
          return (
            <g
              key={m.id}
              data-marker
              role="button"
              tabIndex={0}
              aria-label={label}
              aria-pressed={isSelected}
              className="cursor-pointer outline-none [&:focus-visible>circle]:stroke-ring"
              onClick={() => onSelect(m.id)}
              onKeyDown={(e) => {
                if (e.key === "Enter" || e.key === " ") {
                  e.preventDefault()
                  onSelect(m.id)
                }
              }}
            >
              <title>{label}</title>
              <circle
                cx={m.x}
                cy={svgY(m.y)}
                r={isSelected ? r * 1.25 : r}
                fill="var(--card)"
                stroke={isSelected ? "var(--foreground)" : COLOR[m.tone]}
                strokeWidth={(isSelected ? 3 : 2) * unit}
              />
              {shipAt?.id === m.id && (
                <circle
                  cx={m.x}
                  cy={svgY(m.y)}
                  r={r * 1.7}
                  fill="none"
                  stroke="var(--primary)"
                  strokeWidth={2 * unit}
                  strokeDasharray={`${3 * unit} ${2.5 * unit}`}
                />
              )}
              {productOf.has(m.id) && !noIcon.has(productOf.get(m.id)!) ? (
                <image
                  href={iconUrl(productOf.get(m.id)!)}
                  x={m.x - r * 0.7}
                  y={svgY(m.y) - r * 0.7}
                  width={r * 1.4}
                  height={r * 1.4}
                  aria-hidden
                  onError={() => setNoIcon((s) => new Set(s).add(productOf.get(m.id)!))}
                />
              ) : (
                <Icon x={m.x - r * 0.6} y={svgY(m.y) - r * 0.6} width={r * 1.2} height={r * 1.2} color={COLOR[m.tone]} strokeWidth={2.25} aria-hidden />
              )}
              {(isSelected || (nearest.get(m.id) ?? Infinity) / unit >= LABEL_ROOM) && (
                <text
                  x={m.x}
                  y={svgY(m.y) + r * (shipAt?.id === m.id ? 2.9 : 2.3)}
                  textAnchor="middle"
                  fontSize={12 * unit}
                  fill={isSelected ? "var(--foreground)" : "var(--muted-foreground)"}
                  fontWeight={isSelected ? 600 : 400}
                  paintOrder="stroke"
                  stroke="var(--background)"
                  strokeWidth={3 * unit}
                  aria-hidden
                >
                  {nameOf(m.id)}
                </text>
              )}
            </g>
          )
        })}
        {ship?.x != null && ship.y != null && !shipAt && (
          <g aria-label="Your ship, at sea" pointerEvents="none">
            <circle cx={ship.x} cy={svgY(ship.y)} r={r * 0.95} fill="var(--card)" stroke="var(--primary)" strokeWidth={2 * unit} />
            <SailboatIcon
              x={ship.x - r * 0.6}
              y={svgY(ship.y) - r * 0.6}
              width={r * 1.2}
              height={r * 1.2}
              color="var(--primary)"
              strokeWidth={2.5}
              aria-hidden
            />
          </g>
        )}
      </svg>
      <CtrlZoomHint show={hint} />
      <MapZoomButtons onZoom={zoom} onFit={() => setView(fit)} fitLabel="Fit all locations" />
    </div>
  )
}

/** The revealed locations and the ship, with a margin, in a 21:9 view (the map itself can be mostly hidden). */
function fitView(markers: readonly Marker[], ship: MainShip | undefined, height: number): View {
  const xs = markers.map((m) => m.x)
  const ys = markers.map((m) => height - m.y)
  if (ship?.x != null && ship.y != null) {
    xs.push(ship.x)
    ys.push(height - ship.y)
  }
  if (xs.length === 0) return { x: 0, y: 0, w: 160, h: 90 }
  const minX = Math.min(...xs)
  const maxX = Math.max(...xs)
  const minY = Math.min(...ys)
  const maxY = Math.max(...ys)
  const pad = Math.max(40, 0.15 * Math.max(maxX - minX, maxY - minY))
  let w = maxX - minX + 2 * pad
  let h = maxY - minY + 2 * pad
  if (w / h > ASPECT) h = w / ASPECT
  else w = h * ASPECT
  const cx = (minX + maxX) / 2
  const cy = (minY + maxY) / 2
  return { x: cx - w / 2, y: cy - h / 2, w, h }
}

/** What the icons and colours mean, in the Map page's legend style. */
export function WorldMapLegend() {
  const icons: [MarkerIcon, string][] = [
    ["home", "Home"],
    ["oilRig", "Oil rig (once explored: the crude oil icon)"],
    ["mine", "Mine (once explored: what it mines)"],
    ["wreck", "Cargo ship wreck"],
    ["settlement", "Settlement"],
    ["enemy", "Enemy"],
    ["treasure", "Treasure"],
    ["unknown", "Not explored yet"],
  ]
  const colors: [MarkerTone, string][] = [
    ["good", "Repaired, or an enemy you should beat"],
    ["warning", "To repair, or a close fight"],
    ["critical", "An enemy stronger than you"],
    ["muted", "Nothing known yet"],
  ]
  return (
    <div className="flex flex-col gap-2 rounded-lg border p-3 text-sm">
      <span className="font-medium">Locations</span>
      {icons.map(([icon, label]) => {
        const Icon = ICONS[icon]
        return (
          <span key={icon} className="flex items-center gap-2">
            <Icon className="size-4 text-muted-foreground" aria-hidden />
            {label}
          </span>
        )
      })}
      <span className="mt-1 font-medium">Colours</span>
      {colors.map(([tone, label]) => (
        <span key={tone} className="flex items-center gap-2">
          <span className="size-3 shrink-0 rounded-full border-2" style={{ borderColor: COLOR[tone] }} aria-hidden />
          {label}
        </span>
      ))}
      <span className="mt-1 flex items-center gap-2">
        <span className="size-4 shrink-0 rounded-full border-2 border-dashed border-primary" aria-hidden />
        Your ship is here
      </span>
    </div>
  )
}

"use client"

import { useEffect, useMemo, useRef, useState } from "react"
import { OrthographicView, type OrthographicViewState, type PickingInfo } from "@deck.gl/core"
import { IconLayer, PathLayer, PolygonLayer, ScatterplotLayer, TextLayer } from "@deck.gl/layers"
import DeckGL from "@deck.gl/react"

import type { LayoutBuilding, LayoutTransport, MineTowerArea, Terrain, TerrainCell } from "@/lib/coi/types"

import { CtrlZoomHint, useCtrlZoom } from "./ctrl-zoom"
import { MapZoomButtons } from "./map-zoom-buttons"
import { cellColor, cellTooltip, maxOreOf, type Ore } from "./terrain-shared"

export type Rgba = [number, number, number, number]
export type MapSelection = { type: "building"; item: LayoutBuilding } | { type: "transport"; item: LayoutTransport }
/**
 * Change `nonce` to move the camera: to `x, y` (tiles) at `zoom`, or to fit `box` (a few buildings), or to fit the
 * whole terrain with `whole` (when it is shown), or to fit the base when none is given.
 */
export type MapFocus = { nonce: number; x?: number; y?: number; zoom?: number; box?: { x0: number; y0: number; x1: number; y1: number }; whole?: boolean }

// x grows east and y grows north in the game, so the view keeps y pointing up.
const VIEW = new OrthographicView({ id: "map", flipY: false, controller: true })
// A name is drawn only where it fits: inside its building's width, and at least this many pixels tall on screen, so
// names never run into each other; zooming in brings the rest (progressive disclosure).
const LABEL_MIN_PX = 8
// Average glyph width per unit of font size (system-ui, semibold).
const GLYPH_WIDTH = 0.6
/** The label's size in tiles: about 28% of the footprint's narrow side, smaller when the name is too long for its width. */
const labelSize = (b: LayoutBuilding) => {
  const w = b.maxX - b.minX + 1
  const h = b.maxY - b.minY + 1
  return Math.min(Math.min(w, h) * 0.28, (w * 0.9) / (Math.max(1, (b.title ?? b.name).length) * GLYPH_WIDTH))
}
// The game's icon for what a box is (a storage's product, a machine's building): once it is this many pixels, about
// where a name does not fit yet, so colour only far out, the icon at middle zoom, the name under it close up.
const ICON_MIN_PX = 14
// Large enough that an icon keeps growing with its box while zooming in, instead of stopping early and looking smaller
// and smaller inside it.
const ICON_MAX_PX = 72
const iconSize = (b: LayoutBuilding) => Math.min(b.maxX - b.minX + 1, b.maxY - b.minY + 1) * 0.42
// The corner mark that says a problem without colour (WCAG 1.4.1): once it is this many pixels.
const MARK_MIN_PX = 7
const markSize = (b: LayoutBuilding) => Math.min(b.maxX - b.minX + 1, b.maxY - b.minY + 1) * 0.2
const centre = (b: LayoutBuilding): [number, number] => [(b.minX + b.maxX + 1) / 2, (b.minY + b.maxY + 1) / 2]
const BOX_MAX_ZOOM = 3.5 // fitting one small building should not fill the screen with it
const PULSE_WIDTH = 10 // pixels: the outline of ringed buildings when they arrive, shrinking back to RING_WIDTH
const RING_WIDTH = 3

const rect = (b: { minX: number; minY: number; maxX: number; maxY: number }): [number, number][] => [
  [b.minX, b.minY],
  [b.maxX + 1, b.minY],
  [b.maxX + 1, b.maxY + 1],
  [b.minX, b.maxY + 1],
]
const cellRect = (c: TerrainCell) => rect({ minX: c.x0, minY: c.y0, maxX: c.x1, maxY: c.y1 })
const TIP_STYLE = { fontSize: "12px", padding: "6px 8px", borderRadius: "6px", whiteSpace: "pre" }

export function MapDeck({
  buildings,
  transports,
  buildingColor,
  transportColor,
  labelColor,
  selected,
  onSelect,
  focus,
  tooltip,
  ringed,
  ringColor = [255, 255, 255, 255],
  hoverId,
  pulse = false,
  terrain,
  ore,
  markedCell,
  onFit,
  iconOf,
  markOf,
}: {
  buildings: LayoutBuilding[]
  transports: LayoutTransport[]
  buildingColor: (b: LayoutBuilding) => Rgba
  transportColor: (t: LayoutTransport) => Rgba
  labelColor: Rgba
  selected?: MapSelection
  onSelect: (selection: MapSelection | undefined) => void
  focus: MapFocus
  tooltip: (selection: MapSelection) => string
  /** Buildings drawn with a thick outline (Vitals mode: the card's buildings), so they stand out without colour alone. */
  ringed?: ReadonlySet<number>
  ringColor?: Rgba
  /** A building outlined thicker still (the one under the pointer in a list). */
  hoverId?: number
  /** True for a moment after arriving: the ring starts wide and shrinks, one pulse. */
  pulse?: boolean
  /** The ground under the base (land, sea depth, and `ore` where it is), with mine tower areas; none while off. */
  terrain?: Terrain
  ore?: Ore
  /** A cell outlined (one picked in the richest cells table). */
  markedCell?: TerrainCell
  /** The fit button: the same as the caller's own fit (the whole base). */
  onFit: () => void
  /** The game icon's URL for a building (a storage's product, a machine's building), or none. */
  iconOf?: (b: LayoutBuilding) => string | undefined
  /** The problem mark for a building (! cannot work, ↓ starved, ■ output full), or none. */
  markOf?: (b: LayoutBuilding) => string | undefined
}) {
  const box = useRef<HTMLDivElement>(null)
  const zoomHint = useCtrlZoom(box)
  const [viewState, setViewState] = useState<OrthographicViewState>({ target: [0, 0, 0], zoom: 0 })

  // Everything's bounds, for the fit-to-view focus.
  const extent = useMemo(() => {
    if (buildings.length === 0) return undefined
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity
    for (const b of buildings) {
      x0 = Math.min(x0, b.minX)
      y0 = Math.min(y0, b.minY)
      x1 = Math.max(x1, b.maxX + 1)
      y1 = Math.max(y1, b.maxY + 1)
    }
    return { x0, y0, x1, y1 }
  }, [buildings])

  // The canvas size, for fitting the base into view.
  const [size, setSize] = useState<{ w: number; h: number }>()
  useEffect(() => {
    const el = box.current
    if (!el) return
    const observer = new ResizeObserver(([entry]) => setSize({ w: entry.contentRect.width, h: entry.contentRect.height }))
    observer.observe(el)
    return () => observer.disconnect()
  }, [])

  // Move the camera only when the caller asks (a new nonce), never on a data refresh. A fit waits until both the
  // data and the canvas size are known. State is adjusted while rendering, as React recommends over an effect.
  const [appliedNonce, setAppliedNonce] = useState<number>()
  const target = focus.x != null && focus.y != null
  if (appliedNonce !== focus.nonce && (target || (extent && size && size.w > 0))) {
    setAppliedNonce(focus.nonce)
    if (target) {
      setViewState((v) => ({ ...v, target: [focus.x!, focus.y!, 0], zoom: focus.zoom ?? 3, transitionDuration: 400 }))
    } else if (size) {
      // A box gets a margin of a third around it, so the buildings around them still say where they are.
      const box = focus.box
      const b = box ?? (focus.whole && terrain ? { x0: 0, y0: 0, x1: terrain.width, y1: terrain.height } : extent!)
      const pad = box ? 1.5 : 1
      const fit = Math.log2(Math.min(size.w / Math.max(1, (b.x1 - b.x0) * pad), size.h / Math.max(1, (b.y1 - b.y0) * pad))) - 0.2
      const zoom = box ? Math.min(fit, BOX_MAX_ZOOM) : fit
      setViewState({ target: [(b.x0 + b.x1) / 2, (b.y0 + b.y1) / 2, 0], zoom })
    }
  }

  const selectedId = selected?.item.id
  const maxOre = useMemo(() => (terrain ? maxOreOf(terrain, ore) : 1), [terrain, ore])
  const zoom = typeof viewState.zoom === "number" ? viewState.zoom : 0

  const scale = 2 ** zoom
  const named = (b: LayoutBuilding) => (b.kind === "machine" || b.kind === "storage") && labelSize(b) * scale >= LABEL_MIN_PX
  const iconShown = (b: LayoutBuilding) => (b.kind === "machine" || b.kind === "storage") && !!iconOf?.(b) && iconSize(b) * scale >= ICON_MIN_PX
  const withLabel = buildings.filter(named)
  const withIcon = buildings.filter(iconShown)
  const withMark = markOf ? buildings.filter((b) => !!markOf(b) && markSize(b) * scale >= MARK_MIN_PX) : []
  // Above the name when the name shows, else in the middle.
  const iconPosition = (b: LayoutBuilding): [number, number] => {
    const [x, y] = centre(b)
    return named(b) ? [x, y + (b.maxY - b.minY + 1) * 0.12] : [x, y]
  }
  const disc: Rgba = labelColor[0] > 128 ? [24, 24, 27, 225] : [255, 255, 255, 235]

  const layers = [
    terrain &&
      new PolygonLayer<TerrainCell>({
        id: "cells",
        data: terrain.cells,
        getPolygon: cellRect,
        filled: true,
        stroked: false,
        getFillColor: (c) => cellColor(c, ore, maxOre),
        pickable: true,
        updateTriggers: { getFillColor: [ore?.product, maxOre] },
      }),
    new PolygonLayer<LayoutBuilding>({
      id: "buildings",
      data: buildings,
      getPolygon: rect,
      filled: true,
      stroked: true,
      getFillColor: buildingColor,
      getLineColor: (b) => (b.id === selectedId ? [255, 255, 255, 255] : b.id === hoverId || ringed?.has(b.id) ? ringColor : [0, 0, 0, 90]),
      getLineWidth: (b) => (b.id === hoverId ? 6 : ringed?.has(b.id) ? (pulse ? PULSE_WIDTH : RING_WIDTH) : b.id === selectedId ? 3 : 1),
      lineWidthUnits: "pixels",
      transitions: { getLineWidth: 600 },
      pickable: true,
      autoHighlight: true,
      highlightColor: [255, 255, 255, 70],
      updateTriggers: {
        getFillColor: [buildingColor],
        getLineColor: [selectedId, hoverId, ringed, ringColor],
        getLineWidth: [selectedId, hoverId, ringed, pulse],
      },
    }),
    new PathLayer<LayoutTransport>({
      id: "transports",
      data: transports,
      // Pivots are tile corners; the belt runs through tile centers.
      getPath: (t) => t.pivots.map((p): [number, number] => [p[0] + 0.5, p[1] + 0.5]),
      getColor: (t) => (t.id === selectedId ? [255, 255, 255, 255] : transportColor(t)),
      getWidth: (t) => (t.id === selectedId ? 0.7 : 0.45),
      widthUnits: "common",
      widthMinPixels: 1,
      capRounded: true,
      jointRounded: true,
      pickable: true,
      autoHighlight: true,
      highlightColor: [255, 255, 255, 120],
      updateTriggers: { getColor: [transportColor, selectedId], getWidth: [selectedId] },
    }),
    terrain &&
      new PolygonLayer<MineTowerArea>({
        id: "towers",
        data: terrain.mineTowers,
        getPolygon: rect,
        filled: false,
        stroked: true,
        getLineColor: labelColor,
        getLineWidth: 2,
        lineWidthUnits: "pixels",
        pickable: true,
        updateTriggers: { getLineColor: [labelColor] },
      }),
    terrain &&
      markedCell &&
      new PolygonLayer<TerrainCell>({
        id: "marked-cell",
        data: [markedCell],
        getPolygon: cellRect,
        filled: false,
        stroked: true,
        getLineColor: labelColor,
        getLineWidth: 3,
        lineWidthUnits: "pixels",
        updateTriggers: { getLineColor: [labelColor] },
      }),
    // The icon on a neutral disc, so a full-colour game icon does not fight the status colour around it (figure and ground).
    new ScatterplotLayer<LayoutBuilding>({
      id: "icon-discs",
      data: withIcon,
      getPosition: iconPosition,
      getRadius: (b) => iconSize(b) * 0.62,
      radiusUnits: "common",
      radiusMaxPixels: ICON_MAX_PX * 0.62,
      getFillColor: (b) => (ringed && ringed.size > 0 && !ringed.has(b.id) ? [disc[0], disc[1], disc[2], 90] : disc),
      updateTriggers: { getPosition: [zoom], getFillColor: [disc, ringed] },
    }),
    new IconLayer<LayoutBuilding>({
      id: "icons",
      data: withIcon,
      getPosition: iconPosition,
      getIcon: (b) => {
        const url = iconOf!(b)!
        return { id: url, url, width: 128, height: 128 }
      },
      getSize: (b) => iconSize(b) * 0.9,
      sizeUnits: "common",
      sizeMaxPixels: ICON_MAX_PX * 0.9,
      getColor: (b) => [255, 255, 255, ringed && ringed.size > 0 && !ringed.has(b.id) ? 80 : 255],
      updateTriggers: { getPosition: [zoom], getColor: [ringed] },
    }),
    new TextLayer<LayoutBuilding>({
      id: "marks",
      data: withMark,
      getPosition: (b) => {
        const m = Math.min(markSize(b), 14 / 2 ** zoom)
        return [b.minX + m * 1.1, b.maxY + 1 - m * 1.1]
      },
      getText: (b) => markOf!(b)!,
      getSize: markSize,
      sizeUnits: "common",
      sizeMaxPixels: 14,
      getColor: [255, 255, 255, 255],
      background: true,
      getBackgroundColor: [0, 0, 0, 190],
      backgroundPadding: [3, 1],
      characterSet: "auto",
      fontFamily: "system-ui, sans-serif",
      fontWeight: 700,
      getTextAnchor: "middle",
      getAlignmentBaseline: "center",
      updateTriggers: { getPosition: [zoom] },
    }),
    new TextLayer<LayoutBuilding>({
      id: "labels",
      // Only names that fit at this zoom, the ringed buildings too: too small to read is noise, and the list beside the
      // map names them.
      data: withLabel,
      // Under the icon when it shows, else in the middle.
      getPosition: (b) => {
        const [x, y] = centre(b)
        return iconShown(b) ? [x, y - (b.maxY - b.minY + 1) * 0.24] : [x, y]
      },
      getText: (b) => b.title ?? b.name,
      getSize: labelSize,
      sizeUnits: "common",
      sizeMaxPixels: 16,
      // With buildings ringed, the others' names step back too, so the eye reads the ringed ones first.
      getColor: (b) => (ringed && ringed.size > 0 && !ringed.has(b.id) ? [labelColor[0], labelColor[1], labelColor[2], 70] : labelColor),
      characterSet: "auto",
      fontFamily: "system-ui, sans-serif",
      fontWeight: 600,
      getTextAnchor: "middle",
      getAlignmentBaseline: "center",
      updateTriggers: { getColor: [labelColor, ringed], getPosition: [zoom] },
    }),
  ]

  const pick = (info: PickingInfo): MapSelection | undefined =>
    info.object
      ? info.layer?.id === "transports"
        ? { type: "transport", item: info.object as LayoutTransport }
        : info.layer?.id === "buildings"
          ? { type: "building", item: info.object as LayoutBuilding }
          : undefined
      : undefined

  return (
    <div ref={box} className="relative size-full">
      <DeckGL
        views={VIEW}
        viewState={viewState}
        onViewStateChange={({ viewState: v }) => setViewState(v as OrthographicViewState)}
        layers={layers}
        onClick={(info) => onSelect(pick(info))}
        getCursor={({ isDragging, isHovering }) => (isDragging ? "grabbing" : isHovering ? "pointer" : "grab")}
        getTooltip={(info) => {
          const s = pick(info)
          if (s) return { text: tooltip(s), style: TIP_STYLE }
          if (!terrain || !info.object) return null
          if (info.layer?.id === "towers") {
            const t = info.object as MineTowerArea
            return { text: `${t.title ?? t.name} (${t.id})\nMining area x ${t.minX}..${t.maxX}, y ${t.minY}..${t.maxY}`, style: TIP_STYLE }
          }
          return info.layer?.id === "cells" ? { text: cellTooltip(terrain, info.object as TerrainCell), style: TIP_STYLE } : null
        }}
      />
      <CtrlZoomHint show={zoomHint} />
      <MapZoomButtons
        // A plain new view, no transition: an animated one left deck.gl showing the old zoom while the labels followed the
        // new one.
        onZoom={(factor) => setViewState((v) => ({ target: v.target, zoom: (typeof v.zoom === "number" ? v.zoom : 0) + Math.log2(factor) }))}
        onFit={onFit}
        fitLabel="Fit the whole base"
      />
    </div>
  )
}

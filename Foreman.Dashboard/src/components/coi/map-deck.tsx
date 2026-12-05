"use client"

import { useEffect, useMemo, useRef, useState } from "react"
import { OrthographicView, type OrthographicViewState, type PickingInfo } from "@deck.gl/core"
import { PathLayer, PolygonLayer, TextLayer } from "@deck.gl/layers"
import DeckGL from "@deck.gl/react"

import type { LayoutBuilding, LayoutTransport } from "@/lib/coi/types"

import { CtrlZoomHint, useCtrlZoom } from "./ctrl-zoom"

export type Rgba = [number, number, number, number]
export type MapSelection = { type: "building"; item: LayoutBuilding } | { type: "transport"; item: LayoutTransport }
/** Change `nonce` to move the camera to `x, y` (tiles) at `zoom`, or to fit everything when x/y are absent. */
export type MapFocus = { nonce: number; x?: number; y?: number; zoom?: number }

// x grows east and y grows north in the game, so the view keeps y pointing up.
const VIEW = new OrthographicView({ id: "map", flipY: false, controller: true })
const LABEL_ZOOM = 1.6 // labels only once a tile is about 3 pixels or more

const rect = (b: LayoutBuilding): [number, number][] => [
  [b.minX, b.minY],
  [b.maxX + 1, b.minY],
  [b.maxX + 1, b.maxY + 1],
  [b.minX, b.maxY + 1],
]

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
    } else if (extent && size) {
      const zoom = Math.log2(Math.min(size.w / Math.max(1, extent.x1 - extent.x0), size.h / Math.max(1, extent.y1 - extent.y0))) - 0.2
      setViewState({ target: [(extent.x0 + extent.x1) / 2, (extent.y0 + extent.y1) / 2, 0], zoom })
    }
  }

  const selectedId = selected?.item.id
  const zoom = typeof viewState.zoom === "number" ? viewState.zoom : 0

  const layers = [
    new PolygonLayer<LayoutBuilding>({
      id: "buildings",
      data: buildings,
      getPolygon: rect,
      filled: true,
      stroked: true,
      getFillColor: buildingColor,
      getLineColor: (b) => (b.id === selectedId ? [255, 255, 255, 255] : [0, 0, 0, 90]),
      getLineWidth: (b) => (b.id === selectedId ? 3 : 1),
      lineWidthUnits: "pixels",
      pickable: true,
      autoHighlight: true,
      highlightColor: [255, 255, 255, 70],
      updateTriggers: { getFillColor: [buildingColor], getLineColor: [selectedId], getLineWidth: [selectedId] },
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
    new TextLayer<LayoutBuilding>({
      id: "labels",
      data: buildings.filter((b) => b.kind === "machine" || b.kind === "storage"),
      visible: zoom >= LABEL_ZOOM,
      getPosition: (b) => [(b.minX + b.maxX + 1) / 2, (b.minY + b.maxY + 1) / 2],
      getText: (b) => b.title ?? b.name,
      // About 40% of the footprint's narrow side, so a label fits its building.
      getSize: (b) => Math.max(0.6, Math.min(b.maxX - b.minX + 1, b.maxY - b.minY + 1) * 0.28),
      sizeUnits: "common",
      sizeMaxPixels: 16,
      getColor: labelColor,
      characterSet: "auto",
      fontFamily: "system-ui, sans-serif",
      fontWeight: 600,
      getTextAnchor: "middle",
      getAlignmentBaseline: "center",
      updateTriggers: { getColor: [labelColor] },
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
          return s ? { text: tooltip(s), style: { fontSize: "12px", padding: "6px 8px", borderRadius: "6px" } } : null
        }}
      />
      <CtrlZoomHint show={zoomHint} />
    </div>
  )
}

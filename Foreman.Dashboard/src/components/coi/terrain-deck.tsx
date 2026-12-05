"use client"

import { useEffect, useMemo, useRef, useState } from "react"
import { OrthographicView, type OrthographicViewState, type PickingInfo } from "@deck.gl/core"
import { PolygonLayer } from "@deck.gl/layers"
import DeckGL from "@deck.gl/react"

import { fmt } from "@/lib/coi/derive"
import type { LayoutBuilding, MineTowerArea, Terrain, TerrainCell } from "@/lib/coi/types"

import { CtrlZoomHint, useCtrlZoom } from "./ctrl-zoom"
import { big, DEEP, DEPTH_SCALE_MAX, isLand, mix, NOT_ORE, ORE, oreIn, SHALLOW, type Ore, type Rgba } from "./terrain-shared"

const VIEW = new OrthographicView({ id: "terrain", flipY: false, controller: true })
const cellPolygon = (c: TerrainCell): [number, number][] => [
  [c.x0, c.y0],
  [c.x1 + 1, c.y0],
  [c.x1 + 1, c.y1 + 1],
  [c.x0, c.y1 + 1],
]

export function TerrainMap({ terrain, ore, buildings }: { terrain: Terrain; ore?: Ore; buildings: LayoutBuilding[] }) {
  const box = useRef<HTMLDivElement>(null)
  const zoomHint = useCtrlZoom(box)
  const [viewState, setViewState] = useState<OrthographicViewState>()
  const [size, setSize] = useState<{ w: number; h: number }>()
  useEffect(() => {
    const el = box.current
    if (!el) return
    const observer = new ResizeObserver(([entry]) => setSize({ w: entry.contentRect.width, h: entry.contentRect.height }))
    observer.observe(el)
    return () => observer.disconnect()
  }, [])
  // Fit the whole map once the canvas size is known; afterwards the user pans and zooms.
  if (!viewState && size && size.w > 0) {
    const zoom = Math.log2(Math.min(size.w / terrain.width, size.h / terrain.height)) - 0.05
    setViewState({ target: [terrain.width / 2, terrain.height / 2, 0], zoom })
  }

  const maxOre = useMemo(() => (ore ? Math.max(1, ...terrain.cells.map((c) => oreIn(c, ore))) : 1), [terrain, ore])
  const cellColor = (c: TerrainCell): Rgba => {
    if (ore) {
      const q = oreIn(c, ore)
      if (q > 0) return [...ORE, Math.round(60 + 195 * Math.sqrt(q / maxOre))]
    }
    if (isLand(c)) {
      const h = Math.max(0, Math.min(1, (c.heightAvg ?? 0) / 30))
      return mix([150, 150, 145, 255], [215, 215, 208, 255], h)
    }
    return mix(SHALLOW, DEEP, Math.min(1, (c.seaDepthAvg ?? 0) / DEPTH_SCALE_MAX))
  }

  const layers = [
    new PolygonLayer<TerrainCell>({
      id: "cells",
      data: terrain.cells,
      getPolygon: cellPolygon,
      filled: true,
      stroked: false,
      getFillColor: cellColor,
      pickable: true,
      autoHighlight: true,
      highlightColor: [255, 255, 255, 80],
      updateTriggers: { getFillColor: [ore?.product, maxOre] },
    }),
    new PolygonLayer<LayoutBuilding>({
      id: "buildings",
      data: buildings.filter((b) => b.kind === "machine" || b.kind === "storage"),
      getPolygon: (b) => [
        [b.minX, b.minY],
        [b.maxX + 1, b.minY],
        [b.maxX + 1, b.maxY + 1],
        [b.minX, b.maxY + 1],
      ],
      filled: true,
      stroked: false,
      getFillColor: [255, 255, 255, 230],
    }),
    new PolygonLayer<MineTowerArea>({
      id: "towers",
      data: terrain.mineTowers,
      getPolygon: (t) => [
        [t.minX, t.minY],
        [t.maxX + 1, t.minY],
        [t.maxX + 1, t.maxY + 1],
        [t.minX, t.maxY + 1],
      ],
      filled: false,
      stroked: true,
      getLineColor: [255, 255, 255, 255],
      getLineWidth: 2,
      lineWidthUnits: "pixels",
      pickable: true,
    }),
  ]

  const tooltip = ({ object, layer }: PickingInfo) => {
    if (!object || !layer) return null
    if (layer.id === "towers") {
      const t = object as MineTowerArea
      return { text: `${t.title ?? t.name} (${t.id})\nArea x ${t.minX}..${t.maxX}, y ${t.minY}..${t.maxY}` }
    }
    const c = object as TerrainCell
    const lines = [`x ${c.x0}..${c.x1}, y ${c.y0}..${c.y1}`]
    if (c.land > 0) lines.push(`Land ${fmt((100 * c.land) / (c.land + c.sea), 0)}%, height ~${fmt(c.heightAvg ?? 0, 1)}`)
    if (c.sea > 0) lines.push(`Sea ${fmt((100 * c.sea) / (c.land + c.sea), 0)}%, depth ~${fmt(c.seaDepthAvg ?? 0, 1)} (max ${fmt(c.seaDepthMax ?? 0, 1)})`)
    const found = terrain.materials
      .filter((m) => m.product && !NOT_ORE.has(m.product) && (c.quantity?.[String(m.index)] ?? 0) > 0)
      .map((m) => `${m.productName ?? m.name} ${big(c.quantity?.[String(m.index)] ?? 0)}`)
    lines.push(found.length > 0 ? found.join(", ") : "No ore")
    return { text: lines.join("\n") }
  }

  return (
    <div ref={box} className="relative h-[560px] w-full overflow-hidden rounded-md border bg-muted">
      {viewState && (
        <DeckGL
          views={VIEW}
          viewState={viewState}
          onViewStateChange={({ viewState: v }) => setViewState(v as OrthographicViewState)}
          layers={layers}
          getTooltip={tooltip}
        />
      )}
      <CtrlZoomHint show={zoomHint} />
    </div>
  )
}

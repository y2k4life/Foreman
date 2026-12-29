"use client"

import { useMemo, useSyncExternalStore } from "react"

import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { fmt } from "@/lib/coi/derive"
import type { LayoutBuilding, Terrain, TerrainCell } from "@/lib/coi/types"

import { big, DEEP, DEPTH_SCALE_MAX, DEPTH_VIEW, ORE, ORE_ALPHA, oreIn, SHALLOW, type Ore, type Rgba } from "./terrain-shared"

/** The terrain layer under the map: off, land and sea depth, or one ore's product id. */
export const TERRAIN_OFF = "off"

// Kept in this browser like the menu, so the map opens the way it was left. Off by default: the terrain is the
// heaviest read, and the map without it loads what it always did.
const TERRAIN_KEY = "foreman.map-terrain.v1"
const TERRAIN_EVENT = "foreman-map-terrain"

function subscribe(onChange: () => void) {
  window.addEventListener("storage", onChange)
  window.addEventListener(TERRAIN_EVENT, onChange)
  return () => {
    window.removeEventListener("storage", onChange)
    window.removeEventListener(TERRAIN_EVENT, onChange)
  }
}

function readTerrain(): string {
  try {
    return window.localStorage.getItem(TERRAIN_KEY) ?? TERRAIN_OFF
  } catch {
    return TERRAIN_OFF
  }
}

export function writeTerrain(view: string) {
  try {
    window.localStorage.setItem(TERRAIN_KEY, view)
  } catch {
    // Storage blocked: the choice lasts until the page reloads.
  }
  window.dispatchEvent(new Event(TERRAIN_EVENT))
}

/** The remembered terrain choice and its setter. */
export function useTerrainChoice(): [string, (view: string) => void] {
  return [useSyncExternalStore(subscribe, readTerrain, () => TERRAIN_OFF), writeTerrain]
}

/** Off, land and sea depth, then each ore once the terrain has been read (it is not read while off). */
export function TerrainSelect({ value, ores, loaded, onChange }: { value: string; ores: Ore[]; loaded: boolean; onChange: (view: string) => void }) {
  // A remembered ore keeps its place in the list while the terrain is still being read.
  const pending = !loaded && value !== TERRAIN_OFF && value !== DEPTH_VIEW
  return (
    <Select value={value} onValueChange={onChange}>
      <SelectTrigger size="sm" className="w-48" aria-label="Terrain under the map">
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        <SelectItem value={TERRAIN_OFF}>Terrain off</SelectItem>
        <SelectItem value={DEPTH_VIEW}>Land and sea depth</SelectItem>
        {ores.map((o) => (
          <SelectItem key={o.product} value={o.product}>
            {o.name}
          </SelectItem>
        ))}
        {pending && <SelectItem value={value}>Reading the terrain…</SelectItem>}
        {!loaded && !pending && (
          <SelectItem value="ores" disabled>
            Ores: pick Land and sea depth first
          </SelectItem>
        )}
      </SelectContent>
    </Select>
  )
}

const ramp = (from: Rgba, to: Rgba) => `linear-gradient(to right, rgba(${from.join(",")}), rgba(${to.join(",")}))`

/** The terrain's colours, under the buildings' legend. */
export function TerrainLegend({ ore }: { ore?: Ore }) {
  return (
    <div className="flex flex-col gap-2 rounded-lg border p-3 text-sm">
      <span className="font-medium">Terrain</span>
      <span className="flex items-center gap-2">
        <span className="size-3.5 shrink-0 rounded-sm border bg-[rgb(180,180,175)]" aria-hidden />
        Land, lighter is higher
      </span>
      <span className="flex flex-col gap-1">
        Sea depth
        <span className="flex items-center gap-2 text-xs text-muted-foreground">
          0
          <span className="h-2.5 w-28 rounded-sm" style={{ background: ramp(SHALLOW, DEEP) }} aria-hidden />
          {DEPTH_SCALE_MAX}+ tiles
        </span>
      </span>
      {ore && (
        <span className="flex flex-col gap-1">
          {ore.name}
          <span className="flex items-center gap-2 text-xs text-muted-foreground">
            little
            <span className="h-2.5 w-28 rounded-sm" style={{ background: ramp([...ORE, ORE_ALPHA.least], [...ORE, ORE_ALPHA.most]) }} aria-hidden />
            most
          </span>
        </span>
      )}
      <span className="flex items-center gap-2">
        <span className="size-3.5 shrink-0 rounded-sm border-2 border-foreground" aria-hidden />
        Mine tower areas
      </span>
    </div>
  )
}

/** Each ore on the map and how much of it there is. */
export function OreTotals({ terrain, ores }: { terrain: Terrain; ores: Ore[] }) {
  if (ores.length === 0) return null
  return (
    <Card>
      <CardHeader>
        <CardTitle>Ore on the map</CardTitle>
        <CardDescription>
          Product units a mine would get within {terrain.depth} tiles of the surface. Pick one in the Terrain list to see where it is.
        </CardDescription>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Ore</TableHead>
              <TableHead className="text-right">Quantity</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {ores.map((o) => (
              <TableRow key={o.product}>
                <TableCell className="font-medium">{o.name}</TableCell>
                <TableCell className="text-right tabular-nums">{big(o.total)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

/** The richest cells for one ore, with their distance from the middle of the base; a row centres the map on it. */
export function OreCells({
  terrain,
  ore,
  buildings,
  onShow,
}: {
  terrain: Terrain
  ore: Ore
  buildings: LayoutBuilding[]
  onShow: (cell: TerrainCell) => void
}) {
  const center = useMemo(() => {
    const own = buildings.filter((b) => b.kind === "machine" || b.kind === "storage")
    if (own.length === 0) return undefined
    return {
      x: own.reduce((s, b) => s + (b.minX + b.maxX) / 2, 0) / own.length,
      y: own.reduce((s, b) => s + (b.minY + b.maxY) / 2, 0) / own.length,
    }
  }, [buildings])
  const rows = useMemo(
    () =>
      terrain.cells
        .map((c) => ({ c, q: oreIn(c, ore) }))
        .filter((r) => r.q > 0)
        .sort((a, b) => b.q - a.q)
        .slice(0, 15),
    [terrain, ore],
  )
  return (
    <Card>
      <CardHeader>
        <CardTitle>Richest {ore.name.toLowerCase()} cells</CardTitle>
        <CardDescription>
          Top {rows.length} of {terrain.cell}×{terrain.cell}-tile cells, {big(ore.total)} in all. Distance is from the middle of your base. Click an area to see
          it on the map.
        </CardDescription>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Area (x, y)</TableHead>
              <TableHead className="text-right">Quantity</TableHead>
              <TableHead className="text-right">Land</TableHead>
              <TableHead className="text-right">Distance</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {rows.map(({ c, q }) => (
              <TableRow key={`${c.cx}-${c.cy}`}>
                <TableCell className="font-medium tabular-nums">
                  <button type="button" className="text-left underline-offset-2 hover:underline" onClick={() => onShow(c)}>
                    {c.x0}..{c.x1}, {c.y0}..{c.y1}
                  </button>
                </TableCell>
                <TableCell className="text-right tabular-nums">{big(q)}</TableCell>
                <TableCell className="text-right tabular-nums">{fmt((100 * c.land) / Math.max(1, c.land + c.sea), 0)}%</TableCell>
                <TableCell className="text-right tabular-nums">
                  {center ? `${fmt(Math.hypot((c.x0 + c.x1) / 2 - center.x, (c.y0 + c.y1) / 2 - center.y), 0)} tiles` : "–"}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

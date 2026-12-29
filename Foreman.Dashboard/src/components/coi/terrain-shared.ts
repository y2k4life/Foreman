import { fmt } from "@/lib/coi/derive"
import type { Terrain, TerrainCell } from "@/lib/coi/types"

export type Rgba = [number, number, number, number]

/** Products that are fill or dirt, not ore. */
export const NOT_ORE = new Set(["Product_Rock", "Product_Dirt", "Product_Sand", "Product_Gravel", "Product_Slag", "Product_SlagCrushed"])
export const DEPTH_VIEW = "depth"

// Sequential ramps: sea depth in one blue hue (light = shallow), ore amount in one fuchsia hue. Fuchsia because the map's
// buildings use every other warm hue for their status (orange is Starved): the ground must never read as a problem.
// The ore stays at most about two-thirds opaque, so the buildings always stand in front of it.
export const SHALLOW: Rgba = [198, 222, 247, 255]
export const DEEP: Rgba = [12, 52, 110, 255]
export const ORE: [number, number, number] = [217, 70, 239]
export const ORE_ALPHA = { least: 45, most: 165 }
export const DEPTH_SCALE_MAX = 20

export const mix = (a: Rgba, b: Rgba, t: number): Rgba => [0, 1, 2, 3].map((i) => Math.round(a[i] + (b[i] - a[i]) * t)) as Rgba
export const isLand = (c: TerrainCell) => c.land >= c.sea

/** An ore product and the material indexes that give it. */
export type Ore = { product: string; name: string; indexes: string[]; total: number }

export function oresOf(terrain: Terrain): Ore[] {
  const byProduct = new Map<string, Ore>()
  for (const m of terrain.materials) {
    if (!m.product || NOT_ORE.has(m.product)) continue
    const ore = byProduct.get(m.product) ?? { product: m.product, name: m.productName ?? m.name, indexes: [], total: 0 }
    ore.indexes.push(String(m.index))
    byProduct.set(m.product, ore)
  }
  for (const c of terrain.cells) {
    for (const ore of byProduct.values()) ore.total += ore.indexes.reduce((s, i) => s + (c.quantity?.[i] ?? 0), 0)
  }
  return [...byProduct.values()].filter((o) => o.total > 0).sort((a, b) => b.total - a.total)
}

export const oreIn = (c: TerrainCell, ore: Ore) => ore.indexes.reduce((s, i) => s + (c.quantity?.[i] ?? 0), 0)
export const big = (v: number) => (v >= 1e6 ? `${fmt(v / 1e6, 1)}M` : v >= 1e4 ? `${fmt(v / 1e3, 0)}k` : fmt(v, 0))

/** A cell's colour: the ore's amount where it has some (with an ore picked), else land by height or sea by depth. */
export function cellColor(c: TerrainCell, ore: Ore | undefined, maxOre: number): Rgba {
  if (ore) {
    const q = oreIn(c, ore)
    if (q > 0) return [...ORE, Math.round(ORE_ALPHA.least + (ORE_ALPHA.most - ORE_ALPHA.least) * Math.sqrt(q / maxOre))]
  }
  if (isLand(c)) {
    const h = Math.max(0, Math.min(1, (c.heightAvg ?? 0) / 30))
    return mix([150, 150, 145, 255], [215, 215, 208, 255], h)
  }
  return mix(SHALLOW, DEEP, Math.min(1, (c.seaDepthAvg ?? 0) / DEPTH_SCALE_MAX))
}

/** The most of one ore in any cell, for scaling the ramp (1 without an ore). */
export const maxOreOf = (terrain: Terrain, ore: Ore | undefined) => (ore ? Math.max(1, ...terrain.cells.map((c) => oreIn(c, ore))) : 1)

/** What the pointer shows over a cell: where it is, land or sea, and the ore in it. */
export function cellTooltip(terrain: Terrain, c: TerrainCell): string {
  const lines = [`x ${c.x0}..${c.x1}, y ${c.y0}..${c.y1}`]
  if (c.land > 0) lines.push(`Land ${fmt((100 * c.land) / (c.land + c.sea), 0)}%, height ~${fmt(c.heightAvg ?? 0, 1)}`)
  if (c.sea > 0) lines.push(`Sea ${fmt((100 * c.sea) / (c.land + c.sea), 0)}%, depth ~${fmt(c.seaDepthAvg ?? 0, 1)} (max ${fmt(c.seaDepthMax ?? 0, 1)})`)
  const found = terrain.materials
    .filter((m) => m.product && !NOT_ORE.has(m.product) && (c.quantity?.[String(m.index)] ?? 0) > 0)
    .map((m) => `${m.productName ?? m.name} ${big(c.quantity?.[String(m.index)] ?? 0)}`)
  lines.push(found.length > 0 ? found.join(", ") : "No ore")
  return lines.join("\n")
}

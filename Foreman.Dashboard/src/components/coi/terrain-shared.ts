import { fmt } from "@/lib/coi/derive"
import type { Terrain, TerrainCell } from "@/lib/coi/types"

export type Rgba = [number, number, number, number]

/** Products that are fill or dirt, not ore. */
export const NOT_ORE = new Set(["Product_Rock", "Product_Dirt", "Product_Sand", "Product_Gravel", "Product_Slag", "Product_SlagCrushed"])
export const DEPTH_VIEW = "depth"

// Sequential ramps: sea depth in one blue hue (light = shallow), ore amount in one orange hue (the --chart-2 hue).
export const SHALLOW: Rgba = [198, 222, 247, 255]
export const DEEP: Rgba = [12, 52, 110, 255]
export const ORE: [number, number, number] = [244, 114, 48]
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

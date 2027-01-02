import type { StorageStatus, StorageView } from "./derive"
import { storageInfo, type StorageInfo } from "./storage-info.ts"

/** Storages holding the same product, one row on the Storages page as a machine group is on Machines. */
export type StorageGroup = {
  /** Undefined for the storages with nothing assigned. */
  product?: string
  storages: StorageView[]
  quantity: number
  capacity: number
  /** Total stored / total room, in %. */
  fill: number
  /** How many storages are in each state, so one empty among full ones still shows. */
  counts: Record<StorageStatus, number>
  /** The kind the storages are (Loose, Unit, Fluid), or Other when they differ. */
  kind: StorageInfo["kind"]
  /** How many of each tier, lowest first: [[1, 5], [2, 2]] is 5 × I and 2 × II. */
  tiers: [tier: number, count: number][]
  /** Their belts' and pipes' intake together, a minute. */
  portLimitPerMinute: number
}

/** Trouble first inside a group, as on the machine panel: empty, full, low, then the rest by id. */
export const STORAGE_ORDER: Record<StorageStatus, number> = { empty: 0, full: 1, low: 2, ok: 3 }

/** Groups storages by the product they hold; the storages in each are ordered trouble first. */
export function storageGroupsOf(storages: readonly StorageView[]): StorageGroup[] {
  const byProduct = new Map<string, StorageView[]>()
  for (const s of storages) {
    const key = s.node.product ?? ""
    byProduct.set(key, [...(byProduct.get(key) ?? []), s])
  }
  return [...byProduct].map(([key, list]) => {
    const sorted = [...list].sort((a, b) => STORAGE_ORDER[a.status] - STORAGE_ORDER[b.status] || a.node.id - b.node.id)
    const quantity = sorted.reduce((sum, s) => sum + (s.node.quantity ?? 0), 0)
    const capacity = sorted.reduce((sum, s) => sum + (s.node.capacity ?? 0), 0)
    const counts: Record<StorageStatus, number> = { empty: 0, full: 0, low: 0, ok: 0 }
    for (const s of sorted) counts[s.status]++
    const infos = sorted.map((s) => storageInfo(s.node.building))
    const kinds = new Set(infos.map((i) => i.kind))
    const tiers = new Map<number, number>()
    for (const i of infos) tiers.set(i.tier, (tiers.get(i.tier) ?? 0) + 1)
    return {
      product: key || undefined,
      storages: sorted,
      quantity,
      capacity,
      fill: capacity > 0 ? (100 * quantity) / capacity : 0,
      counts,
      kind: kinds.size === 1 ? infos[0].kind : "Other",
      tiers: [...tiers].sort((a, b) => a[0] - b[0]),
      portLimitPerMinute: infos.reduce((sum, i) => sum + (i.portLimitPerMinute ?? 0), 0),
    }
  })
}

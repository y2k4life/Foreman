/**
 * The side panel's trail: what the player opened, in order, last shown. Any machine, product or storage can open
 * from another, so the trail must stay short and never grow around a loop.
 */
export type PanelItem =
  // A page may pass the numbers it already shows, for the moment before the stats arrive.
  | { kind: "product"; id: string; name: string; stored?: number; made?: number; used?: number }
  | { kind: "machine"; building: string; recipes: string[]; name: string }
  | { kind: "storage"; id: number; name: string }
  // The storages holding one product (none: those with nothing assigned), as the Storages page groups them.
  | { kind: "storages"; product?: string; name: string }

/** The same thing whatever path led to it: a machine group is its building and recipes, in any order. */
export const panelKey = (item: PanelItem) =>
  item.kind === "product"
    ? `product:${item.id}`
    : item.kind === "storage"
      ? `storage:${item.id}`
      : item.kind === "storages"
        ? `storages:${item.product ?? ""}`
        : `machine:${item.building}|${[...item.recipes].sort().join(",")}`

/** Going to `item`: back to it when it is already in the trail (a loop), else one step further. */
export function trailAfter<T extends PanelItem>(trail: readonly T[], item: T): T[] {
  const at = trail.findIndex((t) => panelKey(t) === panelKey(item))
  return at >= 0 ? trail.slice(0, at + 1) : [...trail, item]
}

/** The crumbs to draw: all of a short trail; a long one keeps its first and its last three, with a gap between. */
export function crumbsOf<T>(trail: readonly T[], keep = 4): ({ item: T; index: number } | "gap")[] {
  const all = trail.map((item, index) => ({ item, index }))
  return all.length <= keep ? all : [all[0], "gap", ...all.slice(all.length - (keep - 1))]
}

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

/** The URL parameter that holds the open panel, on any page: `?panel=storage:806`. */
export const PANEL_PARAM = "panel"

/**
 * The thing a `?panel=` key names, the same key the trail uses; undefined for a key that names nothing. Only the key
 * travels in a URL, so the name comes from `nameOf` (a product or building id to its name) until the panel reads it.
 */
export function itemOfParam(key: string | null | undefined, nameOf: (id: string) => string): PanelItem | undefined {
  if (!key) return undefined
  const at = key.indexOf(":")
  if (at < 0) return undefined
  const kind = key.slice(0, at)
  const rest = key.slice(at + 1)
  if (kind === "product" && rest) return { kind: "product", id: rest, name: nameOf(rest) }
  if (kind === "storage" && /^\d+$/.test(rest)) return { kind: "storage", id: Number(rest), name: "Storage" }
  if (kind === "storages") return { kind: "storages", product: rest || undefined, name: rest ? nameOf(rest) : "Nothing assigned" }
  if (kind === "machine") {
    const [building, recipes = ""] = rest.split("|")
    if (!building) return undefined
    return { kind: "machine", building, recipes: recipes ? recipes.split(",") : [], name: nameOf(building) }
  }
  return undefined
}

/**
 * The trail once the URL names `key`: nothing when no panel is asked for, back to it when it is already in the trail
 * (the browser's Back, or a crumb), else one step further (a link, or Forward).
 */
export function trailForParam<T extends PanelItem>(trail: readonly T[], key: string | null | undefined, itemOf: (key: string) => T | undefined): T[] {
  if (!key) return []
  const at = trail.findIndex((t) => panelKey(t) === key)
  if (at >= 0) return trail.slice(0, at + 1)
  const item = itemOf(key)
  return item ? trailAfter(trail, item) : []
}

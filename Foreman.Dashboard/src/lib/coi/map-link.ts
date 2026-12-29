import type { Vitals, VitalsDemand, VitalsEntity, VitalsLevel, VitalsProvider, VitalsSupply } from "./types"

/**
 * Show on map. Two ways into the map besides the menu:
 * - Vitals mode, from a card: `/map?ids=811&vital=MAINTENANCE&product=Product_MechanicalParts` (or `&building=` for a
 *   provider card). The ids are what the card showed at the click; the card's words are read live from `/vitals`.
 *   `step` names the chain step being lit, when it is not the card's own buildings.
 * - By id: `/map?select=811`, the normal map centred on that building and selected.
 * - A group, from a machine panel: `/map?ids=811,812&label=Assembly III`, the buildings lit in their own colours with
 *   a short banner, without the Vitals card.
 */
export type VitalsMapLink = { ids: number[]; vital: string; product?: string; building?: string; step?: string }

export function vitalsMapHref({ ids, vital, product, building, step }: VitalsMapLink): string {
  const q = new URLSearchParams({ ids: ids.join(","), vital })
  if (product) q.set("product", product)
  if (building) q.set("building", building)
  if (step) q.set("step", step)
  return `/map?${q.toString()}`
}

export const selectMapHref = (id: number) => `/map?select=${id}`

/** One building is centred and selected; several are lit as a group. */
export const groupMapHref = (ids: number[], label: string) =>
  ids.length === 1 ? selectMapHref(ids[0]) : `/map?${new URLSearchParams({ ids: ids.join(","), label }).toString()}`

export type MapMode =
  | { kind: "plain" }
  | { kind: "select"; id: number }
  | ({ kind: "vitals" } & VitalsMapLink)
  | { kind: "group"; ids: number[]; label: string }

export function mapModeOf(params: URLSearchParams): MapMode {
  const select = Number(params.get("select"))
  if (params.get("select") && Number.isFinite(select)) return { kind: "select", id: select }
  const ids = (params.get("ids") ?? "")
    .split(",")
    .map(Number)
    .filter((n) => Number.isFinite(n) && n > 0)
  const vital = params.get("vital")
  const label = params.get("label")
  if (ids.length > 0 && !vital && label) return { kind: "group", ids, label }
  if (ids.length === 0 || !vital) return { kind: "plain" }
  return {
    kind: "vitals",
    ids,
    vital,
    product: params.get("product") ?? undefined,
    building: params.get("building") ?? undefined,
    step: params.get("step") ?? undefined,
  }
}

/** One step of the chain shown on the map, source first; `entities` empty when nothing on the map stands for it. */
export type MapChainStep = { id: string; name: string; entities: VitalsEntity[]; cause: boolean }

/** What the card said, found again in today's `/vitals`: undefined once the card is gone (fixed, or the save changed). */
export type VitalsMapContext = {
  area: string
  level: VitalsLevel
  /** "Mechanical Parts" or "Diesel generator": what the card is about. */
  subject: string
  cause?: string
  /** Every building the card knows a state for, by id. */
  states: Map<number, string>
  chain: MapChainStep[]
}

export function findVitalsContext(vitals: Vitals | undefined, link: VitalsMapLink): VitalsMapContext | undefined {
  for (const demand of vitals?.demands ?? []) {
    if (demand.area !== link.vital) continue
    for (const provider of demand.providers) {
      if (link.product) {
        const supply = provider.supplies.find((s) => s.product === link.product)
        if (supply) return supplyContext(demand, provider, supply)
      } else if (provider.building === link.building) {
        return providerContext(demand, provider)
      }
    }
  }
  return undefined
}

function supplyContext(demand: VitalsDemand, provider: VitalsProvider, supply: VitalsSupply): VitalsMapContext {
  const fix = supply.fix?.entities ?? []
  const chain: MapChainStep[] = (supply.from ?? []).map((step) => ({
    id: step.id,
    name: step.name,
    entities: step.entities ?? [],
    cause: step.id === supply.fix?.building,
  }))
  // The fix's buildings are the cause; when no step stands for them, they are a step of their own before the supply.
  if (fix.length > 0 && !chain.some((s) => s.cause)) {
    chain.push({ id: supply.fix!.building, name: supply.fix!.buildingName, entities: fix, cause: true })
  }
  chain.push({ id: supply.product, name: supply.name, entities: [], cause: false })
  chain.push({ id: provider.building, name: provider.name, entities: provider.entities ?? [], cause: false })
  return {
    area: demand.area,
    level: supply.level,
    subject: supply.name,
    cause: supply.cause,
    states: statesOf([fix, ...chain.map((s) => s.entities)]),
    chain,
  }
}

function providerContext(demand: VitalsDemand, provider: VitalsProvider): VitalsMapContext {
  const fix = provider.fix?.entities ?? []
  return {
    area: demand.area,
    level: provider.level,
    subject: provider.name,
    cause: provider.cause,
    states: statesOf([fix, provider.entities ?? []]),
    chain: [{ id: provider.building, name: provider.name, entities: provider.entities ?? fix, cause: true }],
  }
}

/** The card's own words win: a fix's "Starved on Steel" over a chain step's plainer state for the same building. */
function statesOf(lists: VitalsEntity[][]): Map<number, string> {
  const states = new Map<number, string>()
  for (const list of lists) for (const e of list) if (!states.has(e.id)) states.set(e.id, e.state)
  return states
}

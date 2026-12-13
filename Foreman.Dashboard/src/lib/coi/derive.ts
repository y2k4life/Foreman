// Pure views over the raw API data. Every page reads through these, so a rule (what "full" or "starved" means)
// lives in exactly one place. Thresholds match the Foreman.Advisor's check_base.
import type {
  CargoShip,
  Farm,
  Flow,
  MachineGroup,
  Maintenance,
  MaintenanceKind,
  Network,
  NetworkNode,
  Period,
  ProductStats,
  Productivity,
  Ships,
  WellReserve,
  Wells,
  WorldMine,
} from "./types"
import { PERIODS } from "./types"
import { soonestEmpty, type Trend } from "./trend"

export const STARVED = 20 // % of time missing input
export const BACKED_UP = 20 // % of time with output full
export const CANNOT_WORK = 10 // % of time without power, workers or maintenance
export const FULL = 95 // % fill
export const LOW = 15 // % fill

// ---------------------------------------------------------------- names

/** "Product_ConstructionParts2" -> "Construction Parts 2" when the catalog has no name for it. */
export function readableId(id: string): string {
  return id.replace(/^Product_(Virtual_)?/, "").replace(/(?<=[a-z0-9])(?=[A-Z])|(?<=[a-z])(?=[0-9])/g, " ")
}

export type Names = (id: string | undefined) => string
export function namesFrom(catalog: { id: string; name: string }[] | undefined): Names {
  const map = new Map(catalog?.map((p) => [p.id, p.name]))
  return (id) => (id ? (map.get(id) ?? readableId(id)) : "Empty")
}

/** The name the player gave the building in game, else its type. */
export const nodeName = (n: Pick<NetworkNode, "title" | "name">) => n.title ?? n.name

// ---------------------------------------------------------------- network

export type Graph = {
  byId: Map<number, NetworkNode>
  downstream: (n: NetworkNode) => NetworkNode[]
  upstream: (n: NetworkNode) => NetworkNode[]
}

export function graphOf(network: Network): Graph {
  const byId = new Map(network.nodes.map((n) => [n.id, n]))
  const resolve = (ids: number[]) => [...new Set(ids)].map((id) => byId.get(id)).filter((n): n is NetworkNode => !!n)
  return {
    byId,
    downstream: (n) => resolve(n.ports.flatMap((p) => p.to.map((t) => t.id))),
    upstream: (n) => resolve(n.ports.flatMap((p) => p.from.map((t) => t.id))),
  }
}

export type StorageStatus = "full" | "empty" | "low" | "ok"
export type StorageView = {
  node: NetworkNode
  fill: number
  status: StorageStatus
  fedBy: NetworkNode[]
  feeds: NetworkNode[]
  /** No belt or pipe at all: only trucks reach it. */
  trucksOnly: boolean
}

export function storagesOf(network: Network, graph: Graph = graphOf(network)): StorageView[] {
  return network.nodes
    .filter((n) => n.kind === "storage")
    .map((node) => {
      const capacity = node.capacity ?? 0
      const fill = capacity > 0 ? (100 * (node.quantity ?? 0)) / capacity : 0
      const status: StorageStatus = fill >= FULL ? "full" : (node.quantity ?? 0) === 0 ? "empty" : fill < LOW ? "low" : "ok"
      const fedBy = graph.upstream(node)
      const feeds = graph.downstream(node)
      return { node, fill, status, fedBy, feeds, trucksOnly: fedBy.length === 0 && feeds.length === 0 }
    })
}

// ---------------------------------------------------------------- machines

/** Buildings that exist to get rid of surplus (flares, smoke stacks, ocean dumps). They wait for input by design. */
export const isDisposal = (building: string) => /^(Flare|SmokeStack|WasteDump)/.test(building)

export type Flag = "cannotWork" | "starved" | "backedUp"
export type GroupView = MachineGroup & { key: string; active: number; time?: Productivity; flags: Flag[]; disposal: boolean }

export function groupsOf(buildings: { machines: MachineGroup[] }, span: "lastMonth" | "lastYear" = "lastMonth"): GroupView[] {
  return buildings.machines.map((g) => {
    const time = g[span]
    const flags: Flag[] = []
    const disposal = isDisposal(g.building)
    if (time && g.paused < g.count) {
      if (time.cannotWork >= CANNOT_WORK) flags.push("cannotWork")
      if (time.missingInput >= STARVED && !disposal) flags.push("starved")
      if (time.fullOutput >= BACKED_UP) flags.push("backedUp")
    }
    return { ...g, key: `${g.building}|${g.recipes.join(",")}`, active: g.count - g.paused, time, flags, disposal }
  })
}

/** Share of machine time per state across running production machines (not disposal), weighted by machine count. */
export function totalTime(groups: GroupView[]): Productivity & { machines: number } {
  const sum = { working: 0, missingInput: 0, fullOutput: 0, cannotWork: 0, machines: 0 }
  for (const g of groups) {
    if (!g.time || g.active === 0 || g.disposal) continue
    sum.working += g.time.working * g.active
    sum.missingInput += g.time.missingInput * g.active
    sum.fullOutput += g.time.fullOutput * g.active
    sum.cannotWork += g.time.cannotWork * g.active
    sum.machines += g.active
  }
  const n = sum.machines || 1
  return {
    working: sum.working / n,
    missingInput: sum.missingInput / n,
    fullOutput: sum.fullOutput / n,
    cannotWork: sum.cannotWork / n,
    machines: sum.machines,
  }
}

/** The machines of one group in the network (same building and recipes). */
export function machinesOfGroup(network: Network, g: Pick<MachineGroup, "building" | "recipes">): NetworkNode[] {
  const key = [...g.recipes].sort().join(",")
  return network.nodes.filter((n) => n.kind === "machine" && n.building === g.building && [...(n.recipes ?? [])].sort().join(",") === key)
}

// ---------------------------------------------------------------- products

/** Game months in a period, to turn period totals into per-month rates (1 game month = 1 minute at 1x). */
export function monthsIn(period: Period, date: string | undefined): number | null {
  const [, month = 1, day = 1] = (date ?? "").split("-").map(Number)
  switch (period) {
    case "thisMonth": return Math.max(day / 30, 1 / 30)
    case "lastMonth": return 1
    case "thisYear": return Math.max(month - 1 + day / 30, 1 / 30)
    case "lastYear": return 12
    case "lifetime": return null
  }
}

/** Each product's storages added up: what the storage buildings hold against what they can hold. */
export type StorageTotal = { quantity: number; capacity: number; storages: number; /** Storages at FULL or above. */ full: number }
export function storageTotals(storages: StorageView[]): Map<string, StorageTotal> {
  const totals = new Map<string, StorageTotal>()
  for (const { node, fill } of storages) {
    if (!node.product) continue
    const t = totals.get(node.product) ?? { quantity: 0, capacity: 0, storages: 0, full: 0 }
    t.quantity += node.quantity ?? 0
    t.capacity += node.capacity ?? 0
    t.storages += 1
    if (fill >= FULL) t.full += 1
    totals.set(node.product, t)
  }
  return totals
}

/**
 * Real minutes left (game months ÷ the speed): yellow under 60, red under 30 by default, the same rule as the Vitals
 * rows. The save's own minutes (the mod settings) come with /vitals: `useRunOutMinutes`.
 */
export const DEFAULT_YELLOW_MINUTES = 60
export const DEFAULT_RED_MINUTES = 30
/** A run-out further away than this many real minutes (10 hours) holds: no countdown, as on Vitals. */
export const HOLDS_MINUTES = 600

/**
 * How a product's balance reads once last month is checked against the year (same rules as check_base):
 * - runningOut: short last month and over the year (a real trend; imports and empty stock count too)
 * - delivery: short, but one of its storages is full, so its makers wait on full output: move it, don't build more
 * - drift: short in both, but the stock lasts HOLDS_MINUTES (real) or more
 * - uneven: short in only one of the two: ship loads, harvests and mining come in batches
 */
export type ProductTrend = "runningOut" | "delivery" | "drift" | "uneven"

export type ProductRow = {
  id: string
  name: string
  /** Everything the game counts as stored, including buffers inside machines. */
  stored: number
  /** Only the storage buildings assigned to this product, from the network. */
  inStorage?: StorageTotal
  made: number
  used: number
  net: number
  /** Net per month last month and over the year, whatever period is shown. */
  monthNet: number
  yearNet: number
  /** Comes in by cargo ship (over the year). */
  imported: boolean
  trend: ProductTrend | null
  /** Real minutes until empty at the year's rate and the speed; only for a real, non-imported shortfall (trend runningOut). */
  minutesLeft: number | null
}

/** The year to compare last month with: last year, or this year so far while the game is in its first year. */
function comparisonYear(stats: ProductStats): { index: number; months: number } {
  const lastYear = PERIODS.indexOf("lastYear")
  const hasLastYear = Object.values(stats.products).some((s) => ((s.consumed as Flow | undefined)?.[lastYear] ?? 0) > 0)
  return hasLastYear
    ? { index: lastYear, months: 12 }
    : { index: PERIODS.indexOf("thisYear"), months: monthsIn("thisYear", stats.date) ?? 12 }
}

/** `speed`: game months per real minute (the measured speed from /vitals), to turn the stock's months into real minutes. */
export function productRows(stats: ProductStats, names: Names, period: Period = "lastMonth", totals?: Map<string, StorageTotal>, speed = 1): ProductRow[] {
  const index = PERIODS.indexOf(period)
  const months = monthsIn(period, stats.date) ?? 1
  const lastMonth = PERIODS.indexOf("lastMonth")
  const year = comparisonYear(stats)
  const at = (s: ProductStats["products"][string], series: string, i: number) => (s[series] as Flow | undefined)?.[i] ?? 0
  return Object.entries(stats.products)
    .map(([id, s]) => {
      const made = at(s, "produced", index) / months
      const used = at(s, "consumed", index) / months
      const stored = s.stored ?? 0
      const monthNet = at(s, "produced", lastMonth) - at(s, "consumed", lastMonth)
      const yearNet = (at(s, "produced", year.index) - at(s, "consumed", year.index)) / year.months
      const imported = at(s, "producedByImport", year.index) / year.months > 0.01
      const inStorage = totals?.get(id)
      const monthShort = monthNet < -0.01
      const yearShort = yearNet < -0.01
      // Real minutes the stock lasts at a net per game month.
      const lasts = (net: number) => (net < 0 ? stored / -net / speed : Infinity)
      let trend: ProductTrend | null = null
      if (monthShort && yearShort) {
        trend = stored <= 0 || imported ? "runningOut"
          : (inStorage?.full ?? 0) > 0 ? "delivery"
          : lasts(yearNet) >= HOLDS_MINUTES ? "drift"
          : "runningOut"
      } else if (monthShort !== yearShort && stored > 0 && !(inStorage?.full) && lasts(monthShort ? monthNet : yearNet) < HOLDS_MINUTES) {
        trend = "uneven"
      }
      return {
        id,
        name: names(id),
        stored,
        inStorage,
        made,
        used,
        net: made - used,
        monthNet,
        yearNet,
        imported,
        trend,
        minutesLeft: trend === "runningOut" && !imported && stored > 0 ? lasts(yearNet) : null,
      }
    })
    // Pollution is tracked as a virtual product; it is not something to stock or supply.
    .filter((r) => !r.id.startsWith("Product_Virtual_") && (r.made > 0 || r.used > 0 || r.stored > 0))
}

/** When a product's stock runs out: `minutes` in real minutes at the speed, `months` in game months. */
export type TimeLeft = { minutes: number; months: number; confirmed: boolean; fromTrend: boolean }

/**
 * Real minutes until empty for a product row, at `speed` (the measured speed). With a trend (the last game months,
 * see trend.ts), the trend decides: its forecast or its unconfirmed warning, whichever is sooner, unless it holds
 * (HOLDS_MINUTES or more); a trend that holds means no countdown even when the totals say short. Without one, the
 * totals' countdown (`minutesLeft`, already real minutes).
 */
export function timeLeft(row: ProductRow, trend: Trend | undefined, speed = 1): TimeLeft | null {
  if (trend) {
    const soonest = soonestEmpty(trend, row.stored)
    if (!soonest) return null
    const minutes = soonest.minutes / speed
    return minutes < HOLDS_MINUTES ? { minutes, months: soonest.minutes, confirmed: soonest.confirmed, fromTrend: true } : null
  }
  return row.minutesLeft !== null ? { minutes: row.minutesLeft, months: row.minutesLeft * speed, confirmed: true, fromTrend: false } : null
}

// ---------------------------------------------------------------- cargo ship imports

/** What n ships of one hold and round trip deliver from mines making mineRate (same math as check_imports). */
export type ImportScenario = {
  ships: number
  /** Average per month. */
  supply: number
  limitedBy: "ships" | "mines"
  /** Months between deliveries. */
  gap: number
  /** What the base uses between two deliveries. */
  usedBetween: number
  enough: boolean
  storageOk: boolean
}

export type ImportView = {
  product: string
  used: number
  stored: number
  islandQuantity: number
  islandCapacity: number
  mineRate: number
  mines: WorldMine[]
  ships: CargoShip[]
  hold: number
  /** Average round trip of the ships that have sailed; null before the first trip. */
  roundTrip: number | null
  now: ImportScenario | null
  /** The same with one more ship (another depot). */
  plusOne: ImportScenario | null
  /** Months until stored runs out when supply is short. */
  minutesLeft: number | null
}

export const holdOf = (ship: CargoShip, product: string) =>
  ship.cargo.filter((c) => c.product === product).reduce((sum, c) => sum + c.capacity, 0)

/**
 * A ship on a mine or oil rig leaves only with a full hold, so deliveries per month are capped both by the ships
 * (n / round trip) and by the mines (mine rate / hold). Island storage has to last from one delivery to the next.
 */
export function importScenario(ships: number, hold: number, roundTrip: number, mineRate: number, used: number, islandCapacity: number): ImportScenario | null {
  const byShips = ships / roundTrip
  const byMines = hold > 0 ? mineRate / hold : 0
  const deliveries = Math.min(byShips, byMines)
  if (deliveries <= 0) return null
  const supply = deliveries * hold
  const gap = 1 / deliveries
  const usedBetween = used * gap
  return {
    ships,
    supply,
    limitedBy: byShips <= byMines ? "ships" : "mines",
    gap,
    usedBetween,
    enough: supply + 1e-6 >= used,
    storageOk: islandCapacity <= 0 || usedBetween <= islandCapacity,
  }
}

export function importsOf(ships: Ships, stats: ProductStats | undefined, network: Network | undefined): ImportView[] {
  const importers = ships.ships.filter((s) => s.job === "worldCargo" && !s.paused)
  const products = [...new Set(importers.flatMap((s) => s.cargo.map((c) => c.product)).filter((p): p is string => !!p))]
  const lastMonth = PERIODS.indexOf("lastMonth")
  return products.map((product) => {
    const s = stats?.products[product]
    const used = (s?.consumed as Flow | undefined)?.[lastMonth] ?? 0
    const stored = s?.stored ?? 0
    const tanks = network?.nodes.filter((n) => n.kind === "storage" && n.product === product) ?? []
    const islandQuantity = tanks.reduce((sum, n) => sum + (n.quantity ?? 0), 0)
    const islandCapacity = tanks.reduce((sum, n) => sum + (n.capacity ?? 0), 0)
    const mines = ships.mines.filter((m) => m.product === product && m.repaired && !m.paused)
    const mineRate = mines.reduce((sum, m) => sum + m.perMonth, 0)
    const haulers = importers.filter((x) => holdOf(x, product) > 0)
    const hold = haulers.reduce((sum, x) => sum + holdOf(x, product), 0) / Math.max(haulers.length, 1)
    const trips = haulers.map((x) => x.roundTripMonths).filter((t): t is number => !!t && t > 0)
    const roundTrip = trips.length ? trips.reduce((a, b) => a + b, 0) / trips.length : null
    const now = roundTrip ? importScenario(haulers.length, hold, roundTrip, mineRate, used, islandCapacity) : null
    const plusOne = roundTrip ? importScenario(haulers.length + 1, hold, roundTrip, mineRate, used, islandCapacity) : null
    const short = now ? used - now.supply : 0
    return {
      product,
      used,
      stored,
      islandQuantity,
      islandCapacity,
      mineRate,
      mines,
      ships: haulers,
      hold,
      roundTrip,
      now,
      plusOne,
      minutesLeft: short > 0.01 && stored > 0 ? stored / short : null,
    }
  })
}

// ---------------------------------------------------------------- maintenance, unity, farms, world

/** Minutes until a stock runs out at last month's net rate, or null when it is not falling. */
export function minutesUntilEmpty(stored: number, madePerMonth: number, usedPerMonth: number): number | null {
  const net = madePerMonth - usedPerMonth
  return net < -0.01 && stored > 0 ? stored / -net : null
}

export type MaintenanceView = MaintenanceKind & {
  /** What the running depots make now. */
  depotsNow: number
  minutesLeft: number | null
  /** Depots make less than what is needed now. */
  short: boolean
}

export function maintenanceOf(m: Maintenance): MaintenanceView[] {
  const depotsNow = m.depots.filter((d) => !d.paused).reduce((sum, d) => sum + d.perMonthNow, 0)
  return m.kinds.map((k) => ({
    ...k,
    depotsNow,
    // Near the cap the depots wait for room, so made < used there is not a fall.
    minutesLeft: k.capacity > 0 && k.stored >= k.capacity * 0.9 ? null : minutesUntilEmpty(k.stored, k.producedLastMonth, k.consumedLastMonth),
    short: depotsNow > 0 && k.neededPerMonth > depotsNow * 1.001,
  }))
}

/** One underground reserve with its yearly balance: what the pumps draw against what rain puts back this year. */
export type ReserveView = WellReserve & {
  running: number
  drawPerYear: number
  /** Draw minus this year's rain refill; positive when the reserve is falling. */
  netLossPerYear: number
  /** Years until empty when falling; null when it holds (or no pump runs). */
  yearsLeft: number | null
}

export function reservesOf(wells: Wells): ReserveView[] {
  return wells.reserves.map((r) => {
    // Only running pumps draw: a paused one still reports last month (older mod builds summed it in).
    const drawPerMonth = r.pumps.filter((p) => p.constructed && !p.paused).reduce((sum, p) => sum + (p.drawPerMonth ?? 0), 0)
    const drawPerYear = drawPerMonth * 12
    const netLossPerYear = drawPerYear - (r.refillsFromRain ? (r.refillThisYear ?? 0) : 0)
    return {
      ...r,
      drawPerMonth,
      running: r.pumps.filter((p) => p.constructed && !p.paused).length,
      drawPerYear,
      netLossPerYear,
      yearsLeft: netLossPerYear > 0.01 ? r.quantity / netLossPerYear : null,
    }
  })
}

/** Same thresholds as live_world: 1.5x the enemy's battle score should win, at least equal is risky. */
export type BattleOdds = "win" | "risky" | "stronger" | "unknown"
export function battleOdds(myScore: number | undefined, enemyScore: number | undefined): BattleOdds {
  if (myScore == null || enemyScore == null) return "unknown"
  if (myScore >= enemyScore * 1.5) return "win"
  if (myScore >= enemyScore) return "risky"
  return "stronger"
}

/** Farms growing a product now, and whether stock lasts until the earliest harvest. */
export type HarvestView = { product: string; farms: Farm[]; nextHarvest: number | null; minutesLeft: number | null; gap: boolean }
export function harvestsOf(farms: Farm[], products: { id: string; stored: number; made: number; used: number }[]): HarvestView[] {
  const byProduct = new Map<string, Farm[]>()
  for (const f of farms) {
    if (!f.crop?.product) continue
    byProduct.set(f.crop.product, [...(byProduct.get(f.crop.product) ?? []), f])
  }
  return [...byProduct.entries()].map(([product, growing]) => {
    const p = products.find((x) => x.id === product)
    const nextHarvest = Math.min(...growing.map((f) => f.crop!.monthsToHarvest))
    const minutesLeft = p ? minutesUntilEmpty(p.stored, p.made, p.used) : null
    return { product, farms: growing, nextHarvest, minutesLeft, gap: minutesLeft != null && minutesLeft < nextHarvest }
  })
}

// ---------------------------------------------------------------- formatting

export function fmt(value: number, digits = 1): string {
  if (!Number.isFinite(value)) return "–"
  const abs = Math.abs(value)
  if (abs >= 10_000) return `${(value / 1000).toFixed(0)}k`
  if (abs >= 1000) return `${(value / 1000).toFixed(1)}k`
  return Number.isInteger(value) || abs >= 100 ? value.toFixed(0) : value.toFixed(digits)
}

export const pct = (value: number) => `${Math.round(value)}%`

/** Real minutes as people read them: "under a minute", "~35 min", "~2.5 h" (same as RunOutRules.FormatMinutes). */
export function fmtMinutes(minutes: number): string {
  if (minutes < 1) return "under a minute"
  if (minutes < 120) return `~${Math.round(minutes)} min`
  return `~${(Math.round(minutes / 6) / 10).toString()} h`
}

/** A speed as "1x", "2.6x". */
export const fmtSpeed = (speed: number) => `${Math.round(speed * 10) / 10}x`

/** A single machine's status on the map, by the same thresholds as the machine groups. */
export type MachineStatus = "unbuilt" | "paused" | "cannotWork" | "starved" | "backedUp" | "ok" | "idle"
export function machineStatusOf(m: { building: string; constructed: boolean; paused: boolean; lastMonth?: Productivity }): MachineStatus {
  if (!m.constructed) return "unbuilt"
  if (m.paused) return "paused"
  const t = m.lastMonth
  if (!t) return "ok"
  if (t.cannotWork >= CANNOT_WORK) return "cannotWork"
  if (isDisposal(m.building)) return "ok"
  if (t.missingInput >= STARVED) return t.working > 0 ? "starved" : "idle"
  if (t.fullOutput >= BACKED_UP) return "backedUp"
  return "ok"
}

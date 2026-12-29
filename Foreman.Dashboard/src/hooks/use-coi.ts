"use client"

import { useMemo } from "react"
import useSWR, { mutate, type SWRConfiguration } from "swr"

import { DEFAULT_RED_MINUTES, DEFAULT_YELLOW_MINUTES, graphOf, namesFrom, readableId } from "@/lib/coi/derive"
import { TREND_QUERY, trendsOfHistory } from "@/lib/coi/trend"
import type {
  Alerts,
  GameData,
  GameState,
  Buildings,
  Farms,
  Population,
  Power,
  Research,
  Terrain,
  BuildingsDetail,
  Layout,
  Maintenance,
  Unity,
  World,
  GameInfo,
  History,
  HistoryRange,
  Network,
  Period,
  ProductCatalog,
  ProductHistory,
  ProductSources,
  ProductStats,
  Ships,
  Wells,
  Vitals,
  SettingsResponse,
} from "@/lib/coi/types"

export class CoiError extends Error {
  constructor(public status: number, message: string) {
    super(message)
  }
  /** The game is not running, or its web API is off. */
  get offline() {
    return this.status === 502
  }
  /** The game answers but the Foreman routes are missing. */
  get modMissing() {
    return this.status === 404
  }
}

type Fetched<T> = { data: T; mock: boolean }

/** Where the game's routes are read: "" when the game serves this page itself, the proxy otherwise (next.config.ts). */
const BASE = process.env.COI_BASE ?? "/api/coi"

async function fetcher<T>(path: string): Promise<Fetched<T>> {
  // When the game serves the page there is no proxy to answer 502, so a game that has closed shows as no answer at all.
  const res = await fetch(`${BASE}/${path}`, { cache: "no-store" }).catch(() => {
    throw new CoiError(502, "The game did not answer.")
  })
  if (!res.ok) {
    const body = await res.json().catch(() => ({}))
    throw new CoiError(res.status, body.message ?? body.error ?? res.statusText)
  }
  return { data: (await res.json()) as T, mock: res.headers.get("x-coi-mock") === "1" }
}

/** How often each route is polled. The game counts in months (1 minute at 1x), so most data changes slowly. */
const EVERY = { clock: 2_000, live: 5_000, slow: 30_000, catalog: 300_000 }

function useCoi<T>(path: string | null, refreshInterval: number, options?: SWRConfiguration) {
  const swr = useSWR<Fetched<T>, CoiError>(path, fetcher, {
    refreshInterval,
    keepPreviousData: true,
    revalidateOnFocus: false,
    errorRetryInterval: 5_000,
    ...options,
  })
  return { data: swr.data?.data, mock: swr.data?.mock ?? false, error: swr.error, isLoading: swr.isLoading }
}

/** Alerts read this and the vitals: both keep polling while the tab is hidden (the game is usually in front). */
const ALERT_READ: SWRConfiguration = { refreshWhenHidden: true }

export const useGameInfo = () => useCoi<GameInfo>("api/v1/game-info", EVERY.clock, ALERT_READ)
export const useBuildings = () => useCoi<Buildings>("api/v1/mod/foreman/buildings", EVERY.live)
export const useShips = () => useCoi<Ships>("api/v1/mod/foreman/ships", EVERY.live)
export const useMaintenance = () => useCoi<Maintenance>("api/v1/mod/foreman/maintenance", EVERY.live)
export const useUnity = () => useCoi<Unity>("api/v1/mod/foreman/unity", EVERY.live)
export const useAlerts = () => useCoi<Alerts>("api/v1/mod/foreman/alerts", EVERY.live)
export const useFarms = () => useCoi<Farms>("api/v1/mod/foreman/farms", EVERY.live)
export const useWorld = () => useCoi<World>("api/v1/mod/foreman/world", EVERY.slow)
export const useWells = () => useCoi<Wells>("api/v1/mod/foreman/wells", EVERY.slow)
export const usePopulation = () => useCoi<Population>("api/v1/mod/foreman/population", EVERY.live)
export const usePower = () => useCoi<Power>("api/v1/mod/foreman/power?seconds=120&series=true", EVERY.live)
export const useResearch = () => useCoi<Research>("api/v1/mod/foreman/research", EVERY.slow)
/**
 * Game months per real minute, to turn months left into real minutes: the speed the game really runs at (measured,
 * from /vitals), else the chosen speed, else 1.
 */
export function useSpeed(): number {
  const vitals = useVitals()
  const info = useGameInfo()
  return vitals.data?.speedUsed || info.data?.speed || 1
}

export const useVitals = () => useCoi<Vitals>("api/v1/mod/foreman/vitals", EVERY.live, ALERT_READ)

/** The real minutes that make a run-out yellow or red: the save's settings from /vitals, else the defaults (60 / 30). */
export function useRunOutMinutes(): { yellow: number; red: number } {
  const vitals = useVitals()
  const settings = vitals.data?.settings ?? vitals.data?.thresholds
  return { yellow: settings?.yellowMinutes ?? DEFAULT_YELLOW_MINUTES, red: settings?.redMinutes ?? DEFAULT_RED_MINUTES }
}

const SETTINGS = "api/v1/mod/foreman/settings"

/** Foreman's settings for this save (the mod's config.json, kept in the save), with their defaults and limits. */
export const useModSettings = () => useCoi<SettingsResponse>(SETTINGS, EVERY.slow)

/**
 * Changes Foreman's settings for this save: the one route that is not read-only, and it touches nothing but Foreman's
 * own settings. All or nothing: a value the game refuses throws a CoiError with the game's message. Then the settings
 * and the vitals (which follow them) are read again.
 */
export async function postModSettings(values: Record<string, number | boolean | string>): Promise<SettingsResponse> {
  const res = await fetch(`${BASE}/${SETTINGS}`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(values),
    cache: "no-store",
  }).catch(() => {
    throw new CoiError(502, "The game did not answer.")
  })
  if (!res.ok) {
    const body = await res.json().catch(() => ({}))
    throw new CoiError(res.status, body.message ?? body.error ?? res.statusText)
  }

  const data = (await res.json()) as SettingsResponse
  await Promise.all([mutate(SETTINGS), mutate("api/v1/mod/foreman/vitals")])
  return data
}
/** The game data (products, recipes, crops, foods); built once per game, so read rarely. */
export const useGameData = () => useCoi<GameData>("api/v1/mod/foreman/recipes", EVERY.catalog)
/** What the save has unlocked and its multipliers (difficulty, edicts and research combined). */
export const useGameState = () => useCoi<GameState>("api/v1/mod/foreman/recipes/state", EVERY.slow)
/** The terrain is the heaviest read (the first scan stalls the game ~2 s): fetched only while `on`. */
export const useTerrain = (on = true) => useCoi<Terrain>(on ? "api/v1/mod/foreman/terrain?cell=16&depth=20" : null, EVERY.catalog)
export const useLayout = () => useCoi<Layout>("api/v1/mod/foreman/layout", EVERY.slow)
export const useMachineDetail = () => useCoi<BuildingsDetail>("api/v1/mod/foreman/buildings?detail=true", EVERY.slow)
/** The death-spiral numbers over time from the game's own statistics (Foreman history route). */
export const useVitalsHistory = (range: HistoryRange = "months", count = 12, forecast = 0) =>
  useCoi<History>(`api/v1/mod/foreman/history?range=${range}&count=${count}${forecast > 0 ? `&forecast=${forecast}` : ""}`, EVERY.slow)
export const useStats = () => useCoi<ProductStats>("api/v1/products/stats?series=stored,storageCapacity,produced,consumed,producedByImport", EVERY.live)

export function useNetwork() {
  const result = useCoi<Network>("api/v1/mod/foreman/network", EVERY.live)
  const graph = useMemo(() => (result.data ? graphOf(result.data) : undefined), [result.data])
  return { ...result, graph }
}

export function useNames() {
  const { data } = useCoi<ProductCatalog>("api/v1/products", EVERY.catalog)
  return useMemo(() => namesFrom(data?.products), [data])
}

/** Recipe and building display names ("Steel → Mechanical Parts"); the sources route is the only one that has them. */
export function useRecipeNames() {
  const { data } = useCoi<ProductSources>("api/v1/products/sources?period=lifetime", EVERY.catalog)
  return useMemo(() => (id: string) => data?.names[id] ?? readableId(id), [data])
}

/** Per-minute history of every product and the trend fitted on it (lib/coi/trend.ts, a port of Foreman.Advisor's Trend). */
export function useTrends() {
  const result = useCoi<ProductHistory>(`api/v1/products/history?${TREND_QUERY}`, EVERY.slow)
  const trends = useMemo(() => (result.data ? trendsOfHistory(result.data) : undefined), [result.data])
  return { ...result, trends }
}

/** Monthly history of the products; `series` picks the game's series (produced and consumed when left out). */
export const useHistory = (ids: string[], count = 12, series?: string[]) =>
  useCoi<ProductHistory>(
    ids.length ? `api/v1/products/history?ids=${ids.map(encodeURIComponent).join(",")}&count=${count}${series ? `&series=${series.join(",")}` : ""}` : null,
    EVERY.slow,
  )

export const useSources = (id: string | null, period: Period = "lastMonth") =>
  useCoi<ProductSources>(id ? `api/v1/products/sources?ids=${encodeURIComponent(id)}&period=${period}` : null, EVERY.slow)

/** Icon URL for a product or building proto; the session id lets the browser cache icons until the next load. */
export function useIconUrl() {
  const { data } = useGameInfo()
  return (id: string) => `${BASE}/api/v1/icons/${encodeURIComponent(id)}?v=${data?.sessionId ?? "0"}`
}

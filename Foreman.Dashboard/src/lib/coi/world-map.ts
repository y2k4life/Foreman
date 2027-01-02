// What each location's marker on the World map shows: only what the game's own world map shows (the route gives no
// site, enemy or loot the game keeps hidden), so the icon follows the game's pin: home, the site once explored or
// scanned, an enemy once known, a treasure, or "?" on an unexplored location. Tested in world-map.test.ts.
import { verdictOf, type BattleOdds } from "./battle.ts"
import type { MainShip, WorldLocation } from "./types.ts"

export type MarkerIcon = "home" | "enemy" | "oilRig" | "mine" | "wreck" | "settlement" | "treasure" | "site" | "unknown"
export type MarkerTone = "good" | "warning" | "serious" | "critical" | "muted" | "home"

export type Marker = { id: number; x: number; y: number; icon: MarkerIcon; tone: MarkerTone; odds?: BattleOdds }

const ODDS_TONE: Record<BattleOdds, MarkerTone> = {
  win: "good",
  risky: "warning",
  stronger: "critical",
  noWeapons: "critical",
  cannotSail: "serious",
  unknown: "muted",
}

/** The marker for a revealed location; undefined for a hidden one (the game draws nothing there). */
export function markerOf(l: WorldLocation, homeId: number | undefined, ship: MainShip | undefined): Marker | undefined {
  if (l.state === "Hidden" || l.x == null || l.y == null) return undefined
  const at = { id: l.id, x: l.x, y: l.y }
  if (l.id === homeId) return { ...at, icon: "home", tone: "home" }
  if (l.enemy) {
    const odds = verdictOf(ship, l.enemy.known ? l.enemy.battleScore : undefined).odds
    return { ...at, icon: "enemy", tone: ODDS_TONE[odds], odds }
  }
  const s = l.site
  if (s) {
    const tone: MarkerTone = s.repaired === false ? "warning" : s.repaired ? "good" : "muted"
    const icon: MarkerIcon =
      s.kind === "mine" ? (s.product === "Product_CrudeOil" ? "oilRig" : "mine") : s.kind === "cargoShipWreck" ? "wreck" : s.kind === "settlement" ? "settlement" : "site"
    return { ...at, icon, tone }
  }
  if (l.hasLoot) return { ...at, icon: "treasure", tone: "warning" }
  return { ...at, icon: l.state === "Explored" ? "site" : "unknown", tone: "muted" }
}

/** The routes to draw: both ends revealed and placed. */
export function routesOf(routes: readonly { from: number; to: number }[], markers: readonly Marker[]) {
  const byId = new Map(markers.map((m) => [m.id, m]))
  return routes.flatMap((r) => {
    const a = byId.get(r.from)
    const b = byId.get(r.to)
    return a && b ? [{ key: `${r.from}-${r.to}`, a, b }] : []
  })
}

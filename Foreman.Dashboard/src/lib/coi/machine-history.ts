import type { GameRecipe, GameRecipeIo, Productivity } from "./types.ts"

const STATES = ["working", "missingInput", "fullOutput", "cannotWork"] as const

/**
 * A group's history from its buildings' (each oldest first, up to 12): the average per period, lined up at the newest
 * end, since a building placed later has fewer periods. Each period averages only the buildings that have it, the way
 * the game's own window averages a group.
 */
export function averageHistory(histories: readonly (readonly Productivity[])[]): Productivity[] {
  const length = Math.max(0, ...histories.map((h) => h.length))
  const periods: Productivity[] = []
  for (let age = length - 1; age >= 0; age--) {
    const have = histories.map((h) => h[h.length - 1 - age]).filter((p): p is Productivity => !!p)
    // The states of the buildings that ran: one paused throughout has none and would read as 0 %.
    const ran = have.filter((p) => !pausedThroughout(p))
    const period: Productivity = { working: 0, missingInput: 0, fullOutput: 0, cannotWork: 0 }
    if (ran.length > 0) for (const state of STATES) period[state] = round(ran.reduce((sum, p) => sum + p[state], 0) / ran.length)
    if (have.some((p) => (p.paused ?? 0) > 0)) period.paused = round(have.reduce((sum, p) => sum + (p.paused ?? 0), 0) / have.length)
    periods.push(period)
  }
  return periods
}

/** Paused the whole period (since 0.8.9 its states are then all 0, which is not "never works"). */
export function pausedThroughout(p: { paused?: number } | undefined): boolean {
  return (p?.paused ?? 0) >= 99.95
}

/** One output or input of a recipe per minute on one building at full speed (the game data's, else from its duration). */
export function perMinute(io: GameRecipeIo, recipe: Pick<GameRecipe, "durationSec">): number {
  if (io.perMinute != null) return io.perMinute
  return recipe.durationSec ? (io.quantity * 60) / recipe.durationSec : 0
}

/** What a group of `count` buildings moves per minute: at full speed, and as it ran (`working` % of the time). */
export function groupRate(oneBuilding: number, count: number, working: number | undefined): { full: number; ran?: number } {
  const full = oneBuilding * count
  return { full, ran: working == null ? undefined : round((full * working) / 100) }
}

const round = (value: number) => Math.round(value * 10) / 10

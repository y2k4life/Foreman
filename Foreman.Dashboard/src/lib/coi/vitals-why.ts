// Why a Vitals row has its level, in the player's words and numbers: the line it crossed, at which speed, and whether
// the level is held after a fix. The same words everywhere: Critical (red), Watch (yellow), OK.
import { fmtMinutes, fmtSpeed } from "./format.ts"
import type { VitalsLevel, VitalsRow } from "./types.ts"

export const LEVEL_NAMES: Record<VitalsLevel, string> = { critical: "Critical", watch: "Watch", ok: "OK" }

/** "Critical (red)", "Watch (yellow)", "OK (green)": the name with its colour, for help texts. */
export const LEVEL_WITH_COLOUR: Record<VitalsLevel, string> = { critical: "Critical (red)", watch: "Watch (yellow)", ok: "OK (green)" }

export type Lines = { redMinutes: number; yellowMinutes: number }

const RANK: Record<VitalsLevel, number> = { ok: 0, watch: 1, critical: 2 }

/** The hold the mod adds to a run-out's text: "kept at critical until it is better for 1 game month". */
const HELD = /kept at (critical|watch) until it is better for (\d+) game months?/

/** One to three short sentences: why this row has this level now. */
export function levelWhy(row: VitalsRow, lines: Lines, speed: number): string[] {
  const name = LEVEL_NAMES[row.level]
  const r = row.runOut
  const left = r?.realMinutesLeft ?? null
  const at = fmtSpeed(speed)
  const why: string[] = []

  if (row.level !== "ok" && RANK[row.levelNow] >= RANK[row.level]) {
    why.push(`${name} because of what is happening now: ${row.why}`)
  } else if (row.level !== "ok" && r && left != null) {
    const line = row.level === "critical" ? `under your Critical line of ${lines.redMinutes} min` : `under your Watch line of ${lines.yellowMinutes} min`
    why.push(`${name}: ${r.measure} runs out in ${fmtMinutes(left)} at ${at}, ${line}.`)
  } else if (row.level !== "ok") {
    why.push(`${name}: ${r?.text ?? row.why}`)
  } else if (r && left != null) {
    why.push(`OK: ${r.measure} runs out in ${fmtMinutes(left)} at ${at}, beyond your Watch line of ${lines.yellowMinutes} min.`)
  } else {
    why.push("OK: nothing failing now, and not heading for its line at this rate.")
  }

  const held = r?.text.match(HELD)
  if (held && row.level !== "ok") {
    const months = Number(held[2])
    why.push(`It got better, but stays ${name} until it holds for ${months} game ${months === 1 ? "month" : "months"} (${fmtMinutes(months / speed)} at ${at}): a fix has to last before the alarm stops.`)
  }

  if (r?.maxLevel === "watch" && row.level === "watch" && left != null && left < lines.redMinutes) {
    why.push("This row goes no higher than Watch: running short here hurts slowly.")
  }

  if (left != null && speed > 1 && row.level !== "ok") {
    why.push(`At 1x it would be ${fmtMinutes(left * speed)}: the speed changes the minutes, not your base.`)
  }

  return why
}

// The Settings page's presets (Calm, Normal, Strict) and its live example: what the Vitals rows would be with the
// settings the player is trying, before Save. Pure logic, tested in settings-presets.test.ts.
import { DEFAULT_SAVE_SETTINGS, type SaveSettings } from "./mod-settings.ts"
import type { VitalsLevel, VitalsRow } from "./types.ts"

export type PresetName = "calm" | "normal" | "strict"

/** What a preset sets: when to warn, what is loud and how often. The player's own choices are not in it. */
export type PresetValues = Pick<
  SaveSettings,
  "yellowMinutes" | "redMinutes" | "yellowPopup" | "redNotification" | "speedPopup" | "recoveredPopup" | "repeatMinutes" | "recoverMinutes"
>

const NORMAL: PresetValues = {
  yellowMinutes: DEFAULT_SAVE_SETTINGS.yellowMinutes,
  redMinutes: DEFAULT_SAVE_SETTINGS.redMinutes,
  yellowPopup: DEFAULT_SAVE_SETTINGS.yellowPopup,
  redNotification: DEFAULT_SAVE_SETTINGS.redNotification,
  speedPopup: DEFAULT_SAVE_SETTINGS.speedPopup,
  recoveredPopup: DEFAULT_SAVE_SETTINGS.recoveredPopup,
  repeatMinutes: DEFAULT_SAVE_SETTINGS.repeatMinutes,
  recoverMinutes: DEFAULT_SAVE_SETTINGS.recoverMinutes,
}

export const PRESETS: Record<PresetName, { label: string; line: string; values: PresetValues }> = {
  calm: {
    label: "Calm",
    line: "Only what is close to running out, and less often.",
    values: { yellowMinutes: 30, redMinutes: 15, yellowPopup: false, redNotification: false, speedPopup: false, recoveredPopup: false, repeatMinutes: 15, recoverMinutes: 5 },
  },
  normal: { label: "Normal", line: "The defaults: a heads-up an hour ahead, an alert half an hour ahead.", values: NORMAL },
  strict: {
    label: "Strict",
    line: "Earlier warnings, a pop-up for each, and reminders more often.",
    values: { yellowMinutes: 120, redMinutes: 60, yellowPopup: true, redNotification: true, speedPopup: true, recoveredPopup: true, repeatMinutes: 3, recoverMinutes: 2 },
  },
}

const PRESET_KEYS = Object.keys(NORMAL) as (keyof PresetValues)[]

/** The preset these settings are, or undefined (Custom) when they match none. */
export function presetOf(settings: SaveSettings): PresetName | undefined {
  return (Object.keys(PRESETS) as PresetName[]).find((name) => PRESET_KEYS.every((key) => settings[key] === PRESETS[name].values[key]))
}

const RANK: Record<VitalsLevel, number> = { ok: 0, watch: 1, critical: 2 }
const worse = (a: VitalsLevel, b: VitalsLevel) => (RANK[a] >= RANK[b] ? a : b)

/**
 * A row's level with other warning minutes: the worse of what happens now and its run-out, the run-out judged by its
 * real minutes left and kept under the row's cap. A run-out without minutes (failing now, holds) keeps its level.
 * The mod also holds a row up for a while after a fix; that is not repeated here, so this is "about".
 */
export function levelWith(row: VitalsRow, yellowMinutes: number, redMinutes: number): VitalsLevel {
  const runOut = row.runOut
  if (!runOut) return row.levelNow
  const minutes = runOut.realMinutesLeft
  const byMinutes: VitalsLevel = minutes == null ? runOut.level : minutes < redMinutes ? "critical" : minutes < yellowMinutes ? "watch" : "ok"
  const capped = RANK[byMinutes] > RANK[runOut.maxLevel] ? runOut.maxLevel : byMinutes
  return worse(row.levelNow, capped)
}

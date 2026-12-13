// Foreman's settings for a save (the mod's config.json, kept in the save): every setting the Settings page shows, the
// form's rules from the limits the game gives in /api/v1/mod/foreman/settings, and the alert settings they make.
import { z } from "zod"

import type { AlertPrefs } from "./alerts.ts"
import type { ModSetting } from "./types.ts"

/** The defaults, the same as the mod's config.json: used for a mod that sends fewer settings. */
export const DEFAULT_SAVE_SETTINGS = {
  yellowMinutes: 60,
  redMinutes: 30,
  alertsEnabled: true,
  redPopup: true,
  redSound: true,
  volumePercent: 60,
  redNotification: true,
  yellowPopup: false,
  speedPopup: true,
  recoveredPopup: true,
  gameAlertSound: false,
  quietWhenPaused: true,
  repeatMinutes: 5,
  recoverMinutes: 2,
  mutedRows: "",
}

export type SaveSettings = typeof DEFAULT_SAVE_SETTINGS
export type SaveSettingName = keyof SaveSettings
export type FlagSettingName = { [K in SaveSettingName]: SaveSettings[K] extends boolean ? K : never }[SaveSettingName]
export type NumberSettingName = { [K in SaveSettingName]: SaveSettings[K] extends number ? K : never }[SaveSettingName]

const NAMES = Object.keys(DEFAULT_SAVE_SETTINGS) as SaveSettingName[]

/** The limits of the number settings, as in config.json; the game's own, from /settings, win. */
const LIMITS: Record<NumberSettingName, { min: number; max: number }> = {
  yellowMinutes: { min: 5, max: 600 },
  redMinutes: { min: 1, max: 600 },
  volumePercent: { min: 0, max: 100 },
  repeatMinutes: { min: 1, max: 60 },
  recoverMinutes: { min: 0, max: 30 },
}

export function limitsOf(settings: ModSetting[] | undefined, name: NumberSettingName) {
  const setting = settings?.find((s) => s.name === name)
  return { min: setting?.min ?? LIMITS[name].min, max: setting?.max ?? LIMITS[name].max }
}

function wholeNumber(settings: ModSetting[], name: NumberSettingName, unit: string) {
  const limits = limitsOf(settings, name)
  return z
    .number({ error: "Enter a number." })
    .int("Whole numbers only.")
    .min(limits.min, `At least ${limits.min}${unit}.`)
    .max(limits.max, `At most ${limits.max}${unit}.`)
}

/** The form's schema: each value within the game's limits, and red below yellow (the game checks each value alone). */
export function saveSettingsSchema(settings: ModSetting[]) {
  return z
    .object({
      yellowMinutes: wholeNumber(settings, "yellowMinutes", " min"),
      redMinutes: wholeNumber(settings, "redMinutes", " min"),
      alertsEnabled: z.boolean(),
      redPopup: z.boolean(),
      redSound: z.boolean(),
      volumePercent: wholeNumber(settings, "volumePercent", " %"),
      redNotification: z.boolean(),
      yellowPopup: z.boolean(),
      speedPopup: z.boolean(),
      recoveredPopup: z.boolean(),
      gameAlertSound: z.boolean(),
      quietWhenPaused: z.boolean(),
      repeatMinutes: wholeNumber(settings, "repeatMinutes", " min"),
      recoverMinutes: wholeNumber(settings, "recoverMinutes", " min"),
      mutedRows: z.string().max(200).regex(/^[A-Za-z_,]*$/, "Row names and commas only."),
    })
    .refine((v) => v.redMinutes < v.yellowMinutes, { path: ["redMinutes"], message: "Red must be below yellow." })
}

/** The values in use, from /settings (what the game holds); a setting the mod does not have yet keeps its default. */
export function saveSettingsOf(settings: ModSetting[] | undefined): SaveSettings {
  const values: Record<string, number | boolean | string> = { ...DEFAULT_SAVE_SETTINGS }
  for (const setting of settings ?? []) {
    if (!(setting.name in values)) {
      continue
    }

    const value = setting.kind === "bool" ? setting.boolValue : setting.kind === "string" ? setting.textValue : setting.numberValue
    if (value != null && typeof value === typeof values[setting.name]) {
      values[setting.name] = value
    }
  }

  return values as SaveSettings
}

/** Whether the game has this setting: an older mod has only some, and refuses the rest. */
export const hasSetting = (settings: ModSetting[] | undefined, name: SaveSettingName) => settings?.some((s) => s.name === name) ?? false

/** Only what changed, so a POST touches nothing else; empty when nothing did. */
export function changedSettings(before: SaveSettings, after: SaveSettings): Partial<SaveSettings> {
  const changed: Record<string, number | boolean | string> = {}
  for (const name of NAMES) {
    if (after[name] !== before[name]) {
      changed[name] = after[name]
    }
  }

  return changed as Partial<SaveSettings>
}

/** The muted rows as a list (the setting is one text, comma separated, as the game keeps only plain values). */
export const mutedList = (text: string) =>
  text
    .split(",")
    .map((a) => a.trim().toUpperCase())
    .filter((a) => a.length > 0)

/** A row muted or unmuted, as the setting's text. */
export function withMuted(text: string, area: string, muted: boolean): string {
  const rest = mutedList(text).filter((a) => a !== area)
  return (muted ? [...rest, area] : rest).join(",")
}

/** The alert settings the alert rules and delivery use. */
export function prefsOf(save: SaveSettings): AlertPrefs {
  return {
    yellowToast: save.yellowPopup,
    redToast: save.redPopup,
    redSound: save.redSound,
    redNotify: save.redNotification,
    volume: save.volumePercent / 100,
    speedToast: save.speedPopup,
    recoveredToast: save.recoveredPopup,
    gameAlertSound: save.gameAlertSound,
    quietWhenPaused: save.quietWhenPaused,
    repeatMinutes: save.repeatMinutes,
    recoverMinutes: save.recoverMinutes,
    muted: mutedList(save.mutedRows),
  }
}

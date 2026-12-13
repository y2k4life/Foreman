// Foreman's settings per save (alerts plan, steps 5 and 6): the game's limits, red below yellow, only what changed,
// the muted rows and the alert settings made from them.
// Run with: npm test
import assert from "node:assert/strict"
import { test } from "node:test"

import { DEFAULT_PREFS } from "./alerts.ts"
import { changedSettings, DEFAULT_SAVE_SETTINGS, mutedList, prefsOf, saveSettingsOf, saveSettingsSchema, withMuted } from "./mod-settings.ts"
import type { ModSetting } from "./types.ts"

const SETTINGS: ModSetting[] = [
  { name: "alertsEnabled", kind: "bool", description: "", boolValue: false, boolDefault: true, changed: true },
  { name: "mutedRows", kind: "string", description: "", textValue: "FOOD,WASTE", textDefault: "", changed: true },
  { name: "redMinutes", kind: "integer", description: "", numberValue: 45, numberDefault: 30, min: 1, max: 600, changed: true },
  { name: "volumePercent", kind: "integer", description: "", numberValue: 80, numberDefault: 60, min: 0, max: 100, changed: true },
  { name: "yellowMinutes", kind: "integer", description: "", numberValue: 60, numberDefault: 60, min: 5, max: 600, changed: false },
]

test("the values in use come from the game; a setting it does not have keeps its default", () => {
  const save = saveSettingsOf(SETTINGS)
  assert.equal(save.redMinutes, 45)
  assert.equal(save.alertsEnabled, false)
  assert.equal(save.mutedRows, "FOOD,WASTE")
  assert.equal(save.volumePercent, 80)
  assert.equal(save.redSound, true, "not sent by this mod: the default")
  assert.deepEqual(saveSettingsOf(undefined), DEFAULT_SAVE_SETTINGS)
})

test("the form takes the game's limits and refuses red at or above yellow", () => {
  const schema = saveSettingsSchema(SETTINGS)
  const ok = { ...DEFAULT_SAVE_SETTINGS, yellowMinutes: 90, redMinutes: 45 }
  assert.equal(schema.safeParse(ok).success, true)
  assert.equal(schema.safeParse({ ...ok, yellowMinutes: 4, redMinutes: 2 }).success, false, "yellow below its min 5")
  assert.equal(schema.safeParse({ ...ok, yellowMinutes: 700 }).success, false, "above max 600")
  assert.equal(schema.safeParse({ ...ok, redMinutes: 30.5 }).success, false, "whole minutes")
  assert.equal(schema.safeParse({ ...ok, redMinutes: Number.NaN }).success, false, "empty box")
  assert.equal(schema.safeParse({ ...ok, volumePercent: 101 }).success, false, "volume above 100 %")
  assert.equal(schema.safeParse({ ...ok, mutedRows: "FOOD;rm" }).success, false, "row names and commas only")

  const same = schema.safeParse({ ...ok, yellowMinutes: 60, redMinutes: 60 })
  assert.equal(same.success, false)
  assert.deepEqual(same.error?.issues.map((i) => [i.path.join("."), i.message]), [["redMinutes", "Red must be below yellow."]])
})

test("only what changed is sent", () => {
  const before = DEFAULT_SAVE_SETTINGS
  assert.deepEqual(changedSettings(before, { ...before, redMinutes: 45 }), { redMinutes: 45 })
  assert.deepEqual(changedSettings(before, { ...before, alertsEnabled: false, volumePercent: 30 }), { alertsEnabled: false, volumePercent: 30 })
  assert.deepEqual(changedSettings(before, before), {})
})

test("muted rows are one text, comma separated", () => {
  assert.deepEqual(mutedList(" food, WASTE ,,"), ["FOOD", "WASTE"])
  assert.equal(withMuted("FOOD", "WASTE", true), "FOOD,WASTE")
  assert.equal(withMuted("FOOD,WASTE", "FOOD", false), "WASTE")
  assert.equal(withMuted("FOOD", "FOOD", true), "FOOD", "no double")
})

test("the defaults make the same alert settings as before", () => {
  assert.deepEqual(prefsOf(DEFAULT_SAVE_SETTINGS), DEFAULT_PREFS)
  const prefs = prefsOf(saveSettingsOf(SETTINGS))
  assert.equal(prefs.volume, 0.8)
  assert.deepEqual(prefs.muted, ["FOOD", "WASTE"])
})

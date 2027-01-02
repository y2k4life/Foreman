import { test } from "node:test"
import assert from "node:assert/strict"

import { DEFAULT_SAVE_SETTINGS } from "./mod-settings.ts"
import { levelWith, presetOf, PRESETS } from "./settings-presets.ts"
import type { VitalsRow } from "./types.ts"

const row = (levelNow: VitalsRow["levelNow"], realMinutesLeft: number | null, maxLevel: VitalsRow["level"] = "critical", level: VitalsRow["level"] = "ok"): VitalsRow => ({
  area: "FOOD",
  level,
  levelNow,
  status: "",
  why: "",
  runOut: {
    measure: "Food",
    unit: "",
    now: 0,
    changePerMonth: 0,
    slopePerMonth: 0,
    significant: true,
    line: "",
    realMinutesLeft,
    level,
    maxLevel,
    state: "trend",
    basedOnMonths: 24,
    text: "",
  },
})

test("the defaults are Normal, each preset reads back as itself, a changed number is Custom", () => {
  assert.equal(presetOf(DEFAULT_SAVE_SETTINGS), "normal")
  for (const name of ["calm", "normal", "strict"] as const) assert.equal(presetOf({ ...DEFAULT_SAVE_SETTINGS, ...PRESETS[name].values }), name)
  assert.equal(presetOf({ ...DEFAULT_SAVE_SETTINGS, yellowMinutes: 61 }), undefined)
})

test("a preset leaves the player's own choices alone", () => {
  const own = { volumePercent: 20, mutedRows: "FOOD", alertsEnabled: false, quietWhenPaused: false, redSound: false }
  assert.equal(presetOf({ ...DEFAULT_SAVE_SETTINGS, ...own, ...PRESETS.calm.values }), "calm")
})

test("a run-out in 42 minutes is Watch at 60/30, OK at 30/15, Critical at 120/60", () => {
  assert.equal(levelWith(row("ok", 42), 60, 30), "watch")
  assert.equal(levelWith(row("ok", 42), 30, 15), "ok")
  assert.equal(levelWith(row("ok", 42), 120, 60), "critical")
})

test("what happens now always counts, and a row's cap keeps its run-out under it", () => {
  assert.equal(levelWith(row("critical", 500), 60, 30), "critical")
  assert.equal(levelWith(row("ok", 10, "watch"), 60, 30), "watch")
})

test("a run-out without minutes keeps the level the mod gave it", () => {
  assert.equal(levelWith(row("ok", null, "critical", "watch"), 30, 15), "watch")
})

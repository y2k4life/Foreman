// Why a Vitals row has its level (vitals-why.ts). Run with: npm test
import assert from "node:assert/strict"
import { test } from "node:test"

import type { VitalsLevel, VitalsRow, VitalsRunOut } from "./types.ts"
import { levelWhy } from "./vitals-why.ts"

const lines = { redMinutes: 30, yellowMinutes: 60 }

function runOut(level: VitalsLevel, minutes: number | null, text = "", maxLevel: VitalsLevel = "critical"): VitalsRunOut {
  return {
    measure: "Heavy oil stock", unit: "units", now: 100, changePerMonth: 0, slopePerMonth: 0, significant: false, line: "empty",
    realMinutesLeft: minutes, level, maxLevel, state: "chain", basedOnMonths: 24, text,
  }
}

function row(level: VitalsLevel, levelNow: VitalsLevel, r?: VitalsRunOut): VitalsRow {
  return { area: "POWER", level, levelNow, status: "", why: "demand NOT MET NOW", runOut: r }
}

test("a run-out under the red line names the line and the speed", () => {
  const why = levelWhy(row("critical", "ok", runOut("critical", 4.4)), lines, 3)
  assert.equal(why[0], "Critical: Heavy oil stock runs out in ~4 min at 3x, under your Critical line of 30 min.")
  assert.equal(why.at(-1), "At 1x it would be ~13 min: the speed changes the minutes, not your base.")
})

test("failing now says so before any run-out", () => {
  const why = levelWhy(row("critical", "critical", runOut("ok", null)), lines, 1)
  assert.equal(why[0], "Critical because of what is happening now: demand NOT MET NOW")
})

test("a held level says how long it must hold", () => {
  const why = levelWhy(row("critical", "ok", runOut("critical", null, "x; kept at critical until it is better for 1 game month")), lines, 3)
  assert.equal(why[1], "It got better, but stays Critical until it holds for 1 game month (under a minute at 3x): a fix has to last before the alarm stops.")
})

test("OK with a far run-out says it is beyond the watch line", () => {
  const why = levelWhy(row("ok", "ok", runOut("ok", 95)), lines, 1)
  assert.deepEqual(why, ["OK: Heavy oil stock runs out in ~95 min at 1x, beyond your Watch line of 60 min."])
})

test("a row that stops at Watch says why it is not Critical", () => {
  const why = levelWhy(row("watch", "ok", runOut("watch", 10, "", "watch")), lines, 1)
  assert.ok(why.includes("This row goes no higher than Watch: running short here hurts slowly."))
})

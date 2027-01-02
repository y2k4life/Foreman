import { test } from "node:test"
import assert from "node:assert/strict"

import { averageHistory, groupRate, perMinute } from "./machine-history.ts"

const p = (working: number, missingInput = 0, fullOutput = 0, cannotWork = 0) => ({ working, missingInput, fullOutput, cannotWork })

test("buildings are averaged month by month", () => {
  assert.deepEqual(averageHistory([[p(100), p(50, 50)], [p(0, 100), p(50, 0, 50)]]), [p(50, 50), p(50, 25, 25)])
})

test("a building placed later counts only in the months it has, lined up at the newest", () => {
  // The first was there for three months, the second only the last one.
  assert.deepEqual(averageHistory([[p(100), p(100), p(80, 20)], [p(40, 60)]]), [p(100), p(100), p(60, 40)])
})

test("a building paused all month leaves the states to the ones that ran, and counts in paused", () => {
  assert.deepEqual(averageHistory([[p(80, 20)], [{ ...p(0), paused: 100 }]]), [{ ...p(80, 20), paused: 50 }])
})

test("no buildings, no history", () => {
  assert.deepEqual(averageHistory([]), [])
})

test("a rate per minute comes from the game data, else the recipe's duration", () => {
  assert.equal(perMinute({ product: "Product_Steel", quantity: 4, perMinute: 12 }, { durationSec: 20 }), 12)
  assert.equal(perMinute({ product: "Product_Steel", quantity: 4 }, { durationSec: 20 }), 12)
  assert.equal(perMinute({ product: "Product_Steel", quantity: 4 }, {}), 0)
})

test("a group's rate at full speed and as it ran", () => {
  assert.deepEqual(groupRate(12, 4, 37.5), { full: 48, ran: 18 })
  assert.deepEqual(groupRate(12, 4, undefined), { full: 48, ran: undefined })
})

import { test } from "node:test"
import assert from "node:assert/strict"

import { fmtGameTime, fmtRealTime, gameMonthsIn, realSecondsOf } from "./game-time.ts"

test("at a true 1x a day is 2 s, a month 1 min, a year 12 min", () => {
  assert.equal(realSecondsOf(1, 1), 2)
  assert.equal(realSecondsOf(30, 1), 60)
  assert.equal(realSecondsOf(360, 1), 720)
})

test("a game at a third of 1x: 10 days in 60 s, 30 real minutes are 10 game months", () => {
  assert.equal(realSecondsOf(10, 1 / 3), 60)
  assert.equal(gameMonthsIn(30, 1 / 3), 10)
  assert.equal(gameMonthsIn(30, 3), 90)
})

test("game time reads as the calendar does", () => {
  assert.equal(fmtGameTime(0.5), "15 days")
  assert.equal(fmtGameTime(1 / 30), "1 day")
  assert.equal(fmtGameTime(10), "10 months")
  assert.equal(fmtGameTime(20), "1 year 8 months")
  assert.equal(fmtGameTime(24), "2 years")
})

test("real time reads as a stopwatch does", () => {
  assert.equal(fmtRealTime(2), "2 s")
  assert.equal(fmtRealTime(2 / 3), "0.7 s")
  assert.equal(fmtRealTime(20 / 3), "6.7 s")
  assert.equal(fmtRealTime(60), "1 min")
  assert.equal(fmtRealTime(90), "1 min 30 s")
  assert.equal(fmtRealTime(36 * 60), "36 min")
  assert.equal(fmtRealTime(72 * 60), "1 h 12 min")
})

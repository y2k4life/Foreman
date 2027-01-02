import { test } from "node:test"
import assert from "node:assert/strict"

import { oddsOf, scoreNow, verdictOf } from "./battle.ts"

// The same cases as BattleRulesTests.cs.
test("odds by score", () => {
  assert.equal(oddsOf(300, 200), "win")
  assert.equal(oddsOf(250, 200), "risky")
  assert.equal(oddsOf(199, 200), "stronger")
  assert.equal(oddsOf(0, 200), "noWeapons")
})

test("a full hull keeps the score", () => {
  const v = verdictOf({ battleScore: 300, hp: 400, maxHp: 400, minOperableHp: 120 }, 200)
  assert.deepEqual(v, { odds: "win", repaired: "win", scoreNow: 300, hpPercent: 100, repairChangesIt: false })
})

test("light damage barely moves it: 20 HP missing is one point", () => {
  const v = verdictOf({ battleScore: 210, hp: 380, maxHp: 400, minOperableHp: 120 }, 130)
  assert.equal(v.scoreNow, 209)
  assert.equal(v.hpPercent, 95)
  assert.equal(v.odds, "win")
  assert.equal(v.repairChangesIt, false)
})

test("damage can turn a win into risky", () => {
  const v = verdictOf({ battleScore: 300, hp: 2000, maxHp: 4000, minOperableHp: 1000 }, 180)
  assert.equal(v.scoreNow, 200)
  assert.equal(v.odds, "risky")
  assert.equal(v.repaired, "win")
  assert.equal(v.repairChangesIt, true)
})

test("below the HP to sail there is no fight", () => {
  const v = verdictOf({ battleScore: 300, hp: 100, maxHp: 400, minOperableHp: 120 }, 50)
  assert.equal(v.odds, "cannotSail")
  assert.equal(v.repaired, "win")
  assert.equal(v.hpPercent, 25)
})

test("no weapons stays no weapons, an unknown enemy is unknown", () => {
  assert.equal(scoreNow(0, 100, 400), 0)
  assert.equal(verdictOf({ battleScore: 300, hp: 400, maxHp: 400, minOperableHp: 120 }, undefined).odds, "unknown")
})

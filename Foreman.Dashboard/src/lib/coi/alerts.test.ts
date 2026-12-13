// The alert logic (alerts plan, step 3): baseline, worse, repeat limit, recovered, speed, pause, mute, snooze, storage.
// Run with: npm test
import assert from "node:assert/strict"
import { test } from "node:test"

import { addNotices, DEFAULT_PREFS, MAX_NOTICES, parseStore, readAll, snooze, stepAlerts, type AlertMemory, type AlertPrefs } from "./alerts.ts"
import type { GameInfo, Vitals, VitalsLevel, VitalsRow } from "./types.ts"

const SECOND = 1000
const MINUTE = 60 * SECOND

function row(area: string, level: VitalsLevel, monthsLeft?: number, speed = 1): VitalsRow {
  return {
    area,
    level,
    levelNow: "ok",
    status: "",
    why: `${area} why`,
    runOut:
      monthsLeft == null
        ? undefined
        : {
            measure: area,
            unit: "units",
            now: 100,
            changePerMonth: -1,
            slopePerMonth: 0,
            significant: false,
            line: "empty",
            gameMonthsLeft: monthsLeft,
            realMinutesLeft: monthsLeft / speed,
            level,
            maxLevel: "critical",
            state: "trend",
            basedOnMonths: 24,
            text: `${area} runs out`,
          },
  }
}

function vitals(rows: VitalsRow[], speedUsed = 1): Vitals {
  return {
    note: "",
    rows,
    verdict: "",
    foods: [],
    thresholds: { yellowMinutes: 60, redMinutes: 30, healthWatch: 5 },
    speed: Math.round(speedUsed),
    measuredSpeed: speedUsed,
    speedUsed,
    paused: false,
  }
}

const info = (isPaused = false, gameId = "game-1"): GameInfo => ({ date: "1-1-1", tick: 0, isPaused, speed: 1, gameId, sessionId: "s" })

/** The test clock in milliseconds; it keeps going across runs, like Date.now(). */
let clock = 1_000_000

/** Runs reads one after the other, `gapMs` apart (5 s by default), and gives the step of each. */
function run(reads: { v: Vitals; paused?: boolean; gapMs?: number }[], prefs: AlertPrefs = DEFAULT_PREFS, start?: AlertMemory) {
  let memory = start
  const steps = []
  for (const read of reads) {
    clock += read.gapMs ?? 5 * SECOND
    const step = stepAlerts(memory, read.v, info(read.paused), prefs, clock)
    memory = step.memory
    steps.push(step)
  }

  return { steps, memory: memory! }
}

test("first read is a baseline: red shows, nothing is loud", () => {
  const { steps } = run([{ v: vitals([row("FOOD", "critical", 20), row("POWER", "ok")]) }])
  assert.equal(steps[0].baseline, true)
  assert.deepEqual(steps[0].events.map((e) => [e.area, e.loud]), [["FOOD", false]])
})

test("a new game starts a new baseline", () => {
  const first = run([{ v: vitals([row("FOOD", "ok", 90)]) }])
  const step = stepAlerts(first.memory, vitals([row("FOOD", "critical", 20)]), info(false, "game-2"), DEFAULT_PREFS, (clock += 5 * SECOND))
  assert.equal(step.baseline, true)
  assert.equal(step.events[0].loud, false)
})

test("worse: yellow is quiet, red is loud", () => {
  const { steps } = run([
    { v: vitals([row("FOOD", "ok", 90)]) },
    { v: vitals([row("FOOD", "watch", 50)]) },
    { v: vitals([row("FOOD", "critical", 20)]) },
  ])
  assert.deepEqual(steps[1].events.map((e) => [e.kind, e.level, e.loud]), [["worse", "watch", false]])
  assert.deepEqual(steps[2].events.map((e) => [e.kind, e.level, e.loud]), [["worse", "critical", true]])
})

test("red sounds again only after repeatMinutes of play", () => {
  const prefs = { ...DEFAULT_PREFS, recoverMinutes: 0 }
  const { steps } = run(
    [
      { v: vitals([row("FOOD", "ok", 90)]) },
      { v: vitals([row("FOOD", "critical", 20)]) },
      { v: vitals([row("FOOD", "watch", 40)]), gapMs: MINUTE },
      { v: vitals([row("FOOD", "critical", 20)]), gapMs: MINUTE },
      { v: vitals([row("FOOD", "watch", 40)]), gapMs: MINUTE },
      { v: vitals([row("FOOD", "critical", 20)]), gapMs: 3 * MINUTE },
    ],
    prefs,
  )
  assert.equal(steps[1].events[0].loud, true)
  assert.equal(steps[3].events[0].loud, false, "2 play minutes after the first sound")
  assert.equal(steps[5].events[0].loud, true, "6 play minutes after the first sound")
})

test("recovered after recoverMinutes at a better level; back to red before that is a quiet new red", () => {
  const { steps } = run([
    { v: vitals([row("FOOD", "ok", 90)]) },
    { v: vitals([row("FOOD", "critical", 20)]) },
    { v: vitals([row("FOOD", "watch", 40)]), gapMs: MINUTE },
    { v: vitals([row("FOOD", "critical", 20)]), gapMs: 30 * SECOND },
    { v: vitals([row("FOOD", "watch", 40)]), gapMs: 30 * SECOND },
    { v: vitals([row("FOOD", "watch", 40)]), gapMs: MINUTE },
    { v: vitals([row("FOOD", "watch", 40)]), gapMs: MINUTE },
  ])
  assert.deepEqual(steps[2].events, [], "one minute better is not recovered yet")
  assert.deepEqual(steps[3].events.map((e) => [e.kind, e.level, e.loud]), [["worse", "critical", false]], "back to red: shown, no sound within repeatMinutes")
  assert.deepEqual(steps.slice(4, 6).flatMap((s) => s.events), [])
  assert.deepEqual(steps[6].events.map((e) => [e.kind, e.level, e.loud]), [["recovered", "watch", false]])
})

test("1x to 3x: worse because of the speed is a toast, never loud", () => {
  const { steps } = run([
    { v: vitals([row("FOOD", "ok", 70, 1)], 1) },
    { v: vitals([row("FOOD", "critical", 69, 3)], 3) },
  ])
  assert.deepEqual(steps[1].events.map((e) => [e.kind, e.level, e.loud]), [["speed", "critical", false]])
  assert.match(steps[1].events[0].text, /about 23 min left/)
})

test("3x to 1x: better because of the speed is never 'recovered'", () => {
  const { steps } = run([
    { v: vitals([row("FOOD", "ok", 70, 1)], 1) },
    { v: vitals([row("FOOD", "critical", 69, 3)], 3) },
    { v: vitals([row("FOOD", "ok", 68, 1)], 1) },
    { v: vitals([row("FOOD", "ok", 67, 1)], 1), gapMs: 5 * MINUTE },
  ])
  assert.deepEqual(steps.slice(2).flatMap((s) => s.events), [])
})

test("paused time is not play time, and paused reads are quiet", () => {
  const { steps, memory } = run([
    { v: vitals([row("FOOD", "ok", 90)]) },
    { v: vitals([row("FOOD", "critical", 20)]), paused: true, gapMs: 10 * MINUTE },
  ])
  assert.deepEqual(steps[1].events, [])
  assert.equal(memory.playSeconds, 0)
  assert.equal(memory.rows.FOOD.alerted, "critical", "the memory follows, so the unpause does not burst")
})

test("a background tab polled once a minute counts its play time", () => {
  const { memory } = run([
    { v: vitals([row("FOOD", "ok", 90)]) },
    { v: vitals([row("FOOD", "ok", 90)]), gapMs: MINUTE },
    { v: vitals([row("FOOD", "ok", 90)]), gapMs: MINUTE },
    { v: vitals([row("FOOD", "ok", 90)]), gapMs: 30 * MINUTE },
  ])
  assert.equal(memory.playSeconds, 60 + 60 + 120, "a gap over 2 minutes counts as 2")
})

test("a muted row never alerts", () => {
  const prefs = { ...DEFAULT_PREFS, muted: ["FOOD"] }
  const { steps } = run([{ v: vitals([row("FOOD", "ok", 90)]) }, { v: vitals([row("FOOD", "critical", 20)]) }], prefs)
  assert.deepEqual(steps[1].events, [])
})

test("a snoozed row is quiet until the snooze ends", () => {
  const first = run([{ v: vitals([row("FOOD", "ok", 90)]) }])
  const snoozed = snooze(first.memory, "FOOD", 2)
  const later = run(
    [
      { v: vitals([row("FOOD", "watch", 50)]), gapMs: MINUTE },
      { v: vitals([row("FOOD", "critical", 20)]), gapMs: 2 * MINUTE },
    ],
    DEFAULT_PREFS,
    snoozed,
  )
  assert.deepEqual(later.steps[0].events, [])
  assert.deepEqual(later.steps[1].events.map((e) => e.level), ["critical"])
})

test("bad stored data gives an empty store; old browser settings are ignored (they are the save's now)", () => {
  assert.deepEqual(parseStore(null), { memory: undefined, notices: [] })
  assert.deepEqual(parseStore("not json"), { memory: undefined, notices: [] })
  const partly = parseStore(JSON.stringify({ prefs: { volume: 7, redSound: false }, memory: { gameId: 3 } }))
  assert.equal("prefs" in partly, false, "the old settings are not read")
  assert.equal(partly.memory, undefined, "a bad memory is dropped")
})

test("notices: newest first, unread, capped, read all", () => {
  const event = (area: string) => ({ area, kind: "worse" as const, level: "critical" as const, loud: true, title: area, text: "" })
  let notices = addNotices([], [event("FOOD")], 1000)
  notices = addNotices(notices, [event("POWER"), event("WORKERS")], 2000)
  assert.deepEqual(notices.map((n) => [n.area, n.read]), [["WORKERS", false], ["POWER", false], ["FOOD", false]])
  assert.equal("loud" in notices[0], false)
  assert.deepEqual(readAll(notices).map((n) => n.read), [true, true, true])
  const many = addNotices([], Array.from({ length: MAX_NOTICES + 5 }, (_, i) => event(`A${i}`)), 3000)
  assert.equal(many.length, MAX_NOTICES)
})

test("stored notices survive, bad ones are dropped", () => {
  const good = { id: "1", at: 1, area: "FOOD", kind: "worse", level: "critical", title: "t", text: "x", read: false }
  const store = parseStore(JSON.stringify({ notices: [good, { id: 2 }] }))
  assert.deepEqual(store.notices, [good])
})

test("alerts off in the mod's settings: nothing is said; turning them on again says the rows red now", () => {
  const off = (v: Vitals): Vitals => ({ ...v, settings: { yellowMinutes: 60, redMinutes: 30, alertsEnabled: false } })
  const { steps } = run([
    { v: off(vitals([row("FOOD", "critical", 20)])) },
    { v: off(vitals([row("FOOD", "ok", 90), row("POWER", "ok")])) },
    { v: off(vitals([row("FOOD", "ok", 90), row("POWER", "critical", 10)])) },
    { v: vitals([row("FOOD", "ok", 90), row("POWER", "critical", 10)]) },
    { v: vitals([row("FOOD", "watch", 50), row("POWER", "critical", 10)]) },
  ], { ...DEFAULT_PREFS, recoverMinutes: 0 })
  assert.deepEqual(steps[0].events, [], "baseline red while off")
  assert.deepEqual(steps[1].events, [], "food back to normal while off")
  assert.deepEqual(steps[2].events, [], "power turned red while off")
  assert.deepEqual(steps[3].events.map((e) => [e.area, e.kind, e.level, e.loud]), [["POWER", "worse", "critical", true]], "on again: power is red now, said once")
  assert.deepEqual(steps[4].events.map((e) => [e.area, e.kind, e.level]), [["FOOD", "worse", "watch"]], "power not again, food is new")
  assert.equal(steps[2].memory.rows.POWER.alerted, "critical", "the memory followed while off")
})

test("alerts turned on while paused: the red rows are said when the game runs", () => {
  const off = (v: Vitals): Vitals => ({ ...v, settings: { yellowMinutes: 60, redMinutes: 30, alertsEnabled: false } })
  const { steps } = run([
    { v: off(vitals([row("POWER", "critical", 10)])) },
    { v: vitals([row("POWER", "critical", 10)]), paused: true },
    { v: vitals([row("POWER", "critical", 10)]) },
    { v: vitals([row("POWER", "critical", 10)]) },
  ])
  assert.deepEqual(steps[1].events, [], "on, but paused: quiet")
  assert.deepEqual(steps[2].events.map((e) => [e.area, e.level]), [["POWER", "critical"]], "running: said now")
  assert.deepEqual(steps[3].events, [], "once")
})

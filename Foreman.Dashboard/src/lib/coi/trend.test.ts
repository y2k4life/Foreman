// Checks the trend port against the shared cases that the C# reference (Foreman.Application Trends/Trend.cs) writes.
// Run with: npm test
import assert from "node:assert/strict"
import { readFileSync } from "node:fs"
import { test } from "node:test"

import { forecastOf, isRecent, minutesToEmpty, project, slopeCounts, trendOfFlows, warningMinutesToEmpty, type Trend } from "./trend.ts"

type Case = { name: string; made: number[]; used: number[]; stored: number[] | null; storedNow: number; expected?: Record<string, unknown> }

const TOLERANCE = 1e-6
const file = new URL("../../../../shared/trend-cases.json", import.meta.url)
const { cases } = JSON.parse(readFileSync(file, "utf8")) as { cases: Case[] }

/** Same fields and shape as TrendCasesTests.Result in C#. */
function result(t: Trend | null, storedNow: number): Record<string, unknown> {
  if (!t) return { none: true }
  return {
    n: t.n,
    changedMinutesAgo: t.changedMinutesAgo,
    changedSide: t.changedSide,
    mean: t.mean,
    slope: t.slope,
    slopeError: t.slopeError,
    slopeCounts: slopeCounts(t),
    rate: t.rate,
    batches: t.batches,
    loads: t.loads,
    project: project(t, 6),
    stockRate: t.stockRate,
    usesStock: t.usesStock,
    recent: isRecent(t),
    minutesToEmpty: minutesToEmpty(t, storedNow),
    warning: t.warning && { minutes: t.warning.minutes, what: t.warning.what, before: t.warning.before, after: t.warning.after, rate: t.warning.rate },
    warningMinutesToEmpty: warningMinutesToEmpty(t, storedNow),
  }
}

function compare(where: string, expected: unknown, actual: unknown, failures: string[]) {
  if (expected !== null && typeof expected === "object") {
    if (actual === null || typeof actual !== "object") {
      failures.push(`${where}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`)
      return
    }
    for (const [key, value] of Object.entries(expected)) compare(`${where}.${key}`, value, (actual as Record<string, unknown>)[key], failures)
  } else if (typeof expected === "number") {
    if (typeof actual !== "number" || Math.abs(actual - expected) > TOLERANCE * Math.max(1, Math.abs(expected))) {
      failures.push(`${where}: expected ${expected}, got ${JSON.stringify(actual)}`)
    }
  } else if (expected !== actual) {
    failures.push(`${where}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`)
  }
}

for (const c of cases) {
  test(c.name, () => {
    assert.ok(c.expected, "no expected values: run the C# tests once with UPDATE_TREND_CASES=1")
    const failures: string[] = []
    const actual = { ...result(trendOfFlows(c.made, c.used, c.stored), c.storedNow), forecastMade: forecastOf(c.made, 6) }
    compare(c.name, c.expected, actual, failures)
    assert.deepEqual(failures, [])
  })
}

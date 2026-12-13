// Alerts that reach the player: which vitals rows got worse or better since the last read, in play seconds.
//
// Pure logic, no browser: use-alerts.ts runs it on each /vitals answer and keeps the memory and the settings in
// localStorage; alert-watcher.tsx delivers the events (toast, sound, notification). Tested in alerts.test.ts.
// Every limit is in play seconds: real time while the game is not paused.
import { z } from "zod"

import type { GameInfo, Vitals, VitalsLevel, VitalsRow } from "./types.ts"

/** The localStorage key for settings and memory, per browser and dashboard address. */
export const STORE_KEY = "foreman.alerts.v1"

/** A poll gap longer than this (a sleeping laptop, a frozen tab) counts as this much play. */
const MAX_POLL_GAP_SECONDS = 120

/** The level moved but the game months left moved less than this: the speed did it, not the base. */
const SPEED_CAUSE_SHARE = 0.1

const RANK: Record<VitalsLevel, number> = { ok: 0, watch: 1, critical: 2 }
const LABEL: Record<VitalsLevel, string> = { ok: "OK", watch: "watch", critical: "critical" }

const flag = (value: boolean) => z.boolean().default(value).catch(value)
const count = (value: number, min: number, max: number) => z.number().min(min).max(max).default(value).catch(value)

/** Delivery settings, made from the save's mod settings by `prefsOf` (mod-settings.ts). */
export const alertPrefsSchema = z.object({
  /** Yellow: a quiet toast (the badge, tab title and favicon dot always show). */
  yellowToast: flag(false),
  /** Red: a toast that stays until closed. */
  redToast: flag(true),
  /** Red: a two-tone sound (needs one click on the page after each load). */
  redSound: flag(true),
  /** Red: a browser notification (needs the permission once). */
  redNotify: flag(true),
  /** Sound volume, 0 to 1. */
  volume: count(0.6, 0, 1),
  /** A level the speed changed (1x to 3x): a toast with the reason, never a sound. */
  speedToast: flag(true),
  /** A row back to a better level for recoverMinutes: a quiet toast. */
  recoveredToast: flag(true),
  /** A sound on the game's own critical notifications. */
  gameAlertSound: flag(false),
  /** No alerts while the game is paused; the memory still follows, so nothing piles up for the unpause. */
  quietWhenPaused: flag(true),
  /** The same row sounds again at most once in this many play minutes. */
  repeatMinutes: count(5, 1, 60),
  /** A row counts as recovered after this many play minutes at a better level (no flicker). */
  recoverMinutes: count(2, 0, 30),
  /** Rows (areas) that never alert. */
  muted: z.array(z.string()).default([]).catch([]),
})

export type AlertPrefs = z.infer<typeof alertPrefsSchema>

export const DEFAULT_PREFS: AlertPrefs = alertPrefsSchema.parse({})

const rowMemorySchema = z.object({
  alerted: z.enum(["ok", "watch", "critical"]),
  alertedAt: z.number(),
  /** The level on the last read, to see a row go back up to red while it is still remembered as red. */
  level: z.enum(["ok", "watch", "critical"]).optional(),
  loudAt: z.number().optional(),
  betterSince: z.number().optional(),
  monthsLeft: z.number().optional(),
  speedUsed: z.number(),
  snoozedUntil: z.number().optional(),
})

const alertMemorySchema = z.object({
  gameId: z.string(),
  playSeconds: z.number(),
  lastPoll: z.number(),
  rows: z.record(z.string(), rowMemorySchema),
  /** Alerts were off in the mod's settings (or turned on while quiet): the next read that may speak says every red row again. */
  off: z.boolean().optional(),
})

/** Notices kept for the bell, newest first. */
export const MAX_NOTICES = 50

const noticeSchema = z.object({
  id: z.string(),
  /** Date.now() when it came. */
  at: z.number(),
  area: z.string(),
  kind: z.enum(["worse", "speed", "recovered"]),
  level: z.enum(["ok", "watch", "critical"]),
  title: z.string(),
  text: z.string(),
  read: z.boolean(),
})

export type RowMemory = z.infer<typeof rowMemorySchema>
export type AlertMemory = z.infer<typeof alertMemorySchema>
/** One alert as the bell lists it: what popped up, when, and whether the bell was opened since. */
export type AlertNotice = z.infer<typeof noticeSchema>

/** What this browser keeps: the alert memory and the bell's list. The settings are the save's (mod settings). */
export type AlertStore = { memory?: AlertMemory; notices: AlertNotice[] }

/** What was stored, or the defaults when it is missing or not readable; a bad memory alone is dropped. */
export function parseStore(raw: string | null): AlertStore {
  let value: unknown
  try {
    value = raw ? JSON.parse(raw) : {}
  } catch {
    value = {}
  }

  const record = typeof value === "object" && value !== null ? (value as Record<string, unknown>) : {}
  const memory = alertMemorySchema.safeParse(record.memory)
  const notices = Array.isArray(record.notices) ? record.notices.flatMap((n) => {
    const notice = noticeSchema.safeParse(n)
    return notice.success ? [notice.data] : []
  }) : []
  return { memory: memory.success ? memory.data : undefined, notices }
}

/** The events as unread notices in front of the old ones, at most MAX_NOTICES. */
export function addNotices(notices: AlertNotice[], events: AlertEvent[], now: number): AlertNotice[] {
  const fresh = events.map((e, i) => ({ id: `${now}-${i}-${e.area}`, at: now, area: e.area, kind: e.kind, level: e.level, title: e.title, text: e.text, read: false }))
  return [...fresh.reverse(), ...notices].slice(0, MAX_NOTICES)
}

/**
 * A full bell for the demo (COI_MOCK=1): MAX_NOTICES notices, newest first, three minutes apart, the first ten unread,
 * every kind and level and some long texts, to see the list scroll and wrap.
 */
export function demoNotices(now: number): AlertNotice[] {
  const areas = ["POWER", "MAINTENANCE", "SUPPLIES", "WORKERS", "FOOD", "HEALTH", "UNITY", "HOUSING", "NEEDS", "WASTE"]
  const kinds: { kind: AlertNotice["kind"]; level: AlertNotice["level"] }[] = [
    { kind: "worse", level: "critical" },
    { kind: "worse", level: "watch" },
    { kind: "speed", level: "watch" },
    { kind: "recovered", level: "ok" },
  ]
  const texts = [
    "runs out in ~24 min at 1x",
    "Diesel 400, empty in ~41 min · Mechanical Parts 40, empty in ~13 min · Coal 4394, holds",
    "at 3x this row runs out in ~18 min; at 1x it is ~54 min",
    "",
  ]
  return Array.from({ length: MAX_NOTICES }, (_, i) => {
    const area = areas[i % areas.length]
    const { kind, level } = kinds[i % kinds.length]
    const title = kind === "recovered" ? `${areaTitle(area)} back to normal` : `${areaTitle(area)} is ${level === "critical" ? "critical" : "watch"}`
    return { id: `demo-${i}`, at: now - i * 3 * 60_000, area, kind, level, title, text: texts[i % texts.length], read: i >= 10 }
  })
}

/** All notices read (the bell was opened). */
export const readAll = (notices: AlertNotice[]): AlertNotice[] => notices.map((n) => (n.read ? n : { ...n, read: true }))

/**
 * `worse`: the row's level went up (red is loud: sound and notification, at most once per repeatMinutes);
 * `speed`: it went up because the speed changed, not the base (a toast with the reason, never loud);
 * `recovered`: it stayed at a better level for recoverMinutes (quiet).
 */
export type AlertKind = "worse" | "speed" | "recovered"

export type AlertEvent = {
  area: string
  kind: AlertKind
  level: VitalsLevel
  /** Sound and notification (red, not repeated within repeatMinutes, not the baseline, not the speed). */
  loud: boolean
  title: string
  text: string
}

export type AlertStep = {
  memory: AlertMemory
  events: AlertEvent[]
  /** The first read of this game in this browser: what is red shows, nothing sounds. */
  baseline: boolean
}

export const areaTitle = (area: string) => area.charAt(0) + area.slice(1).toLowerCase()

const speedText = (speed: number) => `${Math.round(speed * 10) / 10}x`

function rowText(row: VitalsRow): string {
  return row.runOut && row.runOut.level === row.level ? row.runOut.text : row.why
}

function memoryOf(row: VitalsRow, vitals: Vitals, alertedAt: number): RowMemory {
  return {
    alerted: row.level,
    alertedAt,
    level: row.level,
    monthsLeft: row.runOut?.gameMonthsLeft ?? undefined,
    speedUsed: vitals.speedUsed,
  }
}

/** The level moved only because the speed moved: game months left about the same, the speed different. */
function causedBySpeed(row: VitalsRow, memory: RowMemory, vitals: Vitals): boolean {
  const before = memory.monthsLeft
  const now = row.runOut?.gameMonthsLeft
  if (before == null || now == null || before <= 0 || memory.speedUsed === vitals.speedUsed) {
    return false
  }

  return Math.abs(now - before) / before < SPEED_CAUSE_SHARE
}

/**
 * One read of /vitals against what this browser remembers of the game. `now` is Date.now() in milliseconds: play
 * time is the real time between reads while the game was not paused, so a background tab polled once a minute still
 * counts right. Alerts turned off in the mod's settings (`settings.alertsEnabled`, per save) make every row silent
 * while the memory follows the rows; turning them on again says each row that is red at that moment once (a row
 * that went bad and recovered while off says nothing).
 */
export function stepAlerts(memory: AlertMemory | undefined, vitals: Vitals, info: GameInfo, prefs: AlertPrefs, now: number): AlertStep {
  const off = vitals.settings?.alertsEnabled === false
  if (!memory || memory.gameId !== info.gameId) {
    const rows: Record<string, RowMemory> = {}
    const events: AlertEvent[] = []
    for (const row of vitals.rows) {
      rows[row.area] = memoryOf(row, vitals, 0)
      if (row.level === "critical" && !prefs.muted.includes(row.area) && !off) {
        events.push({ area: row.area, kind: "worse", level: row.level, loud: false, title: `${areaTitle(row.area)} is critical`, text: rowText(row) })
      }
    }

    return { memory: { gameId: info.gameId, playSeconds: 0, lastPoll: now, rows, off }, events, baseline: true }
  }

  const gap = Math.min(Math.max(0, (now - memory.lastPoll) / 1000), MAX_POLL_GAP_SECONDS)
  const play = memory.playSeconds + (info.isPaused ? 0 : gap)
  const quiet = (info.isPaused && prefs.quietWhenPaused) || off
  // Alerts turned on again while the game is paused (quiet): the red rows are still owed, said when it runs.
  const backOn = memory.off === true && !quiet
  const owed = off || (memory.off === true && quiet)
  const rows: Record<string, RowMemory> = { ...memory.rows }
  const events: AlertEvent[] = []

  for (const row of vitals.rows) {
    const before = rows[row.area]
    if (!before) {
      rows[row.area] = memoryOf(row, vitals, play)
      continue
    }

    const silent = quiet || prefs.muted.includes(row.area) || (before.snoozedUntil != null && before.snoozedUntil > play)
    const next: RowMemory = {
      ...before,
      monthsLeft: row.runOut?.gameMonthsLeft ?? undefined,
      speedUsed: vitals.speedUsed,
      level: row.level,
      snoozedUntil: before.snoozedUntil != null && before.snoozedUntil > play ? before.snoozedUntil : undefined,
    }
    const speed = causedBySpeed(row, before, vitals)

    if (RANK[row.level] > RANK[before.alerted]) {
      next.alerted = row.level
      next.alertedAt = play
      next.betterSince = undefined
      if (!silent) {
        if (speed) {
          const left = row.runOut?.realMinutesLeft
          events.push({
            area: row.area,
            kind: "speed",
            level: row.level,
            loud: false,
            title: `${areaTitle(row.area)} now ${LABEL[row.level]} at ${speedText(vitals.speedUsed)}`,
            text: `The game runs faster, so the same stock lasts fewer real minutes${left != null ? `: about ${Math.round(left)} min left` : ""}.`,
          })
        } else {
          const loud = row.level === "critical" && (before.loudAt == null || play - before.loudAt >= prefs.repeatMinutes * 60)
          if (loud) {
            next.loudAt = play
          }

          events.push({ area: row.area, kind: "worse", level: row.level, loud, title: `${areaTitle(row.area)} is ${LABEL[row.level]}`, text: rowText(row) })
        }
      }
    } else if (RANK[row.level] < RANK[before.alerted]) {
      if (speed) {
        // Slower speed, more real minutes: follow quietly, never "recovered".
        next.alerted = row.level
        next.alertedAt = play
        next.betterSince = undefined
      } else {
        next.betterSince = before.betterSince ?? play
        if (play - next.betterSince >= prefs.recoverMinutes * 60) {
          next.alerted = row.level
          next.alertedAt = play
          next.betterSince = undefined
          if (!silent) {
            events.push({ area: row.area, kind: "recovered", level: row.level, loud: false, title: `${areaTitle(row.area)} back to ${LABEL[row.level]}`, text: row.why })
          }
        }
      }
    } else if (backOn && row.level === "critical" && !silent) {
      // Alerts just turned on again: a row still red is said once more, as if it turned red now.
      next.betterSince = undefined
      next.alertedAt = play
      const loud = before.loudAt == null || play - before.loudAt >= prefs.repeatMinutes * 60
      if (loud) {
        next.loudAt = play
      }

      events.push({ area: row.area, kind: "worse", level: row.level, loud, title: `${areaTitle(row.area)} is ${LABEL[row.level]}`, text: rowText(row) })
    } else {
      next.betterSince = undefined
      // Back up to red before it counted as better (red, yellow, red): still a new red to show. The sound and the
      // notification keep their own limit (repeatMinutes).
      const backToRed = row.level === "critical" && before.level != null && before.level !== "critical"
      if (backToRed && !silent && !speed) {
        next.alertedAt = play
        const loud = before.loudAt == null || play - before.loudAt >= prefs.repeatMinutes * 60
        if (loud) {
          next.loudAt = play
        }

        events.push({ area: row.area, kind: "worse", level: row.level, loud, title: `${areaTitle(row.area)} is ${LABEL[row.level]}`, text: rowText(row) })
      }
    }

    rows[row.area] = next
  }

  return { memory: { ...memory, playSeconds: play, lastPoll: now, rows, off: owed }, events, baseline: false }
}

/** Silences a row for `minutes` of play. */
export function snooze(memory: AlertMemory, area: string, minutes: number): AlertMemory {
  const row = memory.rows[area]
  if (!row) {
    return memory
  }

  return { ...memory, rows: { ...memory.rows, [area]: { ...row, snoozedUntil: memory.playSeconds + minutes * 60 } } }
}

/** Rows at watch and at critical, for the badge, the tab title and the favicon dot. */
export function levelCounts(vitals: Vitals | undefined): { watch: number; critical: number } {
  const rows = vitals?.rows ?? []
  return { watch: rows.filter((r) => r.level === "watch").length, critical: rows.filter((r) => r.level === "critical").length }
}

"use client"

import * as React from "react"

import { toast } from "sonner"

import { postModSettings, useGameInfo, useModSettings, useVitals } from "@/hooks/use-coi"
import {
  addNotices,
  demoNotices,
  levelCounts,
  parseStore,
  readAll,
  snooze as snoozeRow,
  stepAlerts,
  STORE_KEY,
  type AlertEvent,
  type AlertMemory,
  type AlertNotice,
  type AlertPrefs,
  type AlertStore,
} from "@/lib/coi/alerts"
import { prefsOf, saveSettingsOf, withMuted } from "@/lib/coi/mod-settings"

/** Only the tab holding this lock plays sounds and sends notifications; the others show badges and toasts. */
const SPEAKER_LOCK = "foreman-alerts"

/** The speaking tab passes its events to the other tabs, so every open tab shows the same toasts. */
const CHANNEL = "foreman-alerts"

export type NotifyPermission = NotificationPermission | "unsupported"

export type AlertsState = {
  /** The save's alert settings (mod settings), the defaults until the game answers. */
  prefs: AlertPrefs
  memory: AlertMemory | undefined
  /** What the bell lists, newest first. */
  notices: AlertNotice[]
  unread: number
  markAllRead: () => void
  clearNotices: () => void
  /** Demo only (COI_MOCK=1): fills the bell with MAX_NOTICES notices, to see the list scroll. */
  fillDemo: () => void
  /** Forgets the rows and the list: the next answer is a new baseline. Keeps the settings. */
  startOver: () => void
  /** The red alert now: sound and a notification, whatever the settings. */
  test: () => void
  /** Silences a row for this many play minutes. */
  snooze: (area: string, minutes: number) => void
  setMuted: (area: string, muted: boolean) => void
  /** This tab holds the lock: it plays the sound and sends the notifications. */
  speaking: boolean
  /** The page was clicked once since it loaded, so sound can play. */
  soundReady: boolean
  permission: NotifyPermission
  /** The one click browsers need: unlocks sound and asks for notifications. */
  enable: () => Promise<void>
  counts: { watch: number; critical: number }
  /** Alerts are off for this save in the mod's settings: nothing is delivered, in any browser. */
  alertsOff: boolean
  /** Plays the alert sound now (the speaking tab, sound unlocked). */
  playSound: (volume?: number) => void
}

export const AlertsContext = React.createContext<AlertsState | null>(null)

/** The alerts state, from the AlertWatcher in the page frame. */
export function useAlertsState(): AlertsState {
  const state = React.useContext(AlertsContext)
  if (!state) {
    throw new Error("useAlertsState needs the AlertWatcher in DashboardShell")
  }

  return state
}

// The memory and the bell's list live in localStorage (the settings are the save's), read through useSyncExternalStore: other tabs' changes arrive as
// "storage" events, this tab's own writes notify the listeners directly.
const SERVER_STORE: AlertStore = { notices: [] }
const listeners = new Set<() => void>()
let cachedRaw: string | null | undefined
let cachedStore: AlertStore = SERVER_STORE
/** This page's copy when localStorage cannot be written (full or blocked). */
let fallbackRaw: string | null = null

function rawStore(): string | null {
  try {
    return window.localStorage.getItem(STORE_KEY) ?? fallbackRaw
  } catch {
    return fallbackRaw
  }
}

function readStore(): AlertStore {
  const raw = rawStore()
  if (raw !== cachedRaw) {
    cachedRaw = raw
    cachedStore = parseStore(raw)
  }

  return cachedStore
}

function writeStore(store: AlertStore) {
  const raw = JSON.stringify(store)
  fallbackRaw = raw
  try {
    window.localStorage.setItem(STORE_KEY, raw)
  } catch {
    // Storage full or blocked: alerts still work for this page.
  }

  listeners.forEach((listener) => listener())
}

function subscribeStore(listener: () => void) {
  listeners.add(listener)
  const onStorage = (event: StorageEvent) => {
    if (event.key === STORE_KEY) {
      listener()
    }
  }

  window.addEventListener("storage", onStorage)
  return () => {
    listeners.delete(listener)
    window.removeEventListener("storage", onStorage)
  }
}

const noSubscribe = () => () => {}
const notificationPermission = (): NotifyPermission => (typeof Notification === "undefined" ? "unsupported" : Notification.permission)

/** Two short tones made in code, no sound file. */
function playTones(context: AudioContext, volume: number) {
  const start = context.currentTime
  for (const [offset, frequency] of [
    [0, 880],
    [0.22, 660],
  ] as const) {
    const oscillator = context.createOscillator()
    const gain = context.createGain()
    oscillator.type = "sine"
    oscillator.frequency.value = frequency
    gain.gain.setValueAtTime(0, start + offset)
    gain.gain.linearRampToValueAtTime(volume, start + offset + 0.02)
    gain.gain.exponentialRampToValueAtTime(0.0001, start + offset + 0.2)
    oscillator.connect(gain).connect(context.destination)
    oscillator.start(start + offset)
    oscillator.stop(start + offset + 0.21)
  }
}

/**
 * Runs the alert logic once per new /vitals answer in the speaking tab, keeps the settings and memory in
 * localStorage, and hands each event to `deliver` (toasts in every tab; sound and notification only when `speaking`).
 */
export function useAlertsEngine(deliver: (event: AlertEvent, speaking: boolean) => void): AlertsState {
  const vitals = useVitals()
  const modSettings = useModSettings()
  const save = React.useMemo(() => saveSettingsOf(modSettings.data?.settings), [modSettings.data])
  const prefs = React.useMemo(() => prefsOf(save), [save])
  const prefsRef = React.useRef(prefs)
  const info = useGameInfo()
  const store = React.useSyncExternalStore(subscribeStore, readStore, () => SERVER_STORE)
  const noLocks = React.useSyncExternalStore(noSubscribe, () => !navigator.locks, () => false)
  const browserPermission = React.useSyncExternalStore(noSubscribe, notificationPermission, () => "unsupported" as const)
  const [lockHeld, setLockHeld] = React.useState(false)
  const [soundReady, setSoundReady] = React.useState(false)
  const [askedPermission, setAskedPermission] = React.useState<NotifyPermission | null>(null)
  const speaking = noLocks || lockHeld
  const permission = askedPermission ?? browserPermission
  const audio = React.useRef<AudioContext | null>(null)
  const channel = React.useRef<BroadcastChannel | null>(null)
  const deliverRef = React.useRef(deliver)
  const speakingRef = React.useRef(false)

  React.useEffect(() => {
    deliverRef.current = deliver
  }, [deliver])

  React.useEffect(() => {
    prefsRef.current = prefs
  }, [prefs])

  // Browsers allow sound only after the person clicks or types on the page, once per load: the first click or key
  // anywhere on the dashboard turns it on, so the Settings button is not needed after every reload. Notifications are
  // not asked here: that is a browser prompt, only from the button.
  React.useEffect(() => {
    if (typeof AudioContext === "undefined") {
      return
    }

    const unlock = () => {
      audio.current ??= new AudioContext()
      void audio.current.resume().then(() => {
        if (audio.current?.state === "running") {
          setSoundReady(true)
          window.removeEventListener("pointerdown", unlock)
          window.removeEventListener("keydown", unlock)
        }
      })
    }

    window.addEventListener("pointerdown", unlock)
    window.addEventListener("keydown", unlock)
    return () => {
      window.removeEventListener("pointerdown", unlock)
      window.removeEventListener("keydown", unlock)
    }
  }, [])

  // One tab speaks: the lock is held until the tab closes, then the next tab gets it.
  React.useEffect(() => {
    const locks = navigator.locks
    if (!locks) {
      return
    }

    const controller = new AbortController()
    let release: (() => void) | undefined
    let disposed = false
    locks
      .request(SPEAKER_LOCK, { signal: controller.signal }, () => {
        // Granted after this effect was cleaned up (a remount raced the lock): give it back at once, or no tab speaks.
        if (disposed) {
          return undefined
        }

        setLockHeld(true)
        return new Promise<void>((resolve) => {
          release = resolve
        })
      })
      .catch(() => {
        // Aborted on unmount before the lock came.
      })

    return () => {
      disposed = true
      controller.abort()
      release?.()
    }
  }, [])

  React.useEffect(() => {
    speakingRef.current = speaking
  }, [speaking])

  // Events from the speaking tab, shown here as toasts.
  React.useEffect(() => {
    if (typeof BroadcastChannel === "undefined") {
      return
    }

    const bc = new BroadcastChannel(CHANNEL)
    channel.current = bc
    bc.onmessage = (message: MessageEvent<AlertEvent>) => {
      if (!speakingRef.current) {
        deliverRef.current(message.data, false)
      }
    }

    return () => {
      bc.close()
      channel.current = null
    }
  }, [])

  // Once per new /vitals answer, in the speaking tab only.
  React.useEffect(() => {
    if (!speaking || !vitals.data || !info.data) {
      return
    }

    const current = readStore()
    const step = stepAlerts(current.memory, vitals.data, info.data, prefsRef.current, Date.now())
    writeStore({ ...current, memory: step.memory, notices: addNotices(current.notices, step.events, Date.now()) })
    for (const event of step.events) {
      deliverRef.current(event, true)
      channel.current?.postMessage(event)
    }
    // A new answer is a new object; the game info only matters with it.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [vitals.data, speaking])

  const update = React.useCallback((change: (store: AlertStore) => AlertStore) => writeStore(change(readStore())), [])

  const markAllRead = React.useCallback(() => update((s) => (s.notices.some((n) => !n.read) ? { ...s, notices: readAll(s.notices) } : s)), [update])
  const clearNotices = React.useCallback(() => update((s) => ({ ...s, notices: [] })), [update])
  const fillDemo = React.useCallback(() => update((s) => ({ ...s, notices: demoNotices(Date.now()) })), [update])
  const startOver = React.useCallback(() => update(() => ({ notices: [] })), [update])

  const snooze = React.useCallback(
    (area: string, minutes: number) => update((s) => (s.memory ? { ...s, memory: snoozeRow(s.memory, area, minutes) } : s)),
    [update],
  )

  // Muting is a setting of the save: saved in the game at once, so every browser and the Settings page follow.
  const setMuted = React.useCallback(
    (area: string, muted: boolean) => {
      postModSettings({ mutedRows: withMuted(save.mutedRows, area, muted) }).catch((e: unknown) =>
        toast.error("Could not save the muted rows", { description: e instanceof Error ? e.message : undefined }),
      )
    },
    [save.mutedRows],
  )

  const enable = React.useCallback(async () => {
    if (typeof AudioContext !== "undefined") {
      audio.current ??= new AudioContext()
      await audio.current.resume()
      setSoundReady(audio.current.state === "running")
    }

    if (typeof Notification !== "undefined" && Notification.permission === "default") {
      setAskedPermission(await Notification.requestPermission())
    }
  }, [])

  const playSound = React.useCallback(
    (volume?: number) => {
      if (audio.current?.state === "running") {
        playTones(audio.current, volume ?? prefs.volume)
      }
    },
    [prefs.volume],
  )

  const test = React.useCallback(() => {
    playSound()
    if (typeof Notification !== "undefined" && Notification.permission === "granted") {
      new Notification("Foreman: test alert", { body: "This is how a red alert looks.", tag: "foreman-test" })
    }
  }, [playSound])

  const counts = React.useMemo(() => levelCounts(vitals.data), [vitals.data])

  return {
    prefs,
    memory: store.memory,
    notices: store.notices,
    unread: store.notices.filter((n) => !n.read).length,
    markAllRead,
    clearNotices,
    fillDemo,
    startOver,
    test,
    snooze,
    setMuted,
    speaking,
    soundReady,
    permission,
    enable,
    counts,
    alertsOff: vitals.data?.settings?.alertsEnabled === false,
    playSound,
  }
}

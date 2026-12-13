"use client"

import * as React from "react"
import { usePathname, useRouter } from "next/navigation"
import { GaugeIcon } from "lucide-react"
import { toast } from "sonner"

import { Toaster } from "@/components/ui/sonner"
import { useAlerts as useGameAlerts } from "@/hooks/use-coi"
import { AlertsContext, useAlertsEngine, type AlertsState } from "@/hooks/use-alerts"
import type { AlertEvent } from "@/lib/coi/alerts"

const TITLE_COUNT = /^\(\d+\)\s/

/**
 * Alerts that reach the player, once in the page frame: runs the alert logic on every /vitals answer and delivers
 * what it finds. Red: a toast that stays (with "Open Vitals"), a sound and a browser notification; yellow: the badge,
 * the tab title and a dot on the tab icon; the speed: a toast with the reason. Sound and notifications come only from
 * the speaking tab.
 */
export function AlertWatcher({ children }: { children: React.ReactNode }) {
  const router = useRouter()
  const pathname = usePathname()
  const stateRef = React.useRef<AlertsState | null>(null)

  const deliver = React.useCallback(
    (event: AlertEvent, speaking: boolean) => {
      const state = stateRef.current
      if (!state) {
        return
      }

      const { prefs } = state
      const openVitals = { label: "Open Vitals", onClick: () => router.push("/vitals") }
      // One pop-up per row at a time: the newest alert of a row replaces the row's pop-up still open, whatever its
      // kind, so nothing piles up (timers pause while the tab is hidden, behind the game). Red, which stays until
      // closed, has its own id: sonner keeps a pop-up's time left when it is updated, so a red turned into a yellow
      // would never go. A new pop-up of one kind closes the row's pop-up of the other.
      const rowToast = (sticky: boolean): string => {
        toast.dismiss(sticky ? `alert-${event.area}` : `alert-${event.area}-critical`)
        return sticky ? `alert-${event.area}-critical` : `alert-${event.area}`
      }

      if (event.kind === "speed") {
        if (prefs.speedToast) {
          // The level the speed moved the row to, in its colour (yellow bar and gauge for watch), as the bell lists it.
          const show = event.level === "critical" ? toast.error : event.level === "watch" ? toast.warning : toast.info
          const color = event.level === "critical" ? "text-status-critical" : event.level === "watch" ? "text-status-warning" : "text-primary"
          show(event.title, { id: rowToast(false), description: event.text, action: openVitals, icon: <GaugeIcon className={`size-4 ${color}`} /> })
        }

        return
      }

      if (event.kind === "recovered") {
        if (prefs.recoveredToast) {
          toast.success(event.title, { id: rowToast(false), description: event.text })
        } else {
          // Back to normal: the row's red pop-up has nothing left to say.
          toast.dismiss(`alert-${event.area}-critical`)
        }

        return
      }

      if (event.level === "critical") {
        if (prefs.redToast) {
          toast.error(event.title, { id: rowToast(true), description: event.text, duration: Infinity, action: openVitals })
        }

        if (speaking && event.loud && prefs.redSound) {
          state.playSound()
        }

        if (speaking && event.loud && prefs.redNotify && typeof Notification !== "undefined" && Notification.permission === "granted") {
          const notification = new Notification(`Foreman: ${event.title}`, { body: event.text, tag: `${event.area}-${Date.now()}` })
          notification.onclick = () => {
            window.focus()
            router.push("/vitals")
            notification.close()
          }
        }

        return
      }

      if (event.level === "watch" && prefs.yellowToast) {
        toast.warning(event.title, { id: rowToast(false), description: event.text, action: openVitals })
      }
    },
    [router],
  )

  const state = useAlertsEngine(deliver)
  React.useEffect(() => {
    stateRef.current = state
  }, [state])

  // Alerts turned off for this save: the row pop-ups still open close too (red ones stay until closed otherwise).
  const rowAreas = Object.keys(state.memory?.rows ?? {}).join(",")
  React.useEffect(() => {
    if (!state.alertsOff) {
      return
    }

    for (const area of rowAreas.split(",").filter((a) => a.length > 0)) {
      toast.dismiss(`alert-${area}`)
      toast.dismiss(`alert-${area}-critical`)
    }
  }, [state.alertsOff, rowAreas])

  useTabTitle(state.counts.watch + state.counts.critical, pathname)
  useFaviconDot(state.counts.critical > 0 ? "critical" : state.counts.watch > 0 ? "watch" : null)
  useGameAlertSound(state)

  return (
    <AlertsContext.Provider value={state}>
      {children}
      <Toaster
        position="bottom-right"
        // Every pop-up can be closed: red stays until closed, the others also go on their own.
        closeButton
        toastOptions={{
          // The icon and a bar on the left in the Vitals colors; the text stays readable on the popover background.
          classNames: {
            error: "border-l-4! border-l-status-critical!",
            warning: "border-l-4! border-l-status-warning!",
            success: "border-l-4! border-l-status-good!",
            info: "border-l-4! border-l-primary!",
          },
        }}
      />
    </AlertsContext.Provider>
  )
}

/** "(3) Vitals · Foreman": the rows at watch or critical, in front of the page's own title. */
function useTabTitle(count: number, pathname: string) {
  React.useEffect(() => {
    const apply = () => {
      const base = document.title.replace(TITLE_COUNT, "")
      const next = count > 0 ? `(${count}) ${base}` : base
      if (document.title !== next) {
        document.title = next
      }
    }

    apply()
    // Next sets the page title after navigation: put the count back when it does.
    const titleElement = document.querySelector("title")
    const observer = titleElement ? new MutationObserver(apply) : null
    if (titleElement) {
      observer?.observe(titleElement, { childList: true })
    }

    return () => observer?.disconnect()
  }, [count, pathname])
}

const DOT_COLORS = { watch: "#eab308", critical: "#ef4444" } as const

/** A yellow or red dot on the tab icon, drawn over the page's own icon. */
function useFaviconDot(level: keyof typeof DOT_COLORS | null) {
  const original = React.useRef<string | null>(null)

  React.useEffect(() => {
    const link = document.querySelector<HTMLLinkElement>("link[rel~='icon']")
    if (!link) {
      return
    }

    original.current ??= link.href
    if (!level) {
      link.href = original.current
      return
    }

    let cancelled = false
    const image = new Image()
    image.onload = () => {
      if (cancelled) {
        return
      }

      const size = 32
      const canvas = document.createElement("canvas")
      canvas.width = size
      canvas.height = size
      const context = canvas.getContext("2d")
      if (!context) {
        return
      }

      context.drawImage(image, 0, 0, size, size)
      context.beginPath()
      context.arc(size - 8, size - 8, 7, 0, 2 * Math.PI)
      context.fillStyle = DOT_COLORS[level]
      context.fill()
      context.lineWidth = 2
      context.strokeStyle = "#ffffff"
      context.stroke()
      link.href = canvas.toDataURL("image/png")
    }
    image.src = original.current

    return () => {
      cancelled = true
    }
  }, [level])
}

/** Optional (off by default): the sound when the game shows a new critical notification of its own. */
function useGameAlertSound(state: AlertsState) {
  const { data } = useGameAlerts()
  const seen = React.useRef<Set<string> | null>(null)

  React.useEffect(() => {
    if (!data) {
      return
    }

    const critical = data.alerts.filter((a) => a.style === "Critical" && !a.suppressed).map((a) => `${a.kind}|${a.entityId ?? a.about ?? ""}`)
    const fresh = seen.current ? critical.filter((key) => !seen.current!.has(key)) : []
    seen.current = new Set(critical)
    if (fresh.length > 0 && state.prefs.gameAlertSound && state.speaking && !state.alertsOff) {
      state.playSound()
    }
  }, [data, state])
}

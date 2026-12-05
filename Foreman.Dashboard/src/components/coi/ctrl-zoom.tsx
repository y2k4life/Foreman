"use client"

import { useEffect, useState, useSyncExternalStore, type RefObject } from "react"

import { cn } from "@/lib/utils"

const HINT_MS = 1200

/**
 * Makes a map zoom only with Ctrl + wheel (⌘ + wheel on a Mac), as web maps do, so a plain wheel scrolls the page
 * past it. A trackpad pinch arrives as Ctrl + wheel, so it zooms too. A plain wheel is stopped on its way down to
 * the map (capture phase) and never reaches deck.gl; Ctrl + wheel goes on to deck.gl, with the browser's own page
 * zoom prevented. Returns whether to show the "use Ctrl + scroll" hint.
 */
export function useCtrlZoom(box: RefObject<HTMLElement | null>): boolean {
  const [hint, setHint] = useState(false)

  useEffect(() => {
    const element = box.current
    if (!element) return
    let timer: number | undefined
    const onWheel = (event: WheelEvent) => {
      if (event.ctrlKey || event.metaKey) {
        event.preventDefault()
        setHint(false)
        return
      }
      event.stopPropagation()
      setHint(true)
      window.clearTimeout(timer)
      timer = window.setTimeout(() => setHint(false), HINT_MS)
    }
    element.addEventListener("wheel", onWheel, { capture: true, passive: false })
    return () => {
      element.removeEventListener("wheel", onWheel, { capture: true })
      window.clearTimeout(timer)
    }
  }, [box])

  return hint
}

// The platform never changes while the page is open.
const noChanges = () => () => {}

/** The overlay that says how to zoom; place it inside the map's (relative) box. */
export function CtrlZoomHint({ show }: { show: boolean }) {
  const mac = useSyncExternalStore(
    noChanges,
    () => /Mac|iPhone|iPad/.test(navigator.userAgent),
    () => false,
  )
  return (
    <div
      aria-hidden
      className={cn(
        "pointer-events-none absolute inset-0 z-10 flex items-center justify-center bg-background/60 text-sm font-medium transition-opacity duration-300",
        show ? "opacity-100" : "opacity-0",
      )}
    >
      Use {mac ? "⌘" : "Ctrl"} + scroll to zoom the map
    </div>
  )
}

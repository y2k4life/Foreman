"use client"

import { useSyncExternalStore } from "react"

import { SidebarProvider } from "@/components/ui/sidebar"

// The menu folded to icons or open, remembered in this browser. The sidebar's own cookie is never read back: the game
// serves the dashboard as a static export, with no server to read it.
const SIDEBAR_KEY = "foreman.sidebar.v1"
const SIDEBAR_EVENT = "foreman-sidebar"

function subscribe(onChange: () => void) {
  window.addEventListener("storage", onChange)
  window.addEventListener(SIDEBAR_EVENT, onChange)
  return () => {
    window.removeEventListener("storage", onChange)
    window.removeEventListener(SIDEBAR_EVENT, onChange)
  }
}

function readOpen(): boolean {
  try {
    return window.localStorage.getItem(SIDEBAR_KEY) !== "folded"
  } catch {
    return true
  }
}

function writeOpen(open: boolean) {
  try {
    window.localStorage.setItem(SIDEBAR_KEY, open ? "open" : "folded")
  } catch {
    // Storage blocked: the choice lasts until the page reloads.
  }
  window.dispatchEvent(new Event(SIDEBAR_EVENT))
}

/** The sidebar provider with its open state kept in localStorage (every tab and reload the same). */
export function RememberedSidebarProvider(props: Omit<React.ComponentProps<typeof SidebarProvider>, "open" | "onOpenChange" | "defaultOpen">) {
  const open = useSyncExternalStore(subscribe, readOpen, () => true)
  return <SidebarProvider open={open} onOpenChange={writeOpen} {...props} />
}

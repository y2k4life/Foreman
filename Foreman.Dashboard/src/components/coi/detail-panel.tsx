"use client"

import { createContext, Suspense, useCallback, useContext, useMemo, useState, type ReactNode } from "react"
import { usePathname, useRouter, useSearchParams } from "next/navigation"
import { ArrowLeftIcon, ChevronRightIcon } from "lucide-react"

import { Button } from "@/components/ui/button"
import { Sheet, SheetContent } from "@/components/ui/sheet"
import { useNames } from "@/hooks/use-coi"
import { crumbsOf, itemOfParam, PANEL_PARAM, panelKey, trailForParam, type PanelItem } from "@/lib/coi/panel-trail"

import { MachinePanel } from "./machine-panel"
import { ProductPanel } from "./product-sheet"
import { StorageGroupPanel } from "./storage-group-panel"
import { StoragePanel } from "./storage-panel"

type PanelApi = {
  /** Opens a thing in the panel (from a page, or one step further inside it). */
  open: (item: PanelItem) => void
  /** Closes the panel. */
  close: () => void
  /** The items last opened, by key, so a step keeps the name and numbers the link had, not only what the URL says. */
  known: Map<string, PanelItem>
}

const PanelContext = createContext<PanelApi | null>(null)

/** Opens machines, products and storages in the one side panel. */
export function usePanel(): Pick<PanelApi, "open"> {
  const api = useContext(PanelContext)
  if (!api) throw new Error("usePanel needs a DetailPanelProvider above it")
  return api
}

/**
 * One side panel for every machine, product and storage, over whatever page is open. A link inside replaces what it
 * shows (never a panel on a panel), and the trail at the top says how the player got there and takes them back.
 * The open panel is in the URL (`?panel=<key>`, on any page), so each step is a history entry: the browser's Back
 * does what ← does, and a link or a reload opens it. The page behind keeps its place.
 */
export function DetailPanelProvider({ children }: { children: ReactNode }) {
  const router = useRouter()
  const pathname = usePathname()
  // One map for the provider's life, filled by open(); never replaced, so it needs no state updates.
  const [known] = useState(() => new Map<string, PanelItem>())
  // The URL of this page with the panel set or cleared, keeping the page's own parameters (the map's ?select=).
  const navigate = useCallback(
    (key: string | null) => {
      const params = new URLSearchParams(window.location.search)
      if (key) params.set(PANEL_PARAM, key)
      else params.delete(PANEL_PARAM)
      const query = params.toString()
      router.push(query ? `${pathname}?${query}` : pathname, { scroll: false })
    },
    [router, pathname],
  )
  const open = useCallback(
    (item: PanelItem) => {
      known.set(panelKey(item), item)
      navigate(panelKey(item))
    },
    [navigate, known],
  )
  const close = useCallback(() => navigate(null), [navigate])
  const api = useMemo(() => ({ open, close, known }), [open, close, known])
  return (
    <PanelContext.Provider value={api}>
      {children}
      {/* Reading the URL's parameters needs a Suspense boundary in a static export; only the panel waits on it. */}
      <Suspense fallback={null}>
        <PanelSheet />
      </Suspense>
    </PanelContext.Provider>
  )
}

/** The panel itself, following `?panel=`: a new page starts a fresh trail, the same page moves along it. */
function PanelSheet() {
  const api = useContext(PanelContext)!
  const key = useSearchParams().get(PANEL_PARAM)
  const pathname = usePathname()
  const names = useNames()
  const itemOf = (k: string) => api.known.get(k) ?? itemOfParam(k, (id) => names(id))
  const [state, setState] = useState<{ trail: PanelItem[]; key: string | null; pathname: string }>({ trail: [], key: null, pathname: "" })
  if (state.key !== key || state.pathname !== pathname) {
    const from = state.pathname === pathname ? state.trail : []
    setState({ trail: trailForParam(from, key, itemOf), key, pathname })
  }
  const trail = state.trail
  const current = trail.at(-1)
  // Every step of the trail was a history entry, so going back n crumbs is going back n entries.
  const backTo = (index: number) => window.history.go(index - (trail.length - 1))
  return (
    <Sheet open={!!current} onOpenChange={(isOpen) => !isOpen && api.close()}>
      <SheetContent className="gap-0 data-[side=right]:w-full data-[side=right]:sm:max-w-3xl">
        {trail.length > 1 && <Trail trail={trail} onBack={() => backTo(trail.length - 2)} onJump={backTo} />}
        {current?.kind === "product" && <ProductPanel key={panelKey(current)} product={current} onGo={api.open} />}
        {current?.kind === "machine" && <MachinePanel key={panelKey(current)} item={current} onGo={api.open} />}
        {current?.kind === "storage" && <StoragePanel key={panelKey(current)} item={current} onGo={api.open} />}
        {current?.kind === "storages" && <StorageGroupPanel key={panelKey(current)} item={current} onGo={api.open} />}
      </SheetContent>
    </Sheet>
  )
}

/** How the player got here: ← one step back, and any earlier crumb jumps back to it. */
function Trail({ trail, onBack, onJump }: { trail: PanelItem[]; onBack: () => void; onJump: (index: number) => void }) {
  return (
    <nav aria-label="How you got here" className="flex min-w-0 items-center gap-1 border-b py-1.5 pr-12 pl-2 text-xs">
      <Button size="icon" variant="ghost" className="size-7 shrink-0" onClick={onBack} aria-label="Back">
        <ArrowLeftIcon />
      </Button>
      <ol className="flex min-w-0 items-center gap-1">
        {crumbsOf(trail).map((crumb, i) => (
          <li key={crumb === "gap" ? "gap" : crumb.index} className="flex min-w-0 items-center gap-1">
            {i > 0 && <ChevronRightIcon className="size-3 shrink-0 text-muted-foreground" aria-hidden />}
            {crumb === "gap" ? (
              <span className="text-muted-foreground">…</span>
            ) : crumb.index === trail.length - 1 ? (
              <span className="truncate font-medium" aria-current="page">
                {crumb.item.name}
              </span>
            ) : (
              <button type="button" className="truncate text-muted-foreground hover:text-foreground hover:underline" onClick={() => onJump(crumb.index)}>
                {crumb.item.name}
              </button>
            )}
          </li>
        ))}
      </ol>
    </nav>
  )
}

"use client"

import { createContext, useCallback, useContext, useMemo, useState, type ReactNode } from "react"
import { usePathname } from "next/navigation"
import { ArrowLeftIcon, ChevronRightIcon } from "lucide-react"

import { Button } from "@/components/ui/button"
import { Sheet, SheetContent } from "@/components/ui/sheet"
import { crumbsOf, panelKey, trailAfter, type PanelItem } from "@/lib/coi/panel-trail"

import { MachinePanel } from "./machine-panel"
import { ProductPanel } from "./product-sheet"
import { StorageGroupPanel } from "./storage-group-panel"
import { StoragePanel } from "./storage-panel"

type PanelApi = {
  /** Opens a thing from the page: a fresh trail. */
  open: (item: PanelItem) => void
}

const PanelContext = createContext<PanelApi | null>(null)

/** Opens machines and products in the one side panel. */
export function usePanel(): PanelApi {
  const api = useContext(PanelContext)
  if (!api) throw new Error("usePanel needs a DetailPanelProvider above it")
  return api
}

/**
 * One side panel for every machine and product, over whatever page is open. A link inside replaces what it shows
 * (never a panel on a panel), and the trail at the top says how the player got there and takes them back. The page
 * behind keeps its place; leaving the page (the map pin) closes the panel.
 */
export function DetailPanelProvider({ children }: { children: ReactNode }) {
  const [trail, setTrail] = useState<PanelItem[]>([])
  const open = useCallback((item: PanelItem) => setTrail([item]), [])
  const api = useMemo(() => ({ open }), [open])

  // A new page closes the panel: it belonged to the page the player left.
  const pathname = usePathname()
  const [shownOn, setShownOn] = useState(pathname)
  if (shownOn !== pathname) {
    setShownOn(pathname)
    setTrail([])
  }

  const current = trail.at(-1)
  const go = (item: PanelItem) => setTrail((t) => trailAfter(t, item))
  return (
    <PanelContext.Provider value={api}>
      {children}
      <Sheet open={!!current} onOpenChange={(isOpen) => !isOpen && setTrail([])}>
        <SheetContent className="gap-0 data-[side=right]:w-full data-[side=right]:sm:max-w-3xl">
          {trail.length > 1 && <Trail trail={trail} onBack={() => setTrail((t) => t.slice(0, -1))} onJump={(i) => setTrail((t) => t.slice(0, i + 1))} />}
          {current?.kind === "product" && <ProductPanel key={panelKey(current)} product={current} onGo={go} />}
          {current?.kind === "machine" && <MachinePanel key={panelKey(current)} item={current} onGo={go} />}
          {current?.kind === "storage" && <StoragePanel key={panelKey(current)} item={current} onGo={go} />}
          {current?.kind === "storages" && <StorageGroupPanel key={panelKey(current)} item={current} onGo={go} />}
        </SheetContent>
      </Sheet>
    </PanelContext.Provider>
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

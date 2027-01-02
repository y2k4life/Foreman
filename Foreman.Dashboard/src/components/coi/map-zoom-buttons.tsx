"use client"

import { MaximizeIcon, MinusIcon, PlusIcon } from "lucide-react"

import { Button } from "@/components/ui/button"

/** How much one click on + or − zooms: the same on every map. */
export const ZOOM_STEP = 1.25

/** The + / − / fit buttons in a map's top right corner, the same on every map; place it inside the map's (relative) box. */
export function MapZoomButtons({ onZoom, onFit, fitLabel }: { onZoom: (factor: number) => void; onFit: () => void; fitLabel: string }) {
  return (
    <div className="absolute top-2 right-2 z-10 flex flex-col gap-1">
      <Button size="icon" variant="outline" className="size-8" aria-label="Zoom in" title="Zoom in" onClick={() => onZoom(ZOOM_STEP)}>
        <PlusIcon />
      </Button>
      <Button size="icon" variant="outline" className="size-8" aria-label="Zoom out" title="Zoom out" onClick={() => onZoom(1 / ZOOM_STEP)}>
        <MinusIcon />
      </Button>
      <Button size="icon" variant="outline" className="size-8" aria-label={fitLabel} title={fitLabel} onClick={onFit}>
        <MaximizeIcon />
      </Button>
    </div>
  )
}

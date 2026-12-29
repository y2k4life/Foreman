import { Suspense } from "react"
import type { Metadata } from "next"

import { MapView } from "@/components/coi/map-view"

export const metadata: Metadata = { title: "Map · Foreman" }

// The map reads its link (?ids=, ?select=) from the URL, which a static export only knows in the browser.
export default function MapPage() {
  return (
    <Suspense>
      <MapView />
    </Suspense>
  )
}

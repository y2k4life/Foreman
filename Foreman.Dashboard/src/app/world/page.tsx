import { Suspense } from "react"
import type { Metadata } from "next"

import { WorldView } from "@/components/coi/world-view"

export const metadata: Metadata = { title: "World · Foreman" }

// The map's selection (?select=) is in the URL, which a static export only knows in the browser.
export default function WorldPage() {
  return (
    <Suspense>
      <WorldView />
    </Suspense>
  )
}

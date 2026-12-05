import type { Metadata } from "next"

import { TerrainView } from "@/components/coi/terrain-view"

export const metadata: Metadata = { title: "Terrain · Foreman" }

export default function TerrainPage() {
  return <TerrainView />
}

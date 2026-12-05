import type { Metadata } from "next"

import { MapView } from "@/components/coi/map-view"

export const metadata: Metadata = { title: "Map · Foreman" }

export default function MapPage() {
  return <MapView />
}

import type { Metadata } from "next"

import { WaterView } from "@/components/coi/water-view"

export const metadata: Metadata = { title: "Water · Foreman" }

export default function WaterPage() {
  return <WaterView />
}

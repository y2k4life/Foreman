import type { Metadata } from "next"

import { ShipsView } from "@/components/coi/ships-view"

export const metadata: Metadata = { title: "Ships · Foreman" }

export default function ShipsPage() {
  return <ShipsView />
}

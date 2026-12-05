import type { Metadata } from "next"

import { VitalsView } from "@/components/coi/vitals-view"

export const metadata: Metadata = { title: "Vitals · Foreman" }

export default function VitalsPage() {
  return <VitalsView />
}

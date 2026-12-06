import type { Metadata } from "next"

import { PollutionView } from "@/components/coi/pollution-view"

export const metadata: Metadata = { title: "Pollution · Foreman" }

export default function PollutionPage() {
  return <PollutionView />
}

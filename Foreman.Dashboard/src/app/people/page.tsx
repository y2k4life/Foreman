import type { Metadata } from "next"

import { PopulationView } from "@/components/coi/population-view"

export const metadata: Metadata = { title: "Workers · Foreman" }

export default function PeoplePage() {
  return <PopulationView />
}

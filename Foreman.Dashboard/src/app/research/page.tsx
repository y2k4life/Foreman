import type { Metadata } from "next"

import { ResearchView } from "@/components/coi/research-view"

export const metadata: Metadata = { title: "Research · Foreman" }

export default function ResearchPage() {
  return <ResearchView />
}

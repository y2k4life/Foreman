import type { Metadata } from "next"

import { WorldView } from "@/components/coi/world-view"

export const metadata: Metadata = { title: "World · Foreman" }

export default function WorldPage() {
  return <WorldView />
}

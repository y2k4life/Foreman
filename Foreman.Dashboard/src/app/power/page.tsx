import type { Metadata } from "next"

import { PowerView } from "@/components/coi/power-view"

export const metadata: Metadata = { title: "Power · Foreman" }

export default function PowerPage() {
  return <PowerView />
}

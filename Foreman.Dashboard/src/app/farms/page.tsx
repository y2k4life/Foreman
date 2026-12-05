import type { Metadata } from "next"

import { FarmsView } from "@/components/coi/farms-view"

export const metadata: Metadata = { title: "Farms · Foreman" }

export default function FarmsPage() {
  return <FarmsView />
}

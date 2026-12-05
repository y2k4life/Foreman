import type { Metadata } from "next"

import { StoragesView } from "@/components/coi/storages-view"

export const metadata: Metadata = { title: "Storages · Foreman" }

export default function StoragesPage() {
  return <StoragesView />
}

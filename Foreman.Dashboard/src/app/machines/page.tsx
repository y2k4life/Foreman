import type { Metadata } from "next"

import { MachinesView } from "@/components/coi/machines-view"

export const metadata: Metadata = { title: "Machines · Foreman" }

export default function MachinesPage() {
  return <MachinesView />
}

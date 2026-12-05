import type { Metadata } from "next"

import { BalancersView } from "@/components/coi/balancers-view"

export const metadata: Metadata = { title: "Balancers · Foreman" }

export default function BalancersPage() {
  return <BalancersView />
}

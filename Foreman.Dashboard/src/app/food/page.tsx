import type { Metadata } from "next"

import { FoodView } from "@/components/coi/food-view"

export const metadata: Metadata = { title: "Food · Foreman" }

export default function FoodPage() {
  return <FoodView />
}

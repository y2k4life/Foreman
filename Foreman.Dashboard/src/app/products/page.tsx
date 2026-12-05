import type { Metadata } from "next"

import { ProductsView } from "@/components/coi/products-view"

export const metadata: Metadata = { title: "Products · Foreman" }

export default function ProductsPage() {
  return <ProductsView />
}

"use client"

import { useEffect } from "react"
import { useRouter } from "next/navigation"

// The Terrain page is now a layer of the Map: an old link or bookmark opens the map with the terrain on.
export default function TerrainPage() {
  const router = useRouter()
  useEffect(() => router.replace("/map?terrain=depth"), [router])
  return null
}

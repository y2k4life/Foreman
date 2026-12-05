"use client"

import { useState } from "react"
import { BoxIcon, FactoryIcon, WarehouseIcon, type LucideIcon } from "lucide-react"

import { useIconUrl } from "@/hooks/use-coi"
import { nodeName } from "@/lib/coi/derive"
import type { NetworkNode } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

/** The game's own icon for a product or building, served by its web API; a neutral glyph when it has none. */
export function ProtoIcon({ id, fallback: Fallback = BoxIcon, className }: { id?: string; fallback?: LucideIcon; className?: string }) {
  const iconUrl = useIconUrl()
  const [failed, setFailed] = useState(false)
  if (!id || failed) {
    return <Fallback aria-hidden className={cn("size-4 shrink-0 text-muted-foreground", className)} />
  }
  return (
    // Plain img: the icons come from the game at runtime, so next/image optimisation has nothing to add.
    // eslint-disable-next-line @next/next/no-img-element
    <img src={iconUrl(id)} alt="" aria-hidden onError={() => setFailed(true)} className={cn("size-4 shrink-0 object-contain", className)} />
  )
}

/** A building in the network as "icon Name (id)"; storages show their product's icon. */
export function NodeLabel({ node, names, className }: { node: NetworkNode; names?: (id?: string) => string; className?: string }) {
  const storage = node.kind === "storage"
  return (
    <span className={cn("inline-flex min-w-0 items-center gap-2", className)}>
      <ProtoIcon id={storage ? node.product : node.building} fallback={storage ? WarehouseIcon : FactoryIcon} />
      <span className="truncate">{nodeName(node)}</span>
      <span className="shrink-0 text-xs tabular-nums text-muted-foreground">{node.id}</span>
      {storage && names && node.product && <span className="sr-only">holds {names(node.product)}</span>}
    </span>
  )
}

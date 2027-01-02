"use client"

import { FactoryIcon, WarehouseIcon } from "lucide-react"

import { nodeName } from "@/lib/coi/derive"
import type { PanelItem } from "@/lib/coi/panel-trail"
import type { NetworkNode } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { usePanel } from "./detail-panel"
import { NodeLabel, ProtoIcon } from "./proto-icon"

/** The underline every link to a panel has, so a link reads as one on every page. */
export const PANEL_LINK = "truncate text-left underline decoration-muted-foreground/50 underline-offset-2 hover:decoration-foreground"

/** The panel a building opens: a storage its storage panel, a machine its machine group; nothing for the rest. */
export function panelItemOf(node: NetworkNode): PanelItem | undefined {
  if (node.kind === "storage") return { kind: "storage", id: node.id, name: nodeName(node) }
  if (node.kind === "machine") return { kind: "machine", building: node.building, recipes: node.recipes ?? [], name: node.name }
  return undefined
}

/**
 * A building as a link to its panel, by what it is; anything else (a balancer, a port) is only named. `onGo` moves
 * the open panel along its trail; without it the link opens a fresh panel (from a page).
 */
export function NodeLink({ node, className, onGo }: { node: NetworkNode; className?: string; onGo?: (item: PanelItem) => void }) {
  const { open } = usePanel()
  const item = panelItemOf(node)
  if (!item) return <NodeLabel node={node} className={cn("text-sm", className)} />
  return (
    <span className={cn("inline-flex min-w-0 items-center gap-2", className)}>
      <ProtoIcon id={node.kind === "storage" ? node.product : node.building} fallback={node.kind === "storage" ? WarehouseIcon : FactoryIcon} />
      <button type="button" className={PANEL_LINK} onClick={() => (onGo ?? open)(item)}>
        {nodeName(node)}
      </button>
      <span className="shrink-0 text-xs font-normal tabular-nums text-muted-foreground">{node.id}</span>
    </span>
  )
}

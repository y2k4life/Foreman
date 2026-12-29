"use client"

import type { LucideIcon } from "lucide-react"

import { ProtoIcon } from "./proto-icon"

/**
 * A link to another thing's panel: its icon, its name and one number, so the player can tell whether it is worth
 * following before clicking. It stays on the page (the panel changes); only the map pin leaves.
 */
export function PanelChip({
  id,
  name,
  detail,
  fallback,
  onClick,
}: {
  /** The product or building id, for its icon. */
  id: string
  name: string
  detail?: string
  fallback?: LucideIcon
  onClick: () => void
}) {
  return (
    <button
      type="button"
      onClick={onClick}
      className="inline-flex max-w-full items-center gap-1.5 rounded-full border bg-background py-1 pr-3 pl-1.5 text-sm outline-none hover:bg-muted focus-visible:ring-2 focus-visible:ring-ring"
    >
      <ProtoIcon id={id} fallback={fallback} className="size-4" />
      <span className="truncate font-medium">{name}</span>
      {detail && <span className="shrink-0 text-xs text-muted-foreground tabular-nums">{detail}</span>}
    </button>
  )
}

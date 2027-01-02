"use client"

import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip"
import { pct } from "@/lib/coi/derive"
import { pausedThroughout } from "@/lib/coi/machine-history"
import type { Productivity } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { TIME_STATES, TONE_BG } from "./status"

/**
 * One whole split into machine-time states: a segmented bar with a 2px gap between parts and rounded ends.
 * Thin (8px) in rows; tall (28px) prints each share inside when it fits. Every part has a tooltip.
 */
export function ProductivityBar({ time, size = "thin", className }: { time?: Productivity; size?: "thin" | "tall"; className?: string }) {
  if (!time) {
    return <div className={cn("text-xs text-muted-foreground", className)}>No full month yet</div>
  }
  if (pausedThroughout(time)) {
    return <div className={cn("text-xs text-muted-foreground", className)}>Paused all month</div>
  }
  const parts = TIME_STATES.filter((s) => time[s.key] > 0.05)
  const label = TIME_STATES.map((s) => `${s.label} ${pct(time[s.key])}`).join(", ")
  return (
    <div role="img" aria-label={label} className={cn("flex w-full gap-0.5", size === "thin" ? "h-2" : "h-7", className)}>
      {parts.map((s) => (
        <Tooltip key={s.key}>
          <TooltipTrigger asChild>
            <div
              className={cn(
                "flex h-full min-w-0.5 items-center overflow-hidden",
                size === "thin" ? "rounded-full" : "rounded-sm px-2",
                TONE_BG[s.tone],
              )}
              style={{ width: `${time[s.key]}%` }}
            >
              {size === "tall" && time[s.key] >= 12 && (
                <span className={cn("text-xs font-medium tabular-nums", s.key === "fullOutput" ? "text-neutral-950" : "text-white")}>
                  {pct(time[s.key])}
                </span>
              )}
            </div>
          </TooltipTrigger>
          <TooltipContent>
            {s.label}: {pct(time[s.key])}
          </TooltipContent>
        </Tooltip>
      ))}
    </div>
  )
}

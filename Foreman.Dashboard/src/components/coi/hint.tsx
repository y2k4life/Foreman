"use client"

import { Tooltip, TooltipContent, TooltipTrigger } from "@/components/ui/tooltip"

/**
 * A short explanation on hover, keyboard focus and touch (shadcn Tooltip), in place of the browser's title attribute,
 * which shows neither on touch screens nor on focus. Without text the child is shown as is.
 */
export function Hint({ text, children }: { text?: React.ReactNode; children: React.ReactElement }) {
  if (!text) return children
  return (
    <Tooltip>
      <TooltipTrigger asChild tabIndex={0}>
        {children}
      </TooltipTrigger>
      <TooltipContent className="max-w-72">{text}</TooltipContent>
    </Tooltip>
  )
}

"use client"

import { PlugZapIcon, PuzzleIcon } from "lucide-react"

import { Empty, EmptyContent, EmptyDescription, EmptyHeader, EmptyMedia, EmptyTitle } from "@/components/ui/empty"
import { Skeleton } from "@/components/ui/skeleton"
import type { CoiError } from "@/hooks/use-coi"

/**
 * What a section shows before its data is there: why it is missing (game off, mod missing) and how to fix it,
 * or a skeleton while loading. Renders children once data exists.
 */
export function LiveState({
  error,
  isLoading,
  hasData,
  rows = 4,
  children,
}: {
  error?: CoiError
  isLoading: boolean
  hasData: boolean
  rows?: number
  children: React.ReactNode
}) {
  if (hasData) return <>{children}</>
  if (error) return <NotConnected error={error} />
  if (isLoading) {
    return (
      <div className="flex flex-col gap-2">
        {Array.from({ length: rows }, (_, i) => (
          <Skeleton key={i} className="h-9 w-full" />
        ))}
      </div>
    )
  }
  return null
}

export function NotConnected({ error }: { error: CoiError }) {
  const modMissing = error.modMissing
  return (
    <Empty className="border border-dashed">
      <EmptyHeader>
        <EmptyMedia variant="icon">{modMissing ? <PuzzleIcon /> : <PlugZapIcon />}</EmptyMedia>
        <EmptyTitle>{modMissing ? "Foreman is not loaded" : "Not connected to the game"}</EmptyTitle>
        <EmptyDescription>
          {modMissing
            ? "The game answers, but the Foreman routes are missing. Add the Foreman mod to this save and restart the game."
            : "Start Captain of Industry, load your save, open the console with the ` key and run the command below."}
        </EmptyDescription>
      </EmptyHeader>
      {!modMissing && (
        <EmptyContent>
          <code className="rounded-md bg-muted px-3 py-1.5 font-mono text-sm">web_api_start 3073 true</code>
        </EmptyContent>
      )}
    </Empty>
  )
}

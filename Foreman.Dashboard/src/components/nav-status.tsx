"use client"

import { SidebarMenu, SidebarMenuButton, SidebarMenuItem } from "@/components/ui/sidebar"
import { useGameInfo } from "@/hooks/use-coi"
import { cn } from "@/lib/utils"

/** Connection to the game's web API, in the sidebar footer. */
export function NavStatus() {
  const { data, error, mock } = useGameInfo()
  const connected = !!data && !error
  const label = mock ? "Demo data" : connected ? "Connected" : error?.modMissing ? "Mod missing" : "Not connected"
  const detail = mock ? "COI_MOCK=1" : "127.0.0.1:3073"
  return (
    <SidebarMenu>
      <SidebarMenuItem>
        <SidebarMenuButton size="lg" tooltip={`${label} · ${detail}`} className="pointer-events-none">
          <span className="flex size-8 shrink-0 items-center justify-center rounded-lg border">
            <span
              className={cn(
                "size-2 rounded-full",
                connected ? (mock ? "bg-status-warning" : "bg-status-good animate-pulse") : "bg-status-critical",
              )}
            />
          </span>
          <span className="grid flex-1 text-left text-sm leading-tight">
            <span className="truncate font-medium">{label}</span>
            <span className="truncate text-xs text-muted-foreground">{detail}</span>
          </span>
        </SidebarMenuButton>
      </SidebarMenuItem>
    </SidebarMenu>
  )
}

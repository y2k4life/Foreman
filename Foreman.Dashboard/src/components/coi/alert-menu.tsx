"use client"

import * as React from "react"
import Link from "next/link"
import { BellIcon, BellRingIcon, CircleCheckIcon, GaugeIcon, OctagonAlertIcon, SettingsIcon, TriangleAlertIcon, type LucideIcon } from "lucide-react"

import { Button } from "@/components/ui/button"
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover"
import { ScrollArea } from "@/components/ui/scroll-area"
import { useAlertsState } from "@/hooks/use-alerts"
import type { AlertNotice } from "@/lib/coi/alerts"
import { cn } from "@/lib/utils"

/**
 * The bell in the header: the alerts that popped up, newest first. The count is the ones not seen yet; opening the
 * list marks them seen. Settings are on their own page.
 */
export function AlertMenu() {
  const alerts = useAlertsState()
  const { notices, unread } = alerts
  const [open, setOpen] = React.useState(false)
  const unreadRed = notices.some((n) => !n.read && n.kind === "worse" && n.level === "critical")
  const needsClick = !alerts.soundReady || alerts.permission === "default"

  const onOpenChange = (next: boolean) => {
    setOpen(next)
    // Mark seen on close, so the ones that were new stay marked while the list is open.
    if (!next) {
      alerts.markAllRead()
    }
  }

  return (
    <Popover open={open} onOpenChange={onOpenChange}>
      <PopoverTrigger asChild>
        <Button variant="ghost" size="sm" className="gap-1.5" aria-label={unread > 0 ? `Alerts: ${unread} new` : "Alerts"}>
          {unreadRed ? <BellRingIcon className="text-status-critical" /> : <BellIcon />}
          {unread > 0 && (
            <span className={cn("rounded-full px-1.5 text-xs font-medium tabular-nums text-white", unreadRed ? "bg-status-critical" : "bg-primary text-primary-foreground")}>
              {unread}
            </span>
          )}
        </Button>
      </PopoverTrigger>
      <PopoverContent align="end" className="w-96 max-w-[calc(100vw-2rem)] p-0">
        <div className="flex items-center justify-between gap-2 border-b px-3 py-2">
          <span className="text-sm font-medium">Alerts</span>
          {notices.length > 0 && (
            <Button variant="ghost" size="xs" onClick={alerts.clearNotices}>
              Clear all
            </Button>
          )}
        </div>
        {notices.length === 0 ? (
          <p className="px-3 py-6 text-center text-sm text-muted-foreground">No alerts yet. They come when a Vitals row gets worse, the speed changes a level, or a row is back to normal.</p>
        ) : (
          // The viewport is height: 100%, which a max-height on the root does not size: the cap goes on the viewport,
          // no taller than 24rem nor than the room under the bell less the header and footer.
          <ScrollArea className="overflow-hidden [&>[data-slot=scroll-area-viewport]]:max-h-[min(24rem,calc(var(--radix-popover-content-available-height)-6rem))]">
            <ul className="divide-y">
              {notices.map((notice) => (
                <NoticeItem key={notice.id} notice={notice} onOpen={() => onOpenChange(false)} />
              ))}
            </ul>
          </ScrollArea>
        )}
        <div className="flex items-center justify-between gap-2 border-t px-3 py-2">
          {needsClick ? <span className="text-xs text-status-warning">Sound and notifications are off: turn them on in Settings.</span> : <span />}
          <Button asChild variant="ghost" size="xs">
            <Link href="/settings" onClick={() => onOpenChange(false)}>
              <SettingsIcon />
              Settings
            </Link>
          </Button>
        </div>
      </PopoverContent>
    </Popover>
  )
}

const KIND_ICON: Record<string, { icon: LucideIcon; className: string }> = {
  critical: { icon: OctagonAlertIcon, className: "text-status-critical" },
  watch: { icon: TriangleAlertIcon, className: "text-status-warning" },
  ok: { icon: CircleCheckIcon, className: "text-status-good" },
}

function NoticeItem({ notice, onOpen }: { notice: AlertNotice; onOpen: () => void }) {
  const { icon: Icon, className } = notice.kind === "speed" ? { icon: GaugeIcon, className: KIND_ICON[notice.level].className } : KIND_ICON[notice.level]
  return (
    <li>
      <Link href="/vitals" onClick={onOpen} className={cn("flex gap-2.5 px-3 py-2 text-sm hover:bg-muted/50", !notice.read && "bg-muted/30")}>
        <Icon className={cn("mt-0.5 size-4 shrink-0", className)} />
        <div className="flex min-w-0 flex-1 flex-col gap-0.5">
          <div className="flex items-baseline justify-between gap-2">
            <span className={cn("truncate", !notice.read && "font-medium")}>{notice.title}</span>
            <span className="shrink-0 text-xs text-muted-foreground tabular-nums">{timeAgo(notice.at)}</span>
          </div>
          {notice.text && <span className="text-xs text-muted-foreground">{notice.text}</span>}
        </div>
        {!notice.read && <span className="mt-1.5 size-2 shrink-0 rounded-full bg-primary" aria-label="new" />}
      </Link>
    </li>
  )
}

/** Real time since the alert, for the list ("just now", "4 min ago", "2 h ago", or the clock time). */
function timeAgo(at: number): string {
  const minutes = Math.floor((Date.now() - at) / 60_000)
  if (minutes < 1) {
    return "just now"
  }

  if (minutes < 60) {
    return `${minutes} min ago`
  }

  if (minutes < 24 * 60) {
    return `${Math.floor(minutes / 60)} h ago`
  }

  return new Date(at).toLocaleString(undefined, { month: "short", day: "numeric", hour: "2-digit", minute: "2-digit" })
}

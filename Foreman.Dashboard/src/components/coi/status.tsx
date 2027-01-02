import { ArrowDownToLineIcon, FlameIcon, CircleAlertIcon, CircleCheckIcon, CircleSlashIcon, CirclePauseIcon, PackageXIcon, PackageCheckIcon, TriangleAlertIcon, type LucideIcon } from "lucide-react"

import { Badge } from "@/components/ui/badge"
import type { Flag, StorageStatus } from "@/lib/coi/derive"
import type { Productivity } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

/**
 * The reserved status colors (globals.css `--status-*`, exposed to Tailwind as `status-*`). They are only ever used
 * next to an icon and a label, so a state never relies on color alone. Full class names, so Tailwind finds them.
 */
export type Tone = "good" | "warning" | "serious" | "critical"

export const TONE_TEXT: Record<Tone, string> = {
  good: "text-status-good",
  warning: "text-status-warning",
  serious: "text-status-serious",
  critical: "text-status-critical",
}

export const TONE_BG: Record<Tone, string> = {
  good: "bg-status-good",
  warning: "bg-status-warning",
  serious: "bg-status-serious",
  critical: "bg-status-critical",
}

/** Machine time states, in the order the bars stack them. */
export type TimeState = Exclude<keyof Productivity, "paused">
export const TIME_STATES: { key: TimeState; label: string; short: string; tone: Tone; icon: LucideIcon }[] = [
  { key: "working", label: "Working", short: "Working", tone: "good", icon: CircleCheckIcon },
  { key: "fullOutput", label: "Output full", short: "Full", tone: "warning", icon: ArrowDownToLineIcon },
  { key: "missingInput", label: "Missing input", short: "Starved", tone: "serious", icon: CircleAlertIcon },
  { key: "cannotWork", label: "Cannot work", short: "Can't work", tone: "critical", icon: CircleSlashIcon },
]

/**
 * The one badge shape every status here uses: outline, muted label, and an icon that carries the status color.
 * Without a tone the icon stays muted (a plain fact such as "Paused" or "Trucks only").
 */
export function StatusBadge({
  icon: Icon,
  tone,
  className,
  children,
}: {
  icon: LucideIcon
  tone?: Tone
  className?: string
  children: React.ReactNode
}) {
  return (
    <Badge variant="outline" className={cn("gap-1.5 text-muted-foreground", className)}>
      <Icon className={tone ? TONE_TEXT[tone] : undefined} aria-hidden />
      {children}
    </Badge>
  )
}

/** A yes/no check as a badge: green tick when it holds, otherwise the bad icon (an alert circle by default). */
export function Verdict({
  ok,
  okText,
  badText,
  badIcon = CircleAlertIcon,
  badTone = "serious",
}: {
  ok: boolean
  okText: React.ReactNode
  badText: React.ReactNode
  badIcon?: LucideIcon
  badTone?: Tone
}) {
  return ok ? (
    <StatusBadge icon={CircleCheckIcon} tone="good">
      {okText}
    </StatusBadge>
  ) : (
    <StatusBadge icon={badIcon} tone={badTone}>
      {badText}
    </StatusBadge>
  )
}

const FLAGS: Record<Flag, { label: string; state: TimeState }> = {
  cannotWork: { label: "Can't work", state: "cannotWork" },
  starved: { label: "Starved", state: "missingInput" },
  backedUp: { label: "Backed up", state: "fullOutput" },
}

export function StatusDot({ tone, className }: { tone: Tone; className?: string }) {
  return <span aria-hidden className={cn("size-2 shrink-0 rounded-full", TONE_BG[tone], className)} />
}

export function FlagBadge({ flag }: { flag: Flag }) {
  const { label, state } = FLAGS[flag]
  const s = TIME_STATES.find((x) => x.key === state)!
  return (
    <StatusBadge icon={s.icon} tone={s.tone}>
      {label}
    </StatusBadge>
  )
}

export function PausedBadge({ paused, count }: { paused: number; count: number }) {
  if (paused === 0) return null
  return <StatusBadge icon={CirclePauseIcon}>{paused === count ? "Paused" : `${paused} paused`}</StatusBadge>
}

/** Flares, smoke stacks and dumps: waiting for input is their normal state, so they are never flagged starved. */
export function DisposalBadge() {
  return <StatusBadge icon={FlameIcon}>Disposal</StatusBadge>
}

const STORAGE: Record<StorageStatus, { label: string; tone?: Tone; icon: LucideIcon }> = {
  full: { label: "Full", tone: "warning", icon: PackageCheckIcon },
  empty: { label: "Empty", tone: "critical", icon: PackageXIcon },
  low: { label: "Low", tone: "serious", icon: TriangleAlertIcon },
  ok: { label: "OK", icon: CircleCheckIcon },
}

/** A storage's state; with a count, how many storages of a group are in it ("2 Full"). */
export function StorageBadge({ status, count }: { status: StorageStatus; count?: number }) {
  const s = STORAGE[status]
  return (
    <StatusBadge icon={s.icon} tone={s.tone}>
      {count != null ? `${count} ${s.label}` : s.label}
    </StatusBadge>
  )
}

export function TimeLegend({ className }: { className?: string }) {
  return (
    <ul className={cn("flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-muted-foreground", className)}>
      {TIME_STATES.map((s) => (
        <li key={s.key} className="flex items-center gap-1.5">
          <StatusDot tone={s.tone} />
          {s.label}
        </li>
      ))}
    </ul>
  )
}

"use client"

import Link from "next/link"
import { BellIcon, BellOffIcon, ChevronRightIcon, CircleCheckIcon, ClockIcon, OctagonAlertIcon, TriangleAlertIcon, type LucideIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { Item, ItemActions, ItemContent, ItemGroup, ItemTitle } from "@/components/ui/item"
import { useAlertsState } from "@/hooks/use-alerts"
import { useVitals } from "@/hooks/use-coi"
import { fmt, fmtMinutes, fmtSpeed } from "@/lib/coi/derive"
import type { Vitals, VitalsFood, VitalsLevel, VitalsRow } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { HistoryCard } from "./history-charts"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { StatusBadge, type Tone } from "./status"
import { DemandChain } from "./demand-chain"
import { HowToRead, LevelWhy } from "./vitals-help"

// Levels use the reserved status colors and always pair them with an icon and a label.
const LEVELS: Record<VitalsLevel, { label: string; tone: Tone; icon: LucideIcon }> = {
  critical: { label: "Critical", tone: "critical", icon: OctagonAlertIcon },
  watch: { label: "Watch", tone: "warning", icon: TriangleAlertIcon },
  ok: { label: "OK", tone: "good", icon: CircleCheckIcon },
}

export function LevelBadge({ level }: { level: VitalsLevel }) {
  const l = LEVELS[level]
  return (
    <StatusBadge icon={l.icon} tone={l.tone} className="w-20 justify-start">
      {l.label}
    </StatusBadge>
  )
}

const title = (area: string) => area.charAt(0) + area.slice(1).toLowerCase()

const LEVEL_TEXT: Record<VitalsLevel, string> = {
  critical: "text-status-critical",
  watch: "text-status-warning",
  ok: "text-muted-foreground",
}

/**
 * The row's run-out in one short line, in its level's colour: "runs out in ~35 min", or why there is no time
 * (holds, checking after a fix, too recent). The full sentence is the title.
 */
export function RunOutLine({ row, speedUsed }: { row: VitalsRow; speedUsed: number }) {
  const r = row.runOut
  if (!r) return null
  let text: string
  switch (r.state) {
    case "now":
      text = `${r.measure}: at ${r.line} now`
      break
    case "holds":
      text = `${r.measure}: holds at this rate`
      break
    case "checking":
      text = `${r.measure}: changed for the better ${r.changedMonthsAgo ?? "?"} game months ago, checking`
      break
    case "tooRecent":
      text = `${r.measure}: too little history yet`
      break
    case "batches":
      text = `${r.measure}: one big month seen (a delivery or a new source), waiting for more`
      break
    default:
      text =
        r.realMinutesLeft != null
          ? `${r.measure}: ${r.line === "empty" ? "runs out" : `at ${r.line}`} in ${fmtMinutes(r.realMinutesLeft)} at ${fmtSpeed(speedUsed)}`
          : `${r.measure}: holds at this rate`
  }
  const capped = r.maxLevel === "watch" && r.realMinutesLeft != null && r.realMinutesLeft < 30
  return (
    <span className={cn("text-xs font-medium", LEVEL_TEXT[r.level])} title={r.text}>
      {text}
      {capped && <span className="font-normal text-muted-foreground"> (no more than watch)</span>}
    </span>
  )
}

/**
 * The death-spiral check from the mod: the same ten rows in the same order every read, each with its level and run-out.
 * `compact` (Overview) shows the reason only for rows that are not OK.
 */
export function VitalsCard({ compact = false }: { compact?: boolean }) {
  const { data, error, isLoading } = useVitals()
  return (
    <Card>
      <CardHeader>
        <CardTitle>Vitals</CardTitle>
        <CardDescription>{data?.verdict ?? "What starts a death spiral: power, maintenance, fuel, workers, food, health, Unity"}</CardDescription>
        {compact && (
          <CardAction>
            <Button asChild variant="ghost" size="sm" className="text-muted-foreground">
              <Link href="/vitals">
                Details
                <ChevronRightIcon />
              </Link>
            </Button>
          </CardAction>
        )}
      </CardHeader>
      <CardContent>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={10}>
          {data && (
            <ul className="flex flex-col divide-y rounded-lg border">
              {data.rows.map((r) => {
                // One chain per maintenance tier and per vehicle fuel; one for power and food.
                const demands = data.demands?.filter((d) => d.area === r.area) ?? []
                return (
                <li key={r.area} className="grid grid-cols-[6.5rem_5.5rem_minmax(0,1fr)] items-start gap-x-3 gap-y-1 px-3 py-2 text-sm">
                  <span className="font-medium">{title(r.area)}</span>
                  <LevelWhy row={r} vitals={data} />
                  <div className="flex min-w-0 flex-col gap-0.5">
                    {demands.length > 0 ? (
                      <div className="flex flex-col gap-3">
                        {demands.map((d, i) => (
                          <DemandChain key={d.stock?.product || i} demand={d} compact={compact} />
                        ))}
                      </div>
                    ) : (
                      <>
                        <span className="truncate @3xl/main:whitespace-normal">{r.status}</span>
                        {(!compact || r.level !== "ok") && <span className="text-xs text-muted-foreground">{r.why}</span>}
                        {(!compact || r.runOut?.level !== "ok") && <RunOutLine row={r} speedUsed={data.speedUsed} />}
                      </>
                    )}
                    {!compact && <RowAlertControls area={r.area} />}
                  </div>
                </li>
                )
              })}
            </ul>
          )}
        </LiveState>
      </CardContent>
    </Card>
  )
}

const SNOOZE_MINUTES = [10, 30, 60] as const

/** One row's alert state (muted, snoozed, last alerted) with mute and snooze, all in play minutes. */
function RowAlertControls({ area }: { area: string }) {
  const alerts = useAlertsState()
  const muted = alerts.prefs.muted.includes(area)
  const memory = alerts.memory
  const row = memory?.rows[area]
  const play = memory?.playSeconds ?? 0
  const snoozedFor = row?.snoozedUntil != null && row.snoozedUntil > play ? Math.ceil((row.snoozedUntil - play) / 60) : null
  const alertedAgo = row && row.alerted !== "ok" ? Math.floor((play - row.alertedAt) / 60) : null

  return (
    <div className="mt-1 flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
      {muted ? (
        <span className="flex items-center gap-1">
          <BellOffIcon className="size-3" /> Muted
        </span>
      ) : snoozedFor != null ? (
        <span className="flex items-center gap-1">
          <ClockIcon className="size-3" /> Snoozed for {snoozedFor} play min
        </span>
      ) : alertedAgo != null ? (
        <span className="flex items-center gap-1">
          <BellIcon className="size-3" /> Alerted {alertedAgo === 0 ? "under a play minute" : `${alertedAgo} play min`} ago
        </span>
      ) : null}
      <Button variant="ghost" size="xs" onClick={() => alerts.setMuted(area, !muted)}>
        {muted ? "Unmute" : "Mute"}
      </Button>
      {!muted &&
        SNOOZE_MINUTES.map((minutes) => (
          <Button key={minutes} variant="ghost" size="xs" disabled={!row} onClick={() => alerts.snooze(area, minutes)}>
            Snooze {minutes}
          </Button>
        ))}
    </div>
  )
}

const groupName = (category: string) => category.replace("FoodCategory_", "")

export function VitalsView() {
  const { data, error } = useVitals()
  const count = (level: VitalsLevel) => data?.rows.filter((r) => r.level === level).length ?? 0
  const worst = data?.rows.find((r) => r.level === "critical") ?? data?.rows.find((r) => r.level === "watch")

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard
          loading={!data}
          label="Critical"
          value={count("critical")}
          badge={<LevelBadge level="critical" />}
          headline={count("critical") ? data?.rows.filter((r) => r.level === "critical").map((r) => title(r.area)).join(", ") : "Nothing to act on now"}
          detail="Act now: this can cascade"
        />
        <StatCard
          loading={!data}
          label="Watch"
          value={count("watch")}
          badge={<LevelBadge level="watch" />}
          headline={count("watch") ? data?.rows.filter((r) => r.level === "watch").map((r) => title(r.area)).join(", ") : "Nothing heading the wrong way"}
          detail="Going the wrong way"
        />
        <StatCard
          loading={!data}
          label="Health"
          value={data?.health ? `${fmt(data.health.lastMonth)}%` : "–"}
          headline={data?.health?.disease ? `${data.health.disease}, ${data.health.diseaseMonthsLeft} months left` : "No disease"}
          detail="Below 0% the population shrinks"
        />
        <StatCard
          loading={!data}
          label="First to look at"
          value={worst ? title(worst.area) : "None"}
          headline={worst?.status ?? "All rows OK"}
          detail={
            data
              ? `Runs out within ${data.thresholds.redMinutes} real min: critical; within ${data.thresholds.yellowMinutes}: watch. At ${fmtSpeed(data.speedUsed)}${data.measuredSpeed != null ? " (measured)" : ""}${data.paused ? ", paused" : ""}`
              : undefined
          }
        />
      </SectionCards>
      <Section>
        <HowToRead vitals={data} />
      </Section>
      <Section>
        <VitalsCard />
      </Section>
      <Section>
        <HistoryCard />
      </Section>
      {data && (
        <div className="grid grid-cols-1 gap-4 px-4 md:gap-6 lg:px-6 @5xl/main:grid-cols-2">
          <FoodCard foods={data.foods} />
          <HealthCard vitals={data} />
        </div>
      )}
    </>
  )
}

function FoodCard({ foods }: { foods: VitalsFood[] }) {
  const groups = [...new Set(foods.map((f) => f.category))].sort()
  return (
    <Card className="@5xl/main:col-span-2">
      <CardHeader>
        <CardTitle>Food: eaten against average production</CardTitle>
        <CardDescription>
          Per game month. Average made is what was actually made, averaged over the last 24 game months (harvests come in batches). When a
          food runs out workers eat more of the others; only its group&apos;s +4% health is lost.
        </CardDescription>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader className="bg-muted">
            <TableRow>
              <TableHead>Food</TableHead>
              <TableHead className="text-right">Eaten</TableHead>
              <TableHead className="text-right">Average made</TableHead>
              <TableHead className="text-right">Stored</TableHead>
              <TableHead>Verdict</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {groups.map((g) => {
              const rows = foods.filter((f) => f.category === g)
              return [
                <TableRow key={g} className="bg-muted/40 hover:bg-muted/40">
                  <TableCell colSpan={5} className="text-xs font-medium text-muted-foreground">
                    {groupName(g)} {rows[0]?.healthGroup ? "· +4% health when on sale" : "· no health benefit"}
                  </TableCell>
                </TableRow>,
                ...rows.map((f) => (
                  <TableRow key={f.product}>
                    <TableCell>
                      <span className="flex items-center gap-2">
                        <ProtoIcon id={f.product} />
                        {f.name}
                        {!f.onSale && (
                          <Badge variant="outline" className="text-muted-foreground">
                            Not on sale
                          </Badge>
                        )}
                      </span>
                    </TableCell>
                    <TableCell className="text-right tabular-nums">{fmt(f.eaten)}</TableCell>
                    <TableCell className="text-right tabular-nums">{fmt(f.average)}</TableCell>
                    <TableCell className="text-right tabular-nums">{fmt(f.stored, 0)}</TableCell>
                    <TableCell className={cn("text-sm", f.eaten > f.average + 0.01 ? "" : "text-muted-foreground")}>{f.verdict}</TableCell>
                  </TableRow>
                )),
              ]
            })}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

function HealthCard({ vitals }: { vitals: Vitals }) {
  const causes = [...(vitals.health?.causes ?? [])].sort((a, b) => a.change - b.change)
  return (
    <>
      <Card>
        <CardHeader>
          <CardTitle>Health by cause</CardTitle>
          <CardDescription>Last month; pollution shows as a loss</CardDescription>
        </CardHeader>
        <CardContent>
          <ItemGroup>
            {causes.map((c) => (
              <Item key={c.category} role="listitem" variant="outline" size="xs">
                <ItemContent>
                  <ItemTitle className="font-normal">{c.name}</ItemTitle>
                </ItemContent>
                <ItemActions className="tabular-nums text-muted-foreground">{c.change >= 0 ? "+" : ""}
                  {fmt(c.change)}%</ItemActions>
              </Item>
            ))}
          </ItemGroup>
        </CardContent>
      </Card>
      <Card>
        <CardHeader>
          <CardTitle>Unity by source</CardTitle>
          <CardDescription>
            {vitals.unity ? `${fmt(vitals.unity.stored)} of ${fmt(vitals.unity.cap)}, ${fmt(vitals.unity.changeLastMonth)} last month` : "Not available"}
          </CardDescription>
        </CardHeader>
        <CardContent>
          <ItemGroup>
            {(vitals.unity?.generated ?? []).map((u) => (
              <Item key={`g-${u.category}`} role="listitem" variant="outline" size="xs">
                <ItemContent>
                  <ItemTitle className="font-normal">{u.name}</ItemTitle>
                </ItemContent>
                <ItemActions className="tabular-nums text-muted-foreground">+{fmt(u.lastMonth)}</ItemActions>
              </Item>
            ))}
            {(vitals.unity?.consumed ?? []).map((u) => (
              <Item key={`c-${u.category}`} role="listitem" variant="outline" size="xs">
                <ItemContent>
                  <ItemTitle className="font-normal">{u.name}</ItemTitle>
                </ItemContent>
                <ItemActions className="tabular-nums text-muted-foreground">-{fmt(u.lastMonth)}</ItemActions>
              </Item>
            ))}
          </ItemGroup>
        </CardContent>
      </Card>
    </>
  )
}

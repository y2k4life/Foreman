"use client"

import { useMemo } from "react"
import { BellIcon, CircleAlertIcon, CircleCheckIcon, DropletIcon, TriangleAlertIcon, WrenchIcon, ZapIcon, type LucideIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { useAlerts, useMaintenance, useUnity, useWells } from "@/hooks/use-coi"
import { fmt, maintenanceOf, minutesUntilEmpty, reservesOf } from "@/lib/coi/derive"
import type { Alert } from "@/lib/coi/types"
import { cn } from "@/lib/utils"

import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { TONE_TEXT, Verdict, type Tone } from "./status"

const STYLE: Record<Alert["style"], { tone: Tone; icon: LucideIcon; label: string }> = {
  Critical: { tone: "critical", icon: CircleAlertIcon, label: "Critical" },
  Warning: { tone: "warning", icon: TriangleAlertIcon, label: "Warning" },
  Success: { tone: "good", icon: CircleCheckIcon, label: "Info" },
}

/** Overview row: the game's alerts, maintenance against what is needed, Unity, and the wells' underground reserves. */
export function BaseResources() {
  return (
    <Section>
      <div className="grid grid-cols-1 gap-4 @3xl/main:grid-cols-2 @6xl/main:grid-cols-4">
        <AlertsCard />
        <MaintenanceCard />
        <UnityCard />
        <WellsCard />
      </div>
    </Section>
  )
}

function AlertsCard() {
  const { data, error, isLoading } = useAlerts()
  const groups = useMemo(() => {
    const map = new Map<string, { alert: Alert; about: string[]; count: number }>()
    for (const a of data?.alerts ?? []) {
      if (a.style === "Success") continue
      const key = `${a.style}|${a.message}`
      const g = map.get(key) ?? { alert: a, about: [], count: 0 }
      g.count += 1
      if (a.about && !g.about.includes(a.about)) g.about.push(a.about)
      map.set(key, g)
    }
    return [...map.values()]
  }, [data])
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <BellIcon className="size-4" />
          Game alerts
        </CardTitle>
        <CardDescription>What the game&apos;s notification panel shows now</CardDescription>
        {data && (
          <CardAction>
            <Verdict badIcon={TriangleAlertIcon} ok={groups.length === 0} okText="None" badText={`${groups.length} active`} />
          </CardAction>
        )}
      </CardHeader>
      <CardContent>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={3}>
          {groups.length === 0 ? (
            <p className="text-sm text-muted-foreground">No warnings or critical alerts.</p>
          ) : (
            <ul className="flex flex-col gap-3">
              {groups.slice(0, 8).map(({ alert, about, count }) => {
                const s = STYLE[alert.style]
                return (
                  <li key={`${alert.style}|${alert.message}`} className="flex gap-2 text-sm">
                    <s.icon aria-label={s.label} className={cn("mt-0.5 size-4 shrink-0", TONE_TEXT[s.tone])} />
                    <div className="min-w-0">
                      <div className="font-medium">
                        {alert.message}
                        {count > 1 && <span className="text-muted-foreground"> ×{count}</span>}
                      </div>
                      {about.length > 0 && (
                        <div className="truncate text-muted-foreground">
                          {about.slice(0, 3).join(", ")}
                          {about.length > 3 && ` +${about.length - 3} more`}
                        </div>
                      )}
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

function MaintenanceCard() {
  const { data, error, isLoading } = useMaintenance()
  const kinds = useMemo(() => (data ? maintenanceOf(data) : []), [data])
  const bad = kinds.some((k) => k.short || k.minutesLeft != null)
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <WrenchIcon className="size-4" />
          Maintenance
        </CardTitle>
        <CardDescription>Needed now against what the depots make, per minute</CardDescription>
        {data && (
          <CardAction>
            <Verdict badIcon={TriangleAlertIcon} ok={!bad} okText="Keeping up" badText="Falling" />
          </CardAction>
        )}
      </CardHeader>
      <CardContent>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={3}>
          <div className="flex flex-col gap-4">
            {kinds.map((k) => (
              <div key={k.product} className="flex flex-col gap-1.5 text-sm">
                <div className="flex items-center justify-between">
                  <span className="font-medium">{k.name}</span>
                  <span className="tabular-nums text-muted-foreground">
                    needs {fmt(k.neededPerMonth)} · makes {fmt(k.depotsNow)}
                  </span>
                </div>
                <FillMeter quantity={k.stored} capacity={k.capacity} />
                <div className="text-muted-foreground">
                  Last month made {fmt(k.producedLastMonth)}, used {fmt(k.consumedLastMonth)}
                  {k.minutesLeft != null && <span className="text-status-serious"> · lasts about {fmt(k.minutesLeft)} min</span>}
                </div>
                {k.consumers[0] && (
                  <div className="truncate text-muted-foreground">
                    Biggest users: {k.consumers.slice(0, 3).map((c) => `${c.count}× ${c.name}`).join(", ")}
                  </div>
                )}
              </div>
            ))}
            {data && data.depots.length > 0 && (
              <div className="text-sm text-muted-foreground">
                {data.depots.map((d) => `${d.title ?? d.name}${d.boosted ? " (boosted)" : ""}${d.paused ? " (paused)" : ""}`).join(", ")}
              </div>
            )}
          </div>
        </LiveState>
      </CardContent>
    </Card>
  )
}

function UnityCard() {
  const { data, error, isLoading } = useUnity()
  const left = data ? minutesUntilEmpty(data.stored, Math.max(data.changeLastMonth, 0), Math.max(-data.changeLastMonth, 0)) : null
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <ZapIcon className="size-4" />
          Unity
        </CardTitle>
        <CardDescription>Balance, change last month, and where it comes from and goes</CardDescription>
        {data?.available && (
          <CardAction>
            <Verdict badIcon={TriangleAlertIcon} ok={data.changeLastMonth >= 0} okText={`+${fmt(data.changeLastMonth)}/min`} badText={`${fmt(data.changeLastMonth)}/min`} />
          </CardAction>
        )}
      </CardHeader>
      <CardContent>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={3}>
          {data && !data.available ? (
            <p className="text-sm text-muted-foreground">Unity is not used in this game.</p>
          ) : data ? (
            <div className="flex flex-col gap-3 text-sm">
              <FillMeter quantity={data.stored} capacity={data.cap} />
              {left != null && <div className="text-status-serious">Runs out in about {fmt(left)} min at this rate</div>}
              <Breakdown title="Generated" rows={data.generated} />
              <Breakdown title="Spent" rows={data.consumed} />
            </div>
          ) : null}
        </LiveState>
      </CardContent>
    </Card>
  )
}

function Breakdown({ title, rows }: { title: string; rows: { category: string; name: string; lastMonth: number }[] }) {
  if (rows.length === 0) return null
  return (
    <div>
      <div className="font-medium">{title} last month</div>
      <ul className="text-muted-foreground">
        {rows.slice(0, 5).map((r) => (
          <li key={r.category} className="flex justify-between gap-2">
            <span className="truncate">{r.name}</span>
            <span className="tabular-nums">{fmt(r.lastMonth)}</span>
          </li>
        ))}
      </ul>
    </div>
  )
}

/** A running reserve is flagged when it is under half full or empties within this many years. */
const YEARS_WARN = 50

/** Underground reserves under the well pumps; shown on the Overview and the Water page. */
export function WellsCard() {
  const { data, error, isLoading } = useWells()
  const reserves = useMemo(() => (data ? reservesOf(data) : []), [data])
  const falling = reserves.filter((r) => r.running > 0 && (r.percentFull < 50 || (r.yearsLeft != null && r.yearsLeft < YEARS_WARN)))
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <DropletIcon className="size-4" />
          Wells
        </CardTitle>
        <CardDescription>Underground reserves under the pumps, and the rain that refills groundwater</CardDescription>
        {data && (
          <CardAction>
            <Verdict badIcon={TriangleAlertIcon} ok={falling.length === 0} okText="Holding" badText={`${falling.length} falling`} />
          </CardAction>
        )}
      </CardHeader>
      <CardContent>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={3}>
          <div className="flex flex-col gap-4 text-sm">
            {data?.weather && (
              <div className="text-muted-foreground">
                {data.weather.current} now, {data.weather.next.toLowerCase()} next · this year&apos;s rain {data.weather.rainThisYear}%
              </div>
            )}
            {reserves.length === 0 && <p className="text-muted-foreground">No well pumps built.</p>}
            {reserves.map((r, i) => (
              <div key={`${r.product}-${i}`} className="flex flex-col gap-1.5">
                <div className="flex items-center justify-between">
                  <span className="font-medium">{r.name ?? r.product}</span>
                  <span className="tabular-nums text-muted-foreground">
                    {r.running}/{r.pumps.length} pumps · {fmt(r.drawPerMonth)}/min
                  </span>
                </div>
                <FillMeter quantity={r.quantity} capacity={r.capacity} />
                <div className="text-muted-foreground">
                  {!r.refillsFromRain ? (
                    r.drawPerMonth > 0 ? `Never refills: lasts about ${fmt(r.quantity / r.drawPerYear)} years at this draw` : "Never refills"
                  ) : r.yearsLeft != null ? (
                    <span className={r.yearsLeft < YEARS_WARN ? "text-status-serious" : undefined}>
                      Rain puts back {fmt(r.refillThisYear ?? 0)} of {fmt(r.drawPerYear)} drawn this year: about {fmt(r.yearsLeft)} years left
                    </span>
                  ) : (
                    `Rain puts back ${fmt(r.refillThisYear ?? 0)} this year, more than the ${fmt(r.drawPerYear)} drawn`
                  )}
                </div>
              </div>
            ))}
            {data?.depletedPumpSpeed != null && (
              <div className="text-muted-foreground">
                {data.depletedPumpSpeed > 0 ? `An empty reserve slows its pumps to ${data.depletedPumpSpeed}%` : "An empty reserve stops its pumps until it rains"}
              </div>
            )}
          </div>
        </LiveState>
      </CardContent>
    </Card>
  )
}

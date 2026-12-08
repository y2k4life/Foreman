"use client"

import { useMemo } from "react"
import { CartesianGrid, Line, LineChart, XAxis, YAxis } from "recharts"
import { CloudFogIcon, DropletOffIcon, LightbulbIcon, TriangleAlertIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { ChartContainer, ChartLegend, ChartLegendContent, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { Skeleton } from "@/components/ui/skeleton"
import { useHistory, usePopulation, useStats } from "@/hooks/use-coi"
import { fmt } from "@/lib/coi/derive"
import { PERIODS, type Flow, type HealthCause, type ProductStats } from "@/lib/coi/types"

import { Sources } from "./source-list"
import { Verdict } from "./status"

const AIR = "Product_Virtual_PollutedAir"
const WATER = "Product_Virtual_PollutedWater"
const MONTHS = 12
/** Health lost (%) under this is not worth flagging. */
const HEALTH_WARN = 1

/** Air pollution per unit of exhaust or carbon dioxide, by where it goes (the game's recipes). */
const EXHAUST_TO_STACK = 0.5
const EXHAUST_TO_SCRUBBER = 0.2
const EXHAUST_TO_LIME_SCRUBBER = 0.1

const healthOf = (causes: HealthCause[] | undefined, category: string) =>
  causes?.find((c) => c.category === category || c.category === `HealthPointsCat_${category}`)?.change ?? 0

/** Pollution made last month (per minute), from the game's statistics for the virtual product. */
function lastMonth(stats: ProductStats | undefined, id: string): number | undefined {
  const produced = stats?.products[id]?.produced as Flow | undefined
  return produced?.[PERIODS.indexOf("lastMonth")]
}

/**
 * Pollution and what it costs: the health each kind takes from the workers, air and water pollution per minute over
 * the last year, and which buildings and recipes made it. Vehicles and ships show only as health: the game does not
 * break them down.
 */
export function PollutionView() {
  const { data: population, error } = usePopulation()
  const { data: stats } = useStats()
  const causes = population?.health?.causes
  const air = lastMonth(stats, AIR)
  const water = lastMonth(stats, WATER)

  const card = (label: string, category: string, perMinute?: number, what?: string) => {
    const health = healthOf(causes, category)
    return (
      <StatCard
        loading={!population}
        label={label}
        value={population ? `${fmt(health)}%` : "–"}
        badge={population ? <Verdict badIcon={TriangleAlertIcon} ok={health > -HEALTH_WARN} okText="Clean" badText="Costs health" /> : undefined}
        headline="Health lost last month"
        detail={perMinute != null ? `${fmt(perMinute)}/min ${what} last month` : what}
      />
    )
  }

  return (
    <>
      <SectionCards offline={!!error && !population}>
        {card("Air pollution", "AirPollution", air, "from stacks, burners and scrubbers")}
        {card("Water pollution", "WaterPollution", water, "from waste water dumped in the sea")}
        {card("Vehicles", "AirPollutionVehicles", undefined, "Trucks and excavators burning fuel")}
        {card("Ships", "AirPollutionShips", undefined, "Cargo ships and the main ship")}
      </SectionCards>
      <Section>
        <div className="flex flex-col gap-4">
          <PollutionChart />
          <div className="grid grid-cols-1 gap-4 @3xl/main:grid-cols-2 @6xl/main:grid-cols-3">
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2">
                  <CloudFogIcon className="size-4" />
                  Air pollution
                </CardTitle>
                <CardDescription>Smoke stacks, burners and scrubbers, by recipe</CardDescription>
              </CardHeader>
              <CardContent>
                <Sources id={AIR} title="Where it comes from" produced="Made by" consumed="Removed by" />
              </CardContent>
            </Card>
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2">
                  <DropletOffIcon className="size-4" />
                  Water pollution
                </CardTitle>
                <CardDescription>Liquids dumped into the sea, by recipe</CardDescription>
              </CardHeader>
              <CardContent>
                <Sources id={WATER} title="Where it comes from" produced="Made by" consumed="Removed by" />
              </CardContent>
            </Card>
            <Card>
              <CardHeader>
                <CardTitle className="flex items-center gap-2">
                  <LightbulbIcon className="size-4" />
                  Less pollution
                </CardTitle>
                <CardDescription>What the game&apos;s recipes make per unit sent each way</CardDescription>
              </CardHeader>
              <CardContent>
                <ul className="flex flex-col gap-2 text-sm">
                  <li>
                    <span className="font-medium">Exhaust to a smoke stack:</span> {EXHAUST_TO_STACK} air pollution each.
                  </li>
                  <li>
                    <span className="font-medium">Through an exhaust scrubber:</span> {EXHAUST_TO_SCRUBBER} each, counting its carbon
                    dioxide sent to a stack.
                  </li>
                  <li>
                    <span className="font-medium">Through a scrubber on the lime recipe:</span> {EXHAUST_TO_LIME_SCRUBBER} each; it uses
                    limestone and makes slag.
                  </li>
                  <li>
                    <span className="font-medium">Waste water:</span> treated in a water treatment plant (Wastewater treatment research)
                    instead of dumped, it does not pollute.
                  </li>
                </ul>
              </CardContent>
            </Card>
          </div>
        </div>
      </Section>
    </>
  )
}

const CHART_CONFIG = {
  air: { label: "Air pollution", color: "var(--chart-1)" },
  water: { label: "Water pollution", color: "var(--chart-2)" },
} satisfies ChartConfig

/** Air and water pollution made per month (= per minute) over the last year, finished months only. */
function PollutionChart() {
  const { data, error } = useHistory([AIR, WATER], MONTHS)
  const points = useMemo(() => {
    if (!data) return []
    // Each series ends with the month in progress; leave it out so the last point is a full month.
    const full = (id: string) => (data.products[id]?.produced ?? []).slice(0, -1)
    const air = full(AIR)
    const water = full(WATER)
    const length = Math.max(air.length, water.length)
    return Array.from({ length }, (_, i) => ({ month: i - length, air: air[i] ?? null, water: water[i] ?? null }))
  }, [data])

  return (
    <Card>
      <CardHeader>
        <CardTitle>Pollution per month</CardTitle>
        <CardDescription>Air and water pollution made each month over the last year, per minute</CardDescription>
      </CardHeader>
      <CardContent>
        {error ? (
          <p className="text-sm text-muted-foreground">History is not available.</p>
        ) : !data ? (
          <Skeleton className="h-56 w-full" />
        ) : points.length === 0 ? (
          <p className="text-sm text-muted-foreground">No full month recorded yet.</p>
        ) : (
          <ChartContainer config={CHART_CONFIG} className="aspect-auto h-56 w-full" aria-label="Air and water pollution per month over the last year">
            <LineChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
              <CartesianGrid vertical={false} />
              <XAxis dataKey="month" tickLine={false} axisLine={false} tickFormatter={(m: number) => `${m}`} />
              <YAxis tickLine={false} axisLine={false} width={40} />
              <ChartTooltip content={<ChartTooltipContent labelFormatter={(_, p) => `${-(p[0]?.payload.month ?? 0)} months ago`} />} />
              <Line dataKey="air" type="monotone" stroke="var(--color-air)" strokeWidth={2} dot={false} connectNulls />
              <Line dataKey="water" type="monotone" stroke="var(--color-water)" strokeWidth={2} dot={false} connectNulls />
              <ChartLegend content={<ChartLegendContent />} />
            </LineChart>
          </ChartContainer>
        )}
      </CardContent>
    </Card>
  )
}

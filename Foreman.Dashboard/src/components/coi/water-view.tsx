"use client"

import { useMemo } from "react"
import { DropletIcon, DropletOffIcon, TriangleAlertIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { useNames, usePopulation, useStats, useWells } from "@/hooks/use-coi"
import { fmt, pct, productRows, reservesOf } from "@/lib/coi/derive"
import type { HealthCause, Population } from "@/lib/coi/types"

import { WellsCard } from "./base-resources"
import { Sources } from "./source-list"
import { Verdict } from "./status"

const WATER = "Product_Water"
const WASTE_WATER = "Product_WasteWater"
/** A groundwater reserve is flagged when it empties within this many years (same as the Overview's wells card). */
const YEARS_WARN = 50
/** Water pollution under this much health (%) is not worth flagging. */
const POLLUTION_WARN = 1

const cause = (causes: HealthCause[] | undefined, key: string) => causes?.find((c) => c.category.includes(key))

/** The lowest share of the water need met last month over all settlements, or null without settlements. */
function waterNeedMet(population: Population | undefined): number | null {
  const met = (population?.settlements ?? []).flatMap((s) => s.needs.filter((n) => n.need === "WaterNeed").map((n) => n.metLastMonth))
  return met.length ? Math.min(...met) : null
}

/**
 * Water in one place: the stock and its flow, the settlement's water need, the groundwater reserves, and the waste
 * water the settlement makes with the health it costs when dumped.
 */
export function WaterView() {
  const { data: stats, error } = useStats()
  const names = useNames()
  const { data: population } = usePopulation()
  const { data: wells } = useWells()

  const water = useMemo(() => (stats ? productRows(stats, names).find((r) => r.id === WATER) : undefined), [stats, names])
  const waste = useMemo(() => (stats ? productRows(stats, names).find((r) => r.id === WASTE_WATER) : undefined), [stats, names])
  const capacity = stats?.products[WATER]?.storageCapacity ?? 0
  const needMet = waterNeedMet(population)
  const needBonus = cause(population?.health?.causes, "WaterNeed")
  const pollution = cause(population?.health?.causes, "WaterPollution")
  const reserves = useMemo(() => (wells ? reservesOf(wells).filter((r) => r.product === WATER) : []), [wells])
  const falling = reserves.filter((r) => r.running > 0 && (r.percentFull < 50 || (r.yearsLeft != null && r.yearsLeft < YEARS_WARN)))
  const soonest = reserves.reduce<number | null>((min, r) => (r.yearsLeft != null && (min == null || r.yearsLeft < min) ? r.yearsLeft : min), null)

  return (
    <>
      <SectionCards offline={!!error && !stats}>
        <StatCard
          loading={!stats}
          label="Water stock"
          value={water ? fmt(water.stored) : "–"}
          badge={water ? <Verdict badIcon={TriangleAlertIcon} ok={water.trend !== "runningOut"} okText="Holds" badText="Running out" /> : undefined}
          headline={water ? `Made ${fmt(water.made)}/min, used ${fmt(water.used)}/min last month` : undefined}
          detail={water?.minutesLeft != null ? `Empty in about ${fmt(water.minutesLeft)} min at the year's rate` : capacity > 0 ? `Storage holds ${fmt(capacity)}` : undefined}
        />
        <StatCard
          loading={!population}
          label="Settlement water"
          value={needMet != null ? pct(needMet) : "–"}
          badge={needMet != null ? <Verdict badIcon={DropletOffIcon} ok={needMet >= 100} okText="Met" badText="Short" /> : undefined}
          headline="Water need met last month"
          detail={needBonus ? `${needBonus.change >= 0 ? "+" : ""}${fmt(needBonus.change)}% health from water` : undefined}
        />
        <StatCard
          loading={!wells}
          label="Groundwater"
          value={wells ? `${reserves.length - falling.length} of ${reserves.length}` : "–"}
          badge={wells && reserves.length > 0 ? <Verdict badIcon={TriangleAlertIcon} ok={falling.length === 0} okText="Holding" badText={`${falling.length} falling`} /> : undefined}
          headline={reserves.length === 0 ? "No groundwater pumps" : "Reserves holding against the pumps"}
          detail={soonest != null ? `Soonest empty in about ${fmt(soonest)} years` : reserves.length > 0 ? "Rain puts back at least what is drawn" : undefined}
        />
        <StatCard
          loading={!population}
          label="Water pollution"
          value={pollution ? `${fmt(pollution.change)}%` : population ? "0%" : "–"}
          badge={population ? <Verdict badIcon={TriangleAlertIcon} ok={!pollution || pollution.change > -POLLUTION_WARN} okText="Clean" badText="Costs health" /> : undefined}
          headline={waste ? `Waste water ${fmt(waste.made)}/min from the settlement` : "Health lost to dumped waste water"}
          detail="Treated waste water does not pollute (Wastewater treatment research)"
        />
      </SectionCards>
      <Section>
        <div className="grid grid-cols-1 gap-4 @3xl/main:grid-cols-2 @6xl/main:grid-cols-3">
          <WellsCard />
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <DropletIcon className="size-4" />
                Water
              </CardTitle>
              <CardDescription>Pumps, desalination and condensation against farms, boilers, the settlement and machines</CardDescription>
            </CardHeader>
            <CardContent>
              <Sources id={WATER} title="Sources and uses" produced="Made by" consumed="Used by" />
            </CardContent>
          </Card>
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <DropletOffIcon className="size-4" />
                Waste water
              </CardTitle>
              <CardDescription>What the settlement returns, and where it goes: dumped into the sea it pollutes the water</CardDescription>
            </CardHeader>
            <CardContent>
              <Sources id={WASTE_WATER} title="Made and disposed" produced="Made by" consumed="Disposed by" />
            </CardContent>
          </Card>
        </div>
      </Section>
    </>
  )
}

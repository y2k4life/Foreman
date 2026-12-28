"use client"

import { useMemo } from "react"
import { Bar, BarChart, CartesianGrid, Cell, Line, LineChart, ReferenceLine, XAxis, YAxis } from "recharts"
import { CarrotIcon, HeartPulseIcon, SproutIcon, TriangleAlertIcon, UtensilsIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { ChartContainer, ChartLegend, ChartLegendContent, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { Skeleton } from "@/components/ui/skeleton"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useFarms, useGameData, useGameState, useHistory, useNames, usePopulation, useStats, useVitals } from "@/hooks/use-coi"
import { CHART_FORECAST, forecastKey, forecastKeys, withForecast } from "@/lib/coi/chart-forecast"
import { fmt, readableId, type Names } from "@/lib/coi/derive"
import type { Farms, GameData, GameState, Population, ProductStats, VitalsFood } from "@/lib/coi/types"

import { FillMeter } from "./fill-meter"
import { LiveState } from "./live-state"
import { ProtoIcon } from "./proto-icon"
import { Verdict } from "./status"

/** The game's food categories in the order its food market lists them. Treats give Unity but no health. */
const CATEGORIES = ["FoodCategory_Carbs", "FoodCategory_Protein", "FoodCategory_Vitamins", "FoodCategory_Treats"] as const
const CATEGORY_COLOR: Record<string, string> = {
  FoodCategory_Carbs: "var(--chart-1)",
  FoodCategory_Protein: "var(--chart-2)",
  FoodCategory_Vitamins: "var(--chart-3)",
  FoodCategory_Treats: "var(--chart-4)",
}
const categoryName = (category: string) => category.replace(/^FoodCategory_/, "")
const categoryOrder = (category: string) => {
  const i = (CATEGORIES as readonly string[]).indexOf(category)
  return i < 0 ? CATEGORIES.length : i
}
/** A food that empties within this many minutes (= game months) is flagged. */
const SOON_MINUTES = 60
const MONTHS = 12

/** One food the settlement eats, has, or makes: the vitals' made vs eaten, and the market shelf vs the rest of the stock. */
type FoodRow = VitalsFood & {
  /** In the settlements' food markets. */
  onShelf: number
  shelfCapacity: number
  /** Everywhere else (storages, machines' buffers): the game's stock minus the shelves. */
  inStorage: number
}

function foodRows(foods: VitalsFood[], population: Population | undefined, stats: ProductStats | undefined): FoodRow[] {
  const shelves = new Map<string, { stored: number; capacity: number }>()
  for (const settlement of population?.settlements ?? [])
    for (const f of settlement.foods) {
      const shelf = shelves.get(f.product) ?? { stored: 0, capacity: 0 }
      shelves.set(f.product, { stored: shelf.stored + f.stored, capacity: shelf.capacity + f.capacity })
    }
  return foods
    .map((f) => {
      const shelf = shelves.get(f.product) ?? { stored: 0, capacity: 0 }
      const total = stats?.products[f.product]?.stored ?? f.stored
      return { ...f, onShelf: shelf.stored, shelfCapacity: shelf.capacity, inStorage: Math.max(0, total - shelf.stored) }
    })
    .filter((f) => f.eaten > 0 || f.average > 0 || f.onShelf > 0 || f.inStorage > 0)
    .sort((a, b) => categoryOrder(a.category) - categoryOrder(b.category) || b.eaten - a.eaten)
}

/**
 * Food in one place: what each category eats against what is made, which food belongs to which category, how many
 * workers one farm feeds with each crop, the stock over the last year, and each food on the market shelf vs in storage.
 */
export function FoodView() {
  const { data: vitals, error, isLoading } = useVitals()
  const { data: population } = usePopulation()
  const { data: stats } = useStats()
  const names = useNames()
  const rows = useMemo(() => foodRows(vitals?.foods ?? [], population, stats), [vitals, population, stats])

  const foodHealth = population?.health?.causes.find((c) => c.category.endsWith("Food"))
  const healthCategories = CATEGORIES.filter((c) => c !== "FoodCategory_Treats")
  const covered = healthCategories.filter((c) => rows.some((r) => r.category === c && r.onShelf > 0))
  const soonest = rows
    .filter((r) => r.eaten > 0 && r.realMinutesLeft != null && r.average < r.eaten)
    .sort((a, b) => (a.realMinutesLeft ?? 0) - (b.realMinutesLeft ?? 0))[0]

  return (
    <>
      <SectionCards offline={!!error && !vitals}>
        <StatCard
          loading={!population}
          label="Workers"
          value={population ? fmt(population.population, 0) : "–"}
          badge={population ? <Verdict badIcon={TriangleAlertIcon} ok={!population.starving} okText="Fed" badText="Starving" /> : undefined}
          headline={population ? `${fmt(population.monthsOfFood, 0)} months of food in the markets` : undefined}
          detail="The game counts only food on the market shelves"
        />
        <StatCard
          loading={!vitals}
          label="Categories on sale"
          value={vitals ? `${covered.length} of ${healthCategories.length}` : "–"}
          badge={vitals ? <Verdict badIcon={TriangleAlertIcon} ok={covered.length === healthCategories.length} okText="All" badText="Missing" /> : undefined}
          headline={`Carbs, protein and vitamins each give health`}
          detail={
            covered.length < healthCategories.length
              ? `Missing: ${healthCategories.filter((c) => !covered.includes(c)).map(categoryName).join(", ")}`
              : "Treats give Unity, not health"
          }
        />
        <StatCard
          loading={!population}
          label="Health from food"
          value={foodHealth ? `+${fmt(foodHealth.change)}%` : population ? "0%" : "–"}
          badge={foodHealth ? <Verdict ok={foodHealth.change >= foodHealth.max} okText="Full" badText={`of ${fmt(foodHealth.max)}%`} /> : undefined}
          headline="Last month, from the categories that fed their share"
          detail="Two foods in one category give no more health, but cover for each other"
        />
        <StatCard
          loading={!vitals}
          label="Runs out first"
          value={soonest ? names(soonest.product) : vitals ? "Nothing" : "–"}
          badge={
            vitals ? (
              <Verdict badIcon={TriangleAlertIcon} ok={!soonest || (soonest.realMinutesLeft ?? 0) > SOON_MINUTES} okText={soonest ? "Not soon" : "Keeps up"} badText="Soon" />
            ) : undefined
          }
          headline={soonest ? `Eaten ${fmt(soonest.eaten)}/min, made ${fmt(soonest.average)}/min` : "Every food eaten is made fast enough"}
          detail={soonest?.realMinutesLeft != null ? `Stock lasts about ${fmt(soonest.realMinutesLeft, 0)} min` : undefined}
        />
      </SectionCards>
      <Section>
        <div className="flex flex-col gap-4">
          <div className="grid grid-cols-1 gap-4 @5xl/main:grid-cols-2">
            <CategoryChart rows={rows} loading={!vitals} />
            <CropChart names={names} />
          </div>
          <StockChart rows={rows} names={names} />
          <Card>
            <CardHeader>
              <CardTitle className="flex items-center gap-2">
                <UtensilsIcon className="size-4" />
                Foods
              </CardTitle>
              <CardDescription>
                Eaten against made (what was actually made, averaged over the last 24 game months), on the market shelf and in storage
              </CardDescription>
            </CardHeader>
            <CardContent>
              <LiveState error={error} isLoading={isLoading} hasData={!!vitals} rows={5}>
                <FoodTable rows={rows} names={names} />
              </LiveState>
            </CardContent>
          </Card>
          <WhatCounts names={names} />
        </div>
      </Section>
    </>
  )
}

const BALANCE_CONFIG = {
  eaten: { label: "Eaten", color: "var(--chart-2)" },
  made: { label: "Made", color: "var(--chart-1)" },
} satisfies ChartConfig

/** Eaten vs made per category, per minute. A category is fine when its made bar reaches its eaten bar. */
function CategoryChart({ rows, loading }: { rows: FoodRow[]; loading: boolean }) {
  const points = CATEGORIES.map((category) => {
    const foods = rows.filter((r) => r.category === category)
    return {
      category: categoryName(category),
      eaten: foods.reduce((sum, f) => sum + f.eaten, 0),
      made: foods.reduce((sum, f) => sum + f.average, 0),
    }
  })
  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <HeartPulseIcon className="size-4" />
          Eaten vs made, by category
        </CardTitle>
        <CardDescription>Per minute. Workers split evenly over the categories on sale; any food in a category counts for it</CardDescription>
      </CardHeader>
      <CardContent>
        {loading ? (
          <Skeleton className="h-56 w-full" />
        ) : (
          <ChartContainer config={BALANCE_CONFIG} className="aspect-auto h-56 w-full" aria-label="Food eaten and made per category">
            <BarChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
              <CartesianGrid vertical={false} />
              <XAxis dataKey="category" tickLine={false} axisLine={false} tickMargin={8} />
              <YAxis tickLine={false} axisLine={false} width={40} tickFormatter={(v: number) => fmt(v, 0)} />
              <ChartTooltip content={<ChartTooltipContent formatter={(v, name) => `${BALANCE_CONFIG[name as keyof typeof BALANCE_CONFIG]?.label ?? name}: ${fmt(Number(v))}/min`} />} />
              <Bar dataKey="eaten" fill="var(--color-eaten)" radius={4} />
              <Bar dataKey="made" fill="var(--color-made)" radius={4} />
              <ChartLegend content={<ChartLegendContent />} />
            </BarChart>
          </ChartContainer>
        )}
      </CardContent>
    </Card>
  )
}

type CropPoint = {
  label: string
  category: string
  people: number
  food: string
  perMonth: number
  fertility: number
  water: number
}

/** The farm type the player has most of, or the first one the game data knows. */
function mainFarm(farms: Farms | undefined, data: GameData): string | undefined {
  const counts = new Map<string, number>()
  for (const f of farms?.farms ?? []) if (f.constructed) counts.set(f.building, (counts.get(f.building) ?? 0) + 1)
  const best = [...counts].sort((a, b) => b[1] - a[1])[0]
  return best?.[0] ?? data.farming.farmCrops[0]?.farm
}

/**
 * How many workers one farm feeds growing only this crop, at full fertility and the save's farm yield and food
 * consumption. A crop that is not a food itself counts through one unlocked recipe (soybeans to tofu).
 */
function cropPoints(data: GameData, state: GameState | undefined, farm: string, names: Names): CropPoint[] {
  const foods = new Map(data.settlement.foods.map((f) => [f.product, f]))
  const unlocked = state ? new Set(state.unlockedRecipes) : undefined
  const yieldPct = state?.multipliers.farmYieldPct ?? 100
  const eatPct = state?.multipliers.foodConsumptionPct ?? 100
  const points: CropPoint[] = []
  for (const crop of data.farming.farmCrops) {
    if (crop.farm !== farm || (state?.unlockedCrops && !state.unlockedCrops.includes(crop.crop))) continue
    let food = foods.get(crop.product)
    let ratio = 1
    if (!food) {
      for (const recipe of data.recipes) {
        if (unlocked && !unlocked.has(recipe.key)) continue
        const input = recipe.inputs.find((i) => i.product === crop.product)
        const output = recipe.outputs.find((o) => foods.has(o.product))
        if (input && output && input.quantity > 0) {
          food = foods.get(output.product)
          ratio = output.quantity / input.quantity
          break
        }
      }
    }
    if (!food || food.per100PopsPerMonth <= 0) continue
    const perMonth = (crop.yieldPerMonth * yieldPct) / 100
    const eatenPer100 = (food.per100PopsPerMonth * eatPct) / 100
    const label = food.product === crop.product ? names(crop.product) : `${names(crop.product)} → ${names(food.product)}`
    points.push({
      label,
      category: food.category,
      people: Math.round(((perMonth * ratio) / eatenPer100) * 100),
      food: food.product,
      perMonth,
      fertility: crop.fertilityPerDayPct,
      water: crop.waterPerDay * 30,
    })
  }
  return points.sort((a, b) => b.people - a.people)
}

const CROP_CONFIG = { people: { label: "Workers fed" } } satisfies ChartConfig

/** Workers one farm feeds with each crop, colored by food category: which crop is the better use of a farm. */
function CropChart({ names }: { names: Names }) {
  const { data, error } = useGameData()
  const { data: state } = useGameState()
  const { data: farms } = useFarms()
  const farm = data ? mainFarm(farms, data) : undefined
  const points = useMemo(() => (data && farm ? cropPoints(data, state, farm, names) : []), [data, state, farm, names])

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <SproutIcon className="size-4" />
          Workers one farm feeds
        </CardTitle>
        <CardDescription>
          {farm ? names(farm) : "Farm"} growing only that crop, at full fertility and this save&apos;s yield and food consumption
        </CardDescription>
      </CardHeader>
      <CardContent>
        {error ? (
          <p className="text-sm text-muted-foreground">Game data is not available.</p>
        ) : !data ? (
          <Skeleton className="h-56 w-full" />
        ) : points.length === 0 ? (
          <p className="text-sm text-muted-foreground">No food crop unlocked.</p>
        ) : (
          <>
            <ChartContainer config={CROP_CONFIG} className="aspect-auto w-full" style={{ height: 40 + points.length * 36 }} aria-label="Workers one farm feeds per crop">
              <BarChart data={points} layout="vertical" margin={{ left: 8, right: 16 }}>
                <CartesianGrid horizontal={false} />
                <XAxis type="number" tickLine={false} axisLine={false} tickFormatter={(v: number) => fmt(v, 0)} />
                <YAxis type="category" dataKey="label" tickLine={false} axisLine={false} width={130} />
                <ChartTooltip
                  content={
                    <ChartTooltipContent
                      hideIndicator
                      formatter={(_, __, item) => {
                        const p = item.payload as CropPoint
                        return (
                          <div className="flex flex-col gap-0.5">
                            <span className="font-medium tabular-nums">{fmt(p.people, 0)} workers ({categoryName(p.category)})</span>
                            <span className="text-muted-foreground tabular-nums">{fmt(p.perMonth)} a month from the farm</span>
                            <span className="text-muted-foreground tabular-nums">
                              Fertility {fmt(p.fertility, 2)}%/day, water {fmt(p.water, 0)}/month
                            </span>
                          </div>
                        )
                      }}
                    />
                  }
                />
                <Bar dataKey="people" radius={4}>
                  {points.map((p) => (
                    <Cell key={p.label} fill={CATEGORY_COLOR[p.category] ?? "var(--chart-5)"} />
                  ))}
                </Bar>
              </BarChart>
            </ChartContainer>
            <CategoryLegend />
          </>
        )}
      </CardContent>
    </Card>
  )
}

function CategoryLegend() {
  return (
    <div className="mt-2 flex flex-wrap justify-center gap-4 text-xs text-muted-foreground">
      {CATEGORIES.map((c) => (
        <span key={c} className="flex items-center gap-1.5">
          <span className="size-2 rounded-[2px]" style={{ background: CATEGORY_COLOR[c] }} />
          {categoryName(c)}
        </span>
      ))}
    </div>
  )
}

const STOCK_COLORS = ["var(--chart-1)", "var(--chart-2)", "var(--chart-3)", "var(--chart-4)", "var(--chart-5)"]

/** Each food's stock (shelves and storage) at the end of each month over the last year: falling lines run out. */
function StockChart({ rows, names }: { rows: FoodRow[]; names: Names }) {
  const ids = useMemo(() => rows.filter((r) => r.eaten > 0).map((r) => r.product), [rows])
  const { data, error } = useHistory(ids, MONTHS, ["stored"])
  const config = useMemo(
    () =>
      Object.fromEntries(
        ids.flatMap((id, i) => {
          const color = STOCK_COLORS[i % STOCK_COLORS.length]
          return [
            [id, { label: names(id), color }],
            [forecastKey(id), { label: `${names(id)} (forecast)`, color }],
          ]
        }),
      ) satisfies ChartConfig,
    [ids, names],
  )
  // The last year solid, then the next months dotted if each food's trend keeps going.
  const points = useMemo(() => {
    if (!data) return []
    const length = Math.max(0, ...ids.map((id) => data.products[id]?.stored?.length ?? 0))
    const real = Array.from({ length }, (_, i) => ({
      month: i - (length - 1),
      ...Object.fromEntries(ids.map((id) => [id, data.products[id]?.stored?.[i] ?? null])),
    }))
    return withForecast(real, ids, (k) => ({ month: k }))
  }, [data, ids])
  const dotted = useMemo(() => forecastKeys(points, ids), [points, ids])

  return (
    <Card>
      <CardHeader>
        <CardTitle className="flex items-center gap-2">
          <CarrotIcon className="size-4" />
          Food stock over the last year
        </CardTitle>
        <CardDescription>Each food eaten, on the shelves and in storage, at the end of each month. A falling line is eaten faster than it is made; dotted, the next {CHART_FORECAST} months if it keeps going</CardDescription>
      </CardHeader>
      <CardContent>
        {error ? (
          <p className="text-sm text-muted-foreground">History is not available.</p>
        ) : ids.length === 0 ? (
          <p className="text-sm text-muted-foreground">No food eaten yet.</p>
        ) : !data ? (
          <Skeleton className="h-56 w-full" />
        ) : (
          <ChartContainer config={config} className="aspect-auto h-56 w-full" aria-label="Stock of each food over the last year">
            <LineChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
              <CartesianGrid vertical={false} />
              <XAxis
                dataKey="month"
                type="number"
                domain={["dataMin", "dataMax"]}
                allowDecimals={false}
                tickLine={false}
                axisLine={false}
                tickFormatter={(m: number) => (m === 0 ? "now" : m > 0 ? `+${m}` : `${m}`)}
              />
              <YAxis tickLine={false} axisLine={false} width={40} tickFormatter={(v: number) => fmt(v, 0)} />
              <ChartTooltip content={<ChartTooltipContent labelFormatter={(_, p) => monthsAgo(p[0]?.payload.month ?? 0)} />} />
              {ids.map((id) => (
                <Line key={id} dataKey={id} type="monotone" stroke={`var(--color-${id})`} strokeWidth={2} dot={false} connectNulls />
              ))}
              {dotted.length > 0 && <ReferenceLine x={0} stroke="var(--muted-foreground)" strokeOpacity={0.6} />}
              {dotted.map((id) => (
                <Line
                  key={forecastKey(id)}
                  dataKey={forecastKey(id)}
                  type="linear"
                  stroke={`var(--color-${id})`}
                  strokeWidth={2}
                  strokeDasharray="2 3"
                  dot={false}
                  legendType="none"
                  isAnimationActive={false}
                />
              ))}
              <ChartLegend content={<ChartLegendContent />} />
            </LineChart>
          </ChartContainer>
        )}
      </CardContent>
    </Card>
  )
}

const monthsAgo = (month: number) => (month === 0 ? "Now" : month > 0 ? `In ${month} months (forecast)` : `${-month} months ago`)

function FoodTable({ rows, names }: { rows: FoodRow[]; names: Names }) {
  if (rows.length === 0) return <p className="text-sm text-muted-foreground">No food eaten or made yet.</p>
  return (
    <div className="overflow-x-auto">
      <Table>
        <TableHeader className="bg-muted">
          <TableRow>
            <TableHead>Food</TableHead>
            <TableHead className="text-right">Eaten /min</TableHead>
            <TableHead className="text-right">Made /min</TableHead>
            <TableHead className="w-40">On the shelf</TableHead>
            <TableHead className="text-right">In storage</TableHead>
            <TableHead className="text-right">Lasts</TableHead>
            <TableHead>Note</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {rows.map((r, i) => {
            const first = i === 0 || rows[i - 1].category !== r.category
            const short = r.eaten > 0 && r.average < r.eaten
            return (
              <TableRow key={r.product} className={first && i > 0 ? "border-t-2" : undefined}>
                <TableCell>
                  <div className="flex items-center gap-2">
                    <ProtoIcon id={r.product} className="size-5" />
                    <div className="flex flex-col">
                      <span>{names(r.product)}</span>
                      <span className="text-xs" style={{ color: CATEGORY_COLOR[r.category] }}>
                        {categoryName(r.category)}
                      </span>
                    </div>
                  </div>
                </TableCell>
                <TableCell className="text-right tabular-nums">{fmt(r.eaten)}</TableCell>
                <TableCell className={`text-right tabular-nums ${short ? "text-destructive" : ""}`}>{fmt(r.average)}</TableCell>
                <TableCell>
                  {r.shelfCapacity > 0 ? (
                    <div className="flex flex-col gap-1">
                      <span className="text-xs tabular-nums">
                        {fmt(r.onShelf, 0)} / {fmt(r.shelfCapacity, 0)}
                      </span>
                      <FillMeter quantity={r.onShelf} capacity={r.shelfCapacity} />
                    </div>
                  ) : (
                    <span className="text-xs text-muted-foreground">Not in a market</span>
                  )}
                </TableCell>
                <TableCell className="text-right tabular-nums">{fmt(r.inStorage, 0)}</TableCell>
                <TableCell className="text-right tabular-nums">{r.realMinutesLeft != null && short ? `${fmt(r.realMinutesLeft, 0)} min` : "–"}</TableCell>
                <TableCell className="max-w-64 text-xs text-muted-foreground">{r.verdict}</TableCell>
              </TableRow>
            )
          })}
        </TableBody>
      </Table>
    </div>
  )
}

/** Every food the game has, by category, with how much 100 workers eat a month and the Unity it gives. */
function WhatCounts({ names }: { names: Names }) {
  const { data } = useGameData()
  const { data: state } = useGameState()
  const eatPct = state?.multipliers.foodConsumptionPct ?? 100
  return (
    <Card>
      <CardHeader>
        <CardTitle>Which food counts as what</CardTitle>
        <CardDescription>
          Eaten per 100 workers a month in this save{eatPct !== 100 ? ` (${fmt(eatPct, 0)}% food consumption)` : ""}: less eaten
          means each unit feeds more workers. Unity per food delivered
        </CardDescription>
      </CardHeader>
      <CardContent>
        {!data ? (
          <Skeleton className="h-32 w-full" />
        ) : (
          <div className="grid grid-cols-1 gap-4 @3xl/main:grid-cols-2 @6xl/main:grid-cols-4">
            {CATEGORIES.map((category) => {
              const foods = data.settlement.foods
                .filter((f) => f.category === category)
                .sort((a, b) => a.per100PopsPerMonth - b.per100PopsPerMonth)
              const health = foods[0]?.categoryHasHealthBenefit ?? category !== "FoodCategory_Treats"
              return (
                <div key={category} className="flex flex-col gap-2 rounded-md border p-3">
                  <div className="flex items-baseline justify-between">
                    <span className="font-medium" style={{ color: CATEGORY_COLOR[category] }}>
                      {categoryName(category)}
                    </span>
                    <span className="text-xs text-muted-foreground">{health ? "gives health" : "Unity only"}</span>
                  </div>
                  {foods.map((f) => (
                    <div key={f.product} className="flex items-center gap-2 text-sm">
                      <ProtoIcon id={f.product} className="size-4" />
                      <span className="truncate">{names(f.product) || readableId(f.product)}</span>
                      <span className="ml-auto tabular-nums">{fmt((f.per100PopsPerMonth * eatPct) / 100, 2)}</span>
                      <span className="w-14 text-right text-xs text-muted-foreground tabular-nums">{fmt(f.unityProvided, 2)} U</span>
                    </div>
                  ))}
                </div>
              )
            })}
          </div>
        )}
      </CardContent>
    </Card>
  )
}

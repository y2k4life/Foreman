"use client"

import { useMemo, useState } from "react"
import { CartesianGrid, Line, LineChart, ReferenceArea, XAxis, YAxis } from "recharts"
import { CircleCheckIcon, CirclePauseIcon, InfoIcon, ZapOffIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { ChartContainer, ChartLegend, ChartLegendContent, ChartTooltip, ChartTooltipContent, type ChartConfig } from "@/components/ui/chart"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useNetwork, usePower } from "@/hooks/use-coi"
import { fmt, pct, type Graph } from "@/lib/coi/derive"
import type { Power, PowerGenerator, PowerRecent, Shaft, SteamBoiler, Turbine } from "@/lib/coi/types"

import { LiveState } from "./live-state"
import { SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { ProductivityBar } from "./productivity-bar"
import { StatusBadge, Verdict } from "./status"

// Auto-balance thresholds from the game (Shaft.cs, MechPowerGeneratorFromProduct.cs).
const AUTO_BALANCE_STOP = 80
const AUTO_BALANCE_START = 35
const GENERATOR_CUT = 25
/** Seconds a turbine needs to spin up from stopped to full power. */
const SPIN_UP_SECONDS = 27

const mw = (kw: number) => `${fmt(kw / 1000, 1)} MW`
const label = (b: { id: number; name: string; title?: string }) => `${b.title ?? b.name} (${b.id})`

export function PowerView() {
  const { data, error, isLoading } = usePower()
  const { graph } = useNetwork()
  const recent = data?.recent
  const turbines = useMemo(() => data?.shafts.flatMap((s) => s.turbines) ?? [], [data])
  const balanced = turbines.filter((t) => t.autoBalance && t.constructed && !t.paused).length
  const findings = useMemo(() => (data ? findingsOf(data, graph) : []), [data, graph])

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard
          loading={!data}
          label="Capacity now"
          value={data?.grid ? mw(data.grid.capacityKw) : "–"}
          headline={data?.grid ? `Demand ${mw(data.grid.demandKw)}, used ${mw(data.grid.consumedKw)}` : undefined}
          detail={data?.grid ? `All generators at full: ${mw(data.grid.maxCapacityKw)}` : undefined}
        />
        <StatCard
          loading={!data}
          label="Power drops"
          value={recent && recent.seconds > 0 ? pct(recent.shortPct) : "–"}
          badge={recent && recent.seconds > 0 ? <Verdict ok={recent.shortTicks === 0} okText="Steady" badText="Short" /> : undefined}
          headline={recent && recent.seconds > 0
            ? recent.shortTicks > 0 ? `${recent.shortSpells} spells, longest ${recent.longestSpellSeconds} s` : "Demand met every step"
            : "Sampling starts when the game loads"}
          detail={recent && recent.seconds > 0 ? `Steps short of power, last ${recent.seconds} game seconds` : undefined}
        />
        <StatCard
          loading={!data}
          label="Lowest margin"
          value={recent && recent.seconds > 0 ? mw(recent.marginMinKw) : "–"}
          headline={recent && recent.seconds > 0 ? `Peak demand ${mw(recent.demandMaxKw)}` : undefined}
          detail={recent && recent.seconds > 0 ? `Lowest capacity ${mw(recent.capacityMinKw)}` : undefined}
        />
        <StatCard
          loading={!data}
          label="Auto-balance"
          value={`${balanced} of ${turbines.length}`}
          badge={turbines.length > 1 ? <Verdict ok={balanced < turbines.length} okText="Mixed" badText="All on" /> : undefined}
          headline="Turbines that stop when the shaft is full"
          detail={`They restart at ${AUTO_BALANCE_START}% charge and need ~${SPIN_UP_SECONDS} s`}
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          {data && (
            <div className="flex flex-col gap-4">
              {recent && <GridChart recent={recent} />}
              {findings.length > 0 && <FindingsCard findings={findings} />}
              {data.shafts
                .filter((s) => s.turbines.length > 0)
                .map((s) => (
                  <PlantCard key={s.id} shaft={s} boilers={boilersOf(s, data.boilers, graph)} spinUpKnown={data.spinUpKnown} />
                ))}
              <ConsumersCard power={data} />
            </div>
          )}
        </LiveState>
      </Section>
    </>
  )
}

const GRID_CONFIG = {
  capacity: { label: "Capacity (lowest step)", color: "var(--chart-1)" },
  demand: { label: "Demand (highest step)", color: "var(--chart-2)" },
} satisfies ChartConfig

/** Capacity against demand for each game second, with the seconds short of power shaded. */
function GridChart({ recent }: { recent: PowerRecent }) {
  const series = useMemo(() => recent.series ?? [], [recent.series])
  const points = useMemo(
    () => series.map((s, i) => ({ second: i - series.length + 1, capacity: s.capacityMinKw / 1000, demand: s.demandMaxKw / 1000 })),
    [series],
  )
  // Consecutive short seconds become one shaded band.
  const bands = useMemo(() => {
    const result: { from: number; to: number }[] = []
    series.forEach((s, i) => {
      if (s.shortTicks === 0) return
      const x = i - series.length + 1
      const last = result.at(-1)
      if (last && last.to === x - 0.5) last.to = x + 0.5
      else result.push({ from: x - 0.5, to: x + 0.5 })
    })
    return result
  }, [series])

  return (
    <Card>
      <CardHeader>
        <CardTitle>Capacity and demand</CardTitle>
        <CardDescription>
          Each game second, the lowest capacity and the highest demand of its 10 steps, for the last {recent.seconds} s.
          {bands.length > 0 && " Shaded seconds were short of power: machines there slowed down."}
        </CardDescription>
      </CardHeader>
      <CardContent>
        {points.length === 0 ? (
          <p className="text-sm text-muted-foreground">No samples yet: the mod samples every step from when the game loads.</p>
        ) : (
          <>
            <ChartContainer
              config={GRID_CONFIG}
              className="aspect-auto h-64 w-full"
              aria-label={`Capacity against demand over ${recent.seconds} seconds; short of power in ${pct(recent.shortPct)} of steps`}
            >
              <LineChart data={points} margin={{ left: 0, right: 8, top: 8 }}>
                <CartesianGrid vertical={false} />
                {bands.map((b) => (
                  <ReferenceArea key={b.from} x1={b.from} x2={b.to} fill="var(--status-critical)" fillOpacity={0.15} strokeOpacity={0} />
                ))}
                <XAxis
                  dataKey="second"
                  type="number"
                  domain={["dataMin", "dataMax"]}
                  tickLine={false}
                  axisLine={false}
                  tickMargin={8}
                  minTickGap={32}
                  tickFormatter={(v: number) => (v === 0 ? "now" : `${v} s`)}
                />
                <YAxis tickLine={false} axisLine={false} width={60} tickFormatter={(v: number) => `${fmt(v, 0)} MW`} />
                <ChartTooltip
                  cursor={{ strokeWidth: 1 }}
                  content={<ChartTooltipContent indicator="line" labelFormatter={(_, p) => `${p?.[0]?.payload?.second ?? ""} s`} />}
                />
                <Line dataKey="capacity" type="stepAfter" stroke="var(--color-capacity)" strokeWidth={2} dot={false} activeDot={{ r: 4 }} isAnimationActive={false} />
                <Line dataKey="demand" type="stepAfter" stroke="var(--color-demand)" strokeWidth={2} dot={false} activeDot={{ r: 4 }} isAnimationActive={false} />
                <ChartLegend content={<ChartLegendContent />} />
              </LineChart>
            </ChartContainer>
            {bands.length > 0 && (
              <p className="mt-2 flex items-center gap-1.5 text-sm text-muted-foreground">
                <ZapOffIcon className="size-4 text-status-critical" />
                Short of power: up to {mw(recent.missingMaxKw)} missing, {mw(recent.missingAvgKw)} on average when short.
              </p>
            )}
          </>
        )}
      </CardContent>
    </Card>
  )
}

function FindingsCard({ findings }: { findings: string[] }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>What to change</CardTitle>
        <CardDescription>From the samples and the plant setup.</CardDescription>
      </CardHeader>
      <CardContent>
        <ul className="flex flex-col gap-2 text-sm">
          {findings.map((f) => (
            <li key={f} className="flex gap-2">
              <InfoIcon className="mt-0.5 size-4 shrink-0 text-muted-foreground" />
              <span>{f}</span>
            </li>
          ))}
        </ul>
      </CardContent>
    </Card>
  )
}

/** The same rules as the live_power MCP tool. */
function findingsOf(power: Power, graph?: Graph): string[] {
  const result: string[] = []
  const { recent, grid } = power
  if (recent && recent.shortTicks > 0 && grid) {
    if (recent.demandMaxKw > grid.maxCapacityKw && grid.maxCapacityKw > 0) {
      result.push(`Peak demand ${mw(recent.demandMaxKw)} is above all generators together (${mw(grid.maxCapacityKw)}): build more generation.`)
    } else if (recent.demandAvgKw < recent.capacityAvgKw) {
      result.push(
        `Capacity is above the average demand, but it was short for moments: generators slowed while turbines restarted. ` +
          `More turbines running without auto-balance, or another flywheel, smooth that out.`,
      )
    }
  }
  const gridOk = !!recent && recent.seconds > 0 && recent.shortTicks === 0
  for (const s of power.shafts.filter((x) => x.turbines.length > 0)) {
    const name = plantName(s)
    const built = s.turbines.filter((t) => t.constructed && !t.paused)
    const running = boilersOf(s, power.boilers, graph).map((b) => b.boiler).filter((b) => b.constructed && !b.paused)
    const boilerFindings = running
      .filter((b) => (b.lastMonth?.missingInput ?? 0) > 10)
      .map((b) => `${label(b)} lacked fuel or water ${pct(b.lastMonth!.missingInput)} of last month.`)
    if (built.length > 0 && !s.generators.some(isWorking)) {
      result.push(
        `${name}: ${built.length} ${built.length === 1 ? "turbine" : "turbines"} but no working generator on the shaft, so the steam ` +
          `they take makes no electricity. Add generators to the shaft, or pause the turbines and send the steam elsewhere.`,
        ...boilerFindings,
      )
      continue
    }
    if (gridOk && running.length > 0 && running.every((b) => (b.lastMonth?.missingInput ?? 0) > FUEL_LIMITED_PCT)) {
      result.push(...fuelLimitedFindings(power, s, name, built, running))
      continue
    }
    const balanced = built.filter((t) => t.autoBalance).length
    if (built.length > 1 && balanced === built.length) {
      result.push(
        `${name}: auto-balance is on for all ${built.length} turbines. They all stop at ${AUTO_BALANCE_STOP}% shaft charge and take ` +
          `about ${SPIN_UP_SECONDS} s to spin up, so a jump in demand finds them stopped. Turn it off on about half.`,
      )
    }
    if (s.generatorsMechKw > s.turbinesMaxKw && s.turbinesMaxKw > 0) {
      result.push(`${name}: the generators can take ${mw(s.generatorsMechKw)} of shaft power, the turbines make at most ${mw(s.turbinesMaxKw)}.`)
    }
    const dry = built.filter((t) => (t.lastMonth?.missingInput ?? 0) > 20)
    if (dry.length > 0) {
      result.push(`${name}: ${dry.map(label).join(", ")} lacked steam over 20% of last month: add a boiler or check the steam pipes.`)
    }
    result.push(...boilerFindings)
  }
  return result
}

const isWorking = (g: PowerGenerator) => g.constructed && !g.paused

/**
 * A plant whose boilers were all short of fuel more than this share of last month, while the grid was never short,
 * runs on whatever fuel arrives (often a by-product such as light oil): it is judged on whether its turbines keep
 * taking steam, not on power. Same rule as FuelLimitedVerdicts in the advisor's PowerTools.cs.
 */
const FUEL_LIMITED_PCT = 25

function fuelLimitedFindings(power: Power, s: Shaft, name: string, built: Turbine[], boilers: SteamBoiler[]): string[] {
  const result: string[] = []
  const short = boilers.map((b) => b.lastMonth!.missingInput)
  const least = Math.min(...short)
  const most = Math.max(...short)
  const fuels = [...new Set(boilers.flatMap((b) => b.recipes).map(fuelOf))].join(", ")
  result.push(
    `${name} runs on whatever fuel reaches it (${fuels}): its boilers were short of fuel ` +
      `${least === most ? pct(least) : `${pct(least)}–${pct(most)}`} of last month while the grid was never short, so other ` +
      `plants cover demand. If it is there to burn a by-product, what matters is that its turbines never stop taking steam; ` +
      `if it should make power when needed, its boilers need more fuel.`,
  )
  const balanced = built.filter((t) => t.autoBalance)
  if (balanced.length > 0) {
    result.push(
      `${name}: auto-balance is on for ${balanced.map(label).join(", ")}. They stop at ${AUTO_BALANCE_STOP}% shaft charge and ` +
        `the steam backs up into the boilers: turn it off to burn every bit of fuel.`,
    )
  }
  const own = s.generators.filter(isWorking)
  const others = power.shafts.filter((x) => x.id !== s.id).flatMap((x) => x.generators).filter(isWorking)
  if (others.length > 0 && Math.max(...own.map(drawOrder)) >= Math.min(...others.map(drawOrder))) {
    result.push(
      `${name}: the grid does not draw from its generators first (priority ${priorities(own)}, the other plants' ` +
        `${priorities(others)}), so when demand is low its shaft fills and its turbines stop. Mark its generators as surplus ` +
        `generators (the grid draws from those first) or give them a lower priority number than the others.`,
    )
  }
  const blocked = boilers.filter((b) => (b.lastMonth?.fullOutput ?? 0) > 10)
  if (blocked.length > 0) {
    result.push(
      `${name}: ${blocked.map((b) => `${label(b)} ${pct(b.lastMonth!.fullOutput)}`).join(", ")} of last month blocked by steam ` +
        `the turbines did not take, so the fuel waited. Add a steam outlet (smoke stack or cooling tower) for when the shaft is full.`,
    )
  }
  return result
}

/** The order the grid draws from generators: surplus generators first, then the lower priority number. */
const drawOrder = (g: PowerGenerator) => (g.surplusGenerator ? 0 : 100) + g.priority

const priorities = (generators: PowerGenerator[]) =>
  [...new Set([...generators].sort((a, b) => drawOrder(a) - drawOrder(b)).map((g) => `${g.priority}${g.surplusGenerator ? " surplus" : ""}`))].join("/")

/** "SteamGenerationLightOil" -> "light oil". */
const fuelOf = (recipe: string) =>
  recipe
    .replace(/^SteamGeneration/, "")
    .replace(/(?!^)([A-Z])/g, " $1")
    .toLowerCase()

const plantName = (s: Shaft) => {
  const titled = s.turbines.find((t) => t.title)
  return titled ? `Plant with "${titled.title}"` : `Plant at ${label(s.turbines[0])}`
}

/** Boilers whose steam pipes reach a turbine of this shaft, with the turbines they feed. */
function boilersOf(shaft: Shaft, boilers: SteamBoiler[], graph?: Graph) {
  if (!graph) return []
  const ids = new Set(shaft.turbines.map((t) => t.id))
  return boilers.flatMap((boiler) => {
    const node = graph.byId.get(boiler.id)
    const feeds = node ? graph.downstream(node).filter((n) => ids.has(n.id)).map((n) => n.id) : []
    return feeds.length > 0 ? [{ boiler, feeds: shaft.turbines.filter((t) => feeds.includes(t.id)) }] : []
  })
}

function PlantCard({ shaft: s, boilers, spinUpKnown }: { shaft: Shaft; boilers: ReturnType<typeof boilersOf>; spinUpKnown: boolean }) {
  const generating = s.generators.filter((g) => g.generatedKw > 0).length
  return (
    <Card>
      <CardHeader>
        <CardTitle>{plantName(s)}</CardTitle>
        <CardDescription>
          {s.generators.length === 0 ? (
            <>
              {s.turbines.length} {s.turbines.length === 1 ? "turbine" : "turbines"}, {s.flywheels.length} {s.flywheels.length === 1 ? "flywheel" : "flywheels"}. Turbines now{" "}
              {mw(s.turbinesKw)} of {mw(s.turbinesMaxKw)} shaft power.
            </>
          ) : (
            <>
              {s.turbines.length} turbines, {s.generators.length} generators ({generating} generating), {s.flywheels.length} {s.flywheels.length === 1 ? "flywheel" : "flywheels"}. Turbines now{" "}
              {mw(s.turbinesKw)} of {mw(s.turbinesMaxKw)} shaft power; generators {mw(s.generatedKw)} of {mw(s.generatorsMaxKw)}.
            </>
          )}
        </CardDescription>
        {!s.generators.some(isWorking) && (
          <CardAction>
            <Verdict ok={false} okText="" badText="No generators: makes no electricity" />
          </CardAction>
        )}
      </CardHeader>
      <CardContent className="flex flex-col gap-6">
        <ChargeMeter charge={s.chargePct} />
        <div className="overflow-x-auto">
          <Table>
            <TableHeader>
              <TableRow>
                <TableHead>Turbine</TableHead>
                <TableHead>Auto-balance</TableHead>
                <TableHead>Now</TableHead>
                {spinUpKnown && <TableHead className="text-right">Spin-up</TableHead>}
                <TableHead className="text-right">Running</TableHead>
                <TableHead className="text-right">Restarts</TableHead>
                <TableHead className="text-right">Shaft charge</TableHead>
                <TableHead className="min-w-40">Last month</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {s.turbines.map((t) => (
                <TurbineRow key={t.id} turbine={t} spinUpKnown={spinUpKnown} />
              ))}
            </TableBody>
          </Table>
        </div>
        {boilers.length > 0 && (
          <div className="overflow-x-auto">
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Boiler</TableHead>
                  <TableHead>Feeds</TableHead>
                  <TableHead>Now</TableHead>
                  <TableHead className="min-w-40">Last month</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {boilers.map(({ boiler, feeds }) => (
                  <TableRow key={boiler.id}>
                    <TableCell className="font-medium">{label(boiler)}</TableCell>
                    <TableCell>{feeds.map(label).join(", ")}</TableCell>
                    <TableCell>{boiler.paused ? "Paused" : boiler.state}</TableCell>
                    <TableCell>
                      <ProductivityBar time={boiler.lastMonth} />
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
        )}
      </CardContent>
    </Card>
  )
}

function TurbineRow({ turbine: t, spinUpKnown }: { turbine: Turbine; spinUpKnown: boolean }) {
  const r = t.recent
  return (
    <TableRow>
      <TableCell className="font-medium">{label(t)}</TableCell>
      <TableCell>
        <StatusBadge icon={t.autoBalance ? CirclePauseIcon : CircleCheckIcon} tone={t.autoBalance ? undefined : "good"}>
          {t.autoBalance ? (t.offByAutoBalance ? "On, stopped" : "On") : "Off"}
        </StatusBadge>
      </TableCell>
      <TableCell className="tabular-nums">
        {t.paused ? "Paused" : `${mw(t.powerKw)} of ${mw(t.maxPowerKw)}`}
      </TableCell>
      {spinUpKnown && <TableCell className="text-right tabular-nums">{t.spinUpPct != null ? pct(t.spinUpPct) : "–"}</TableCell>}
      <TableCell className="text-right tabular-nums">
        {r ? pct(r.runningPct) : "–"}
        {r && r.autoBalanceOffPct > 0 && <span className="block text-xs text-muted-foreground">{pct(r.autoBalanceOffPct)} stopped</span>}
      </TableCell>
      <TableCell className="text-right tabular-nums">{r ? r.starts : "–"}</TableCell>
      <TableCell className="text-right tabular-nums">
        {r?.chargeMinPct != null ? `${pct(r.chargeMinPct)}–${pct(r.chargeMaxPct ?? r.chargeMinPct)}` : "–"}
      </TableCell>
      <TableCell>
        <ProductivityBar time={t.lastMonth} />
      </TableCell>
    </TableRow>
  )
}

/** The shaft charge with the points where generators cut output and auto-balance starts and stops turbines. */
function ChargeMeter({ charge }: { charge: number }) {
  const marks = [
    { at: GENERATOR_CUT, text: "generators slow" },
    { at: AUTO_BALANCE_START, text: "turbines start" },
    { at: AUTO_BALANCE_STOP, text: "turbines stop" },
  ]
  return (
    <div className="flex flex-col gap-2">
      <div className="flex items-baseline justify-between text-sm">
        <span className="font-medium">Shaft charge</span>
        <span className="tabular-nums">{pct(charge)}</span>
      </div>
      <div
        role="meter"
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuenow={Math.round(charge)}
        aria-label="Shaft charge"
        className="relative h-2 w-full rounded-full bg-muted"
      >
        <div className="h-full rounded-full bg-chart-1" style={{ width: `${Math.min(100, charge)}%` }} />
        {marks.map((m) => (
          <span key={m.at} aria-hidden className="absolute -top-1 h-4 w-0.5 bg-foreground/60" style={{ left: `${m.at}%` }} />
        ))}
      </div>
      <p className="text-xs text-muted-foreground">
        Marks: {marks.map((m) => `${m.at}% ${m.text}`).join(" · ")}
      </p>
    </div>
  )
}

type Consumer = Power["consumers"][number]
const CONSUMER_COLUMNS: SortColumns<Consumer, "name" | "count" | "demand" | "consumed" | "lastMonth"> = {
  name: (c) => c.name,
  count: (c) => c.count,
  demand: (c) => c.demandKw,
  consumed: (c) => c.consumedKw,
  lastMonth: (c) => c.lastMonthKw,
}

function ConsumersCard({ power }: { power: Power }) {
  const [query, setQuery] = useState("")
  const shown = useMemo(() => power.consumers.filter((c) => matches(query, c.name)), [power.consumers, query])
  const sorted = useSorted(shown, CONSUMER_COLUMNS)
  if (power.consumers.length === 0) return null
  return (
    <Card>
      <CardHeader>
        <CardTitle>Who uses the power</CardTitle>
        <CardDescription>All {power.consumers.length} building types, by demand now.</CardDescription>
        <CardAction>
          <TableSearch value={query} onChange={setQuery} placeholder="Filter buildings" />
        </CardAction>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader>
            <TableRow>
              <SortableHead sorter={sorted.sorter} column="name">
                Building
              </SortableHead>
              <SortableHead sorter={sorted.sorter} column="count" align="right">
                Count
              </SortableHead>
              <SortableHead sorter={sorted.sorter} column="demand" align="right">
                Wants
              </SortableHead>
              <SortableHead sorter={sorted.sorter} column="consumed" align="right">
                Gets
              </SortableHead>
              <SortableHead sorter={sorted.sorter} column="lastMonth" align="right">
                Last month avg
              </SortableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {sorted.rows.map((c) => (
              <TableRow key={c.building}>
                <TableCell className="font-medium">{c.name}</TableCell>
                <TableCell className="text-right tabular-nums">{c.count}</TableCell>
                <TableCell className="text-right tabular-nums">{mw(c.demandKw)}</TableCell>
                <TableCell className="text-right tabular-nums">
                  {mw(c.consumedKw)}
                  {c.consumedKw + 1 < c.demandKw && <span className="block text-xs text-muted-foreground">short</span>}
                </TableCell>
                <TableCell className="text-right tabular-nums">{mw(c.lastMonthKw)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

"use client"

import Link from "next/link"
import { useMemo } from "react"
import { ChevronRightIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Button } from "@/components/ui/button"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { Item, ItemActions, ItemContent, ItemDescription, ItemGroup, ItemMedia, ItemTitle } from "@/components/ui/item"
import { useBuildings, useNames, useNetwork, useStats, useTrends } from "@/hooks/use-coi"
import { fmt, groupsOf, pct, productRows, storageTotals, storagesOf, timeLeft, totalTime } from "@/lib/coi/derive"

import { BalancersView } from "./balancers-view"
import { BaseResources } from "./base-resources"
import { FillMeter } from "./fill-meter"
import { VitalsTrends } from "./history-charts"
import { LiveState } from "./live-state"
import { GroupRow } from "./machines-view"
import { ProductivityBar } from "./productivity-bar"
import { TimeLeftBadge } from "./products-view"
import { VitalsCard } from "./vitals-view"
import { NodeLabel, ProtoIcon } from "./proto-icon"
import { FlagBadge, StorageBadge, TimeLegend } from "./status"

const LIST = 8

export function OverviewView() {
  const buildings = useBuildings()
  const network = useNetwork()
  const stats = useStats()
  const names = useNames()
  const { trends } = useTrends()

  const groups = useMemo(() => (buildings.data ? groupsOf(buildings.data) : []), [buildings.data])
  const total = useMemo(() => totalTime(groups), [groups])
  const storages = useMemo(() => (network.data && network.graph ? storagesOf(network.data, network.graph) : []), [network.data, network.graph])
  const products = useMemo(() => (stats.data ? productRows(stats.data, names, "lastMonth", storageTotals(storages)) : []), [stats.data, names, storages])

  const problems = groups
    .filter((g) => g.flags.includes("starved") || g.flags.includes("cannotWork"))
    .sort((a, b) => (b.time?.missingInput ?? 0) + (b.time?.cannotWork ?? 0) - (a.time?.missingInput ?? 0) - (a.time?.cannotWork ?? 0))
  const atLimit = storages.filter((s) => s.status === "full" || s.status === "empty").sort((a, b) => a.fill - b.fill)
  const runningOut = products
    .map((p) => ({ ...p, left: timeLeft(p, trends?.[p.id]) }))
    .filter((p) => p.left !== null)
    .sort((a, b) => a.left!.minutes - b.left!.minutes)

  return (
    <>
      <SectionCards offline={!!buildings.error && !buildings.data}>
        <StatCard
          loading={!buildings.data}
          label="Machine time working"
          value={pct(total.working)}
          headline={`${total.machines} running machines`}
          detail={`${pct(total.fullOutput)} waiting on full output`}
        />
        <StatCard
          loading={!buildings.data}
          label="Starved groups"
          value={problems.length}
          badge={<FlagBadge flag="starved" />}
          headline={problems[0] ? `${problems[0].name} worst` : "All machines supplied"}
          detail={`${pct(total.missingInput)} of machine time missing input`}
        />
        <StatCard
          loading={!network.data}
          label="Full storages"
          value={storages.filter((s) => s.status === "full").length}
          badge={<StorageBadge status="full" />}
          headline={`of ${storages.length} storages`}
          detail="Their suppliers stop when topped out"
        />
        <StatCard
          loading={!network.data}
          label="Empty storages"
          value={storages.filter((s) => s.status === "empty").length}
          badge={<StorageBadge status="empty" />}
          headline={runningOut[0] ? `${runningOut[0].name} empties next` : "Nothing shrinking"}
          detail="Machines they feed are waiting"
        />
      </SectionCards>

      <VitalsTrends />

      <Section>
        <VitalsCard compact />
      </Section>

      <BaseResources />

      <Section>
        <Card>
          <CardHeader>
            <CardTitle>Machine time, last month</CardTitle>
            <CardDescription>Running production machines; flares and smoke stacks left out</CardDescription>
          </CardHeader>
          <CardContent className="flex flex-col gap-3">
            <LiveState error={buildings.error} isLoading={buildings.isLoading} hasData={!!buildings.data} rows={1}>
              <ProductivityBar time={total} size="tall" />
              <TimeLegend />
            </LiveState>
          </CardContent>
        </Card>
      </Section>

      <div className="grid grid-cols-1 gap-4 px-4 md:gap-6 lg:px-6 @5xl/main:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>Starved machines</CardTitle>
            <CardDescription>Waiting for input or unable to work</CardDescription>
            <CardAction>
              <MoreLink href="/machines" />
            </CardAction>
          </CardHeader>
          <CardContent>
            <LiveState error={buildings.error} isLoading={buildings.isLoading} hasData={!!buildings.data}>
              {problems.length === 0 ? (
                <Quiet>Every machine group is supplied.</Quiet>
              ) : (
                <div className="overflow-hidden rounded-lg border">
                  <Table>
                    <TableHeader className="bg-muted">
                      <TableRow>
                        <TableHead>Building</TableHead>
                        <TableHead className="w-32">Time</TableHead>
                        <TableHead>Flags</TableHead>
                      </TableRow>
                    </TableHeader>
                    <TableBody>
                      {problems.slice(0, LIST).map((g) => (
                        <GroupRow key={g.key} group={g} compact />
                      ))}
                    </TableBody>
                  </Table>
                </div>
              )}
            </LiveState>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Full and empty storages</CardTitle>
            <CardDescription>Storages at either limit, emptiest first</CardDescription>
            <CardAction>
              <MoreLink href="/storages" />
            </CardAction>
          </CardHeader>
          <CardContent>
            <LiveState error={network.error} isLoading={network.isLoading} hasData={!!network.data}>
              {atLimit.length === 0 ? (
                <Quiet>No storage is full or empty.</Quiet>
              ) : (
                <ItemGroup>
                  {atLimit.slice(0, LIST).map((s) => (
                    <Item key={s.node.id} role="listitem" variant="outline" size="xs" className="flex-nowrap">
                      <ItemContent className="min-w-0">
                        <ItemTitle className="w-full min-w-0 font-normal">
                          <NodeLabel node={s.node} className="text-sm" />
                        </ItemTitle>
                        <ItemDescription className="truncate pl-6 text-xs">{names(s.node.product)}</ItemDescription>
                      </ItemContent>
                      <FillMeter quantity={s.node.quantity ?? 0} capacity={s.node.capacity ?? 0} className="hidden w-48 shrink-0 @7xl/main:flex" />
                      <ItemActions>
                        <StorageBadge status={s.status} />
                      </ItemActions>
                    </Item>
                  ))}
                </ItemGroup>
              )}
            </LiveState>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Running out</CardTitle>
            <CardDescription>Empty soonest at the trend of the last minutes (~ = a recent change, not confirmed yet)</CardDescription>
            <CardAction>
              <MoreLink href="/products" />
            </CardAction>
          </CardHeader>
          <CardContent>
            <LiveState error={stats.error} isLoading={stats.isLoading} hasData={!!stats.data}>
              {runningOut.length === 0 ? (
                <Quiet>No product is shrinking.</Quiet>
              ) : (
                <ItemGroup>
                  {runningOut.slice(0, LIST).map((p) => (
                    <Item key={p.id} role="listitem" variant="outline" size="xs" className="flex-nowrap">
                      <ItemMedia>
                        <ProtoIcon id={p.id} />
                      </ItemMedia>
                      <ItemContent className="min-w-0">
                        <ItemTitle className="w-full min-w-0 truncate font-normal">{p.name}</ItemTitle>
                      </ItemContent>
                      <ItemActions>
                        <span className="text-xs tabular-nums text-muted-foreground">
                          {fmt(p.stored, 0)} left · {fmt(p.net)}/min
                        </span>
                        <TimeLeftBadge minutes={p.left!.minutes} confirmed={p.left!.confirmed} />
                      </ItemActions>
                    </Item>
                  ))}
                </ItemGroup>
              )}
            </LiveState>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>Piling up</CardTitle>
            <CardDescription>Made faster than used, largest surplus first</CardDescription>
            <CardAction>
              <MoreLink href="/products" />
            </CardAction>
          </CardHeader>
          <CardContent>
            <LiveState error={stats.error} isLoading={stats.isLoading} hasData={!!stats.data}>
              <ItemGroup>
                {products
                  .filter((p) => p.net > 0.5)
                  .sort((a, b) => b.net - a.net)
                  .slice(0, LIST)
                  .map((p) => (
                    <Item key={p.id} role="listitem" variant="outline" size="xs" className="flex-nowrap">
                      <ItemMedia>
                        <ProtoIcon id={p.id} />
                      </ItemMedia>
                      <ItemContent className="min-w-0">
                        <ItemTitle className="w-full min-w-0 truncate font-normal">{p.name}</ItemTitle>
                      </ItemContent>
                      <ItemActions>
                        <span className="text-xs tabular-nums text-muted-foreground">+{fmt(p.net)}/min</span>
                        {p.inStorage && <FillMeter quantity={p.inStorage.quantity} capacity={p.inStorage.capacity} className="hidden w-48 @7xl/main:flex" />}
                      </ItemActions>
                    </Item>
                  ))}
              </ItemGroup>
            </LiveState>
          </CardContent>
        </Card>
      </div>

      <BalancersView limit={6} />
    </>
  )
}

function MoreLink({ href }: { href: string }) {
  return (
    <Button asChild variant="ghost" size="sm" className="text-muted-foreground">
      <Link href={href}>
        View all
        <ChevronRightIcon />
      </Link>
    </Button>
  )
}

function Quiet({ children }: { children: React.ReactNode }) {
  return <p className="py-6 text-center text-sm text-muted-foreground">{children}</p>
}

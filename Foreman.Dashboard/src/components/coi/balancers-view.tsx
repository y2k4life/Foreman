"use client"

import { useMemo, useState } from "react"
import { ArrowRightIcon, CirclePauseIcon, EqualIcon, StarIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Separator } from "@/components/ui/separator"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useNetwork } from "@/hooks/use-coi"
import { balancersOf, type BalancerSide, type BalancerView } from "@/lib/coi/derive"

import { LiveState } from "./live-state"
import { NodeLabel } from "./proto-icon"
import { StatusBadge } from "./status"

type Filter = "priority" | "all"

export function BalancersView({ limit }: { limit?: number }) {
  const { data: network, graph, error, isLoading } = useNetwork()
  const [filter, setFilter] = useState<Filter>("priority")
  const balancers = useMemo(() => (network && graph ? balancersOf(network, graph) : []), [network, graph])
  const shown = balancers.filter((b) => filter === "all" || b.hasPriority)

  return (
    <>
      {!limit && (
        <SectionCards offline={!!error && !network}>
          <StatCard loading={!network} label="Balancers" value={balancers.length} headline="Belt and pipe balancers" detail="Including mergers and splitters" />
          <StatCard
            loading={!network}
            label="With priority"
            value={balancers.filter((b) => b.hasPriority).length}
            badge={<PriorityBadge />}
            headline="Serve one side first"
            detail="The rest only get what is left"
          />
          <StatCard
            loading={!network}
            label="Even split"
            value={balancers.filter((b) => b.balancer.evenInputs || b.balancer.evenOutputs).length}
            headline="Forced equal shares"
            detail="Waits for every side in turn"
          />
          <StatCard loading={!network} label="Paused" value={balancers.filter((b) => b.balancer.paused).length} headline="Nothing passes" detail="Paused in game" />
        </SectionCards>
      )}
      <Section>
        <Card>
          <CardHeader>
            <CardTitle>Balancer priorities</CardTitle>
            <CardDescription>The order each balancer serves its sides in, and what is on each port</CardDescription>
            <CardAction>
              <ToggleGroup type="single" variant="outline" size="sm" value={filter} onValueChange={(v) => v && setFilter(v as Filter)}>
                <ToggleGroupItem value="priority">With priority</ToggleGroupItem>
                <ToggleGroupItem value="all">All</ToggleGroupItem>
              </ToggleGroup>
            </CardAction>
          </CardHeader>
          <CardContent>
            <LiveState error={error} isLoading={isLoading} hasData={!!network} rows={4}>
              {shown.length === 0 ? (
                <p className="py-8 text-center text-sm text-muted-foreground">No balancers with a priority port.</p>
              ) : (
                <div className="grid grid-cols-1 gap-4 @3xl/main:grid-cols-2 @7xl/main:grid-cols-3">
                  {shown.slice(0, limit).map((b) => (
                    <BalancerCard key={b.balancer.id} view={b} />
                  ))}
                </div>
              )}
            </LiveState>
          </CardContent>
        </Card>
      </Section>
    </>
  )
}

function PriorityBadge() {
  return (
    <StatusBadge icon={StarIcon}>Priority</StatusBadge>
  )
}

function BalancerCard({ view }: { view: BalancerView }) {
  const { balancer: b, inputs, outputs } = view
  return (
    <div className="flex flex-col gap-3 rounded-lg border p-4">
      <div className="flex items-center gap-2">
        <span className="truncate font-medium">{b.title ?? b.name}</span>
        <span className="text-xs tabular-nums text-muted-foreground">{b.id}</span>
        <div className="ml-auto flex gap-1">
          {b.paused && (
            <StatusBadge icon={CirclePauseIcon}>Paused</StatusBadge>
          )}
        </div>
      </div>
      <div className="grid grid-cols-[1fr_auto_1fr] items-start gap-3">
        <PortList title="In" sides={inputs} even={b.evenInputs} />
        <ArrowRightIcon aria-hidden className="mt-7 size-4 text-muted-foreground" />
        <PortList title="Out" sides={outputs} even={b.evenOutputs} />
      </div>
    </div>
  )
}

/** One side of a balancer, in the order it is served: priority ports, then the rest sharing. */
function PortList({ title, sides, even }: { title: string; sides: BalancerSide[]; even: boolean }) {
  const connected = sides.filter((s) => !s.open)
  const open = sides.length - connected.length
  const anyPriority = connected.some((s) => s.priority)
  return (
    <div className="flex min-w-0 flex-col gap-2">
      <div className="flex items-center gap-2 text-xs font-medium uppercase tracking-wide text-muted-foreground">
        {title}
        {even && (
          <span className="inline-flex items-center gap-1 normal-case tracking-normal">
            <EqualIcon className="size-3" />
            even
          </span>
        )}
      </div>
      {connected.map((s, i) => (
        <div key={s.port} className="flex flex-col gap-1">
          {i > 0 && <Separator className="mb-1" />}
          <div className="flex items-center gap-2 text-xs text-muted-foreground">
            <span className="font-mono">{s.port}</span>
            {s.priority ? <PriorityBadge /> : anyPriority ? <span>gets the rest</span> : connected.length > 1 ? <span>shares</span> : null}
          </div>
          {s.ends.map((n) => (
            <NodeLabel key={n.id} node={n} className="text-sm" />
          ))}
        </div>
      ))}
      {connected.length === 0 && <span className="text-sm text-muted-foreground">Nothing connected</span>}
      {open > 0 && connected.length > 0 && (
        <span className="text-xs text-muted-foreground">
          {open} open port{open > 1 ? "s" : ""}
        </span>
      )}
    </div>
  )
}

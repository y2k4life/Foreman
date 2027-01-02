"use client"

import { useMemo, useState } from "react"
import { SearchIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Progress } from "@/components/ui/progress"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useResearch } from "@/hooks/use-coi"
import { fmt, pct } from "@/lib/coi/derive"
import { pausedThroughout } from "@/lib/coi/machine-history"
import type { Research, ResearchLab, ResearchNode } from "@/lib/coi/types"

import { SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"
import { LiveState } from "./live-state"
import { Verdict } from "./status"

/** Steps per game month to plan with: last month's real speed when the labs ran, else full speed. */
const speedOf = (r: Research) => (r.stepsPerMonthLastMonth > 0 ? r.stepsPerMonthLastMonth : r.stepsPerMonthAtFullSpeed)
const remaining = (n: ResearchNode) => Math.max(0, n.cost - n.stepsDone)

const READY_COLUMNS: SortColumns<ResearchNode, "name" | "steps"> = { name: (n) => n.name, steps: remaining }
const READY_SHOWN = 20
const minutes = (steps: number, speed: number) => (speed > 0 ? `~${fmt(steps / speed, 1)} min` : "no lab working")

export function ResearchView() {
  const { data, error, isLoading } = useResearch()
  const speed = data ? speedOf(data) : 0
  const working = data?.labs.filter((l) => l.state === "Working").length ?? 0

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard
          loading={!data}
          label="Researched"
          value={data ? `${data.researchedCount} / ${data.nodeCount}` : "–"}
          headline={data ? `${pct((100 * data.researchedCount) / Math.max(1, data.nodeCount))} of the tree` : undefined}
          detail="Research nodes done"
        />
        <StatCard
          loading={!data}
          label="Researching"
          value={data?.current ? pct(data.current.progressPct) : "Nothing"}
          badge={data ? <Verdict ok={!!data.current} okText="Busy" badText="Idle" /> : undefined}
          headline={data?.current?.name ?? "Pick a research to keep the labs busy"}
          detail={data?.current ? `${fmt(remaining(data.current), 0)} steps left, ${minutes(remaining(data.current), speed)}` : undefined}
        />
        <StatCard
          loading={!data}
          label="Speed"
          value={data ? `${fmt(speed, 1)}/min` : "–"}
          headline={data ? `${fmt(data.stepsPerMonthAtFullSpeed, 1)} steps/min at full speed` : undefined}
          detail="Steps per game minute, last month"
        />
        <StatCard
          loading={!data}
          label="Labs working"
          value={data ? `${working} / ${data.labs.length}` : "–"}
          badge={data && data.labs.length > 0 ? <Verdict ok={working === data.labs.length} okText="All" badText="Some idle" /> : undefined}
          headline={data?.queue.length ? `${data.queue.length} more in the queue` : "Queue is empty"}
          detail="Labs need lab equipment, power and workers"
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          {data && (
            <div className="flex flex-col gap-4">
              <QueueCard research={data} speed={speed} />
              <PathCard research={data} speed={speed} />
              <LabsCard labs={data.labs} />
              <ReadyCard research={data} speed={speed} />
            </div>
          )}
        </LiveState>
      </Section>
    </>
  )
}

function QueueCard({ research, speed }: { research: Research; speed: number }) {
  const list = [research.current, ...research.queue].filter((n): n is ResearchNode => !!n)
  const rows = list.map((node, i) => ({ node, doneBy: list.slice(0, i + 1).reduce((s, n) => s + remaining(n), 0) }))
  return (
    <Card>
      <CardHeader>
        <CardTitle>Now and next</CardTitle>
        <CardDescription>The current research and the queue, with when each finishes at your labs&apos; speed.</CardDescription>
      </CardHeader>
      <CardContent>
        {rows.length === 0 ? (
          <p className="text-sm text-muted-foreground">Nothing is being researched. Pick a research in the game to keep the labs busy.</p>
        ) : (
          <ul className="flex flex-col gap-4">
            {rows.map(({ node, doneBy }) => (
              <li key={node.id} className="flex flex-col gap-1.5">
                <div className="flex items-baseline justify-between gap-2 text-sm">
                  <span className="font-medium">{node.name}</span>
                  <span className="text-muted-foreground tabular-nums">
                    {fmt(node.stepsDone, 0)} / {fmt(node.cost, 0)} steps · done in {minutes(doneBy, speed)}
                  </span>
                </div>
                <Progress value={node.progressPct} aria-label={`${node.name} ${pct(node.progressPct)}`} />
              </li>
            ))}
          </ul>
        )}
      </CardContent>
    </Card>
  )
}

/** Research still missing to reach a node, in order, with running time. */
function PathCard({ research, speed }: { research: Research; speed: number }) {
  const [query, setQuery] = useState("")
  const nodes = useMemo(() => new Map((research.nodes ?? []).map((n) => [n.id, n])), [research.nodes])
  const goal = useMemo(() => {
    const q = query.trim().toLowerCase()
    if (q.length < 2) return undefined
    const all = [...nodes.values()]
    return all.find((n) => n.name.toLowerCase() === q) ?? all.find((n) => n.name.toLowerCase().includes(q) || n.id.toLowerCase().includes(q))
  }, [nodes, query])
  const missing = useMemo(() => {
    if (!goal) return []
    const result: ResearchNode[] = []
    const seen = new Set<string>()
    const visit = (n: ResearchNode) => {
      if (seen.has(n.id) || n.state === "Researched") return
      seen.add(n.id)
      n.parents.forEach((p) => {
        const parent = nodes.get(p)
        if (parent) visit(parent)
      })
      result.push(n)
    }
    visit(goal)
    return result.map((node, i) => ({ node, doneBy: result.slice(0, i + 1).reduce((s, n) => s + remaining(n), 0) }))
  }, [goal, nodes])
  const totalLeft = missing.at(-1)?.doneBy ?? 0
  const labTier = Math.max(-1, ...research.labs.map((l) => l.tier))

  return (
    <Card>
      <CardHeader>
        <CardTitle>Path to a research</CardTitle>
        <CardDescription>Type a research name to see what is still missing before it, in order.</CardDescription>
        <CardAction>
          <div className="relative">
            <SearchIcon className="absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="e.g. Power generation IV"
              aria-label="Research to reach"
              className="h-8 w-56 pl-8"
            />
          </div>
        </CardAction>
      </CardHeader>
      <CardContent>
        {!goal ? (
          <p className="text-sm text-muted-foreground">{query.trim().length < 2 ? "No research picked yet." : `No research matches "${query}".`}</p>
        ) : missing.length === 0 ? (
          <p className="text-sm">
            <span className="font-medium">{goal.name}</span> is already researched.
          </p>
        ) : (
          <div className="overflow-x-auto">
            <p className="mb-3 text-sm">
              <span className="font-medium">{goal.name}</span>: {missing.length} research left,{" "}
              {fmt(totalLeft, 0)} steps, {minutes(totalLeft, speed)}.
            </p>
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Research</TableHead>
                  <TableHead className="text-right">Steps left</TableHead>
                  <TableHead className="text-right">Done by</TableHead>
                  <TableHead>Note</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {missing.map(({ node: n, doneBy }) => {
                  const notes = [
                    n.state === "InProgress" && `in progress, ${pct(n.progressPct)}`,
                    n.inQueue != null && `queued #${n.inQueue + 1}`,
                    n.labTier != null && n.labTier > labTier && "needs a better lab",
                    n.lockedByCondition && "locked by a condition",
                  ].filter(Boolean)
                  return (
                    <TableRow key={n.id}>
                      <TableCell className="font-medium">{n.name}</TableCell>
                      <TableCell className="text-right tabular-nums">{fmt(remaining(n), 0)}</TableCell>
                      <TableCell className="text-right tabular-nums">{minutes(doneBy, speed)}</TableCell>
                      <TableCell className="text-muted-foreground">{notes.join(", ")}</TableCell>
                    </TableRow>
                  )
                })}
              </TableBody>
            </Table>
          </div>
        )}
      </CardContent>
    </Card>
  )
}

function LabsCard({ labs }: { labs: ResearchLab[] }) {
  if (labs.length === 0) return null
  return (
    <Card>
      <CardHeader>
        <CardTitle>Research labs</CardTitle>
        <CardDescription>Speed while working, and how last month was spent.</CardDescription>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Lab</TableHead>
              <TableHead>Now</TableHead>
              <TableHead className="text-right">Steps/min</TableHead>
              <TableHead className="text-right">Working</TableHead>
              <TableHead className="text-right">Missing input</TableHead>
              <TableHead className="text-right">Idle</TableHead>
              <TableHead className="text-right">Can&apos;t work</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {labs.map((l) => (
              <TableRow key={l.id}>
                <TableCell className="font-medium">
                  {l.title ?? l.name} ({l.id})
                </TableCell>
                <TableCell>{l.paused ? "Paused" : l.state}</TableCell>
                <TableCell className="text-right tabular-nums">{fmt(l.stepsPerMonth, 2)}</TableCell>
                <TableCell className="text-right tabular-nums">{l.lastMonth ? (pausedThroughout(l.lastMonth) ? "Paused" : pct(l.lastMonth.working)) : "–"}</TableCell>
                <TableCell className="text-right tabular-nums">{l.lastMonth ? pct(l.lastMonth.missingInput) : "–"}</TableCell>
                <TableCell className="text-right tabular-nums">{l.lastMonth ? pct(l.lastMonth.idle) : "–"}</TableCell>
                <TableCell className="text-right tabular-nums">{l.lastMonth ? pct(l.lastMonth.cannotWork) : "–"}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

/** Research whose parents are all done: what can be started right now, cheapest first. */
function ReadyCard({ research, speed }: { research: Research; speed: number }) {
  const [query, setQuery] = useState("")
  const all = useMemo(() => {
    const byId = new Map((research.nodes ?? []).map((n) => [n.id, n]))
    return (research.nodes ?? [])
      .filter(
        (n) =>
          n.state === "NotResearched" &&
          !n.lockedByCondition &&
          n.parents.every((p) => byId.get(p)?.state === "Researched"),
      )
      .sort((a, b) => remaining(a) - remaining(b))
  }, [research.nodes])
  // The cheapest few unless filtering, then every match.
  const ready = useMemo(() => (query ? all.filter((n) => matches(query, n.name)) : all.slice(0, READY_SHOWN)), [all, query])
  const sorted = useSorted(ready, READY_COLUMNS)
  if (all.length === 0) return null
  return (
    <Card>
      <CardHeader>
        <CardTitle>Ready to research</CardTitle>
        <CardDescription>
          Everything before these is done: {all.length} in all. {query ? `${ready.length} match.` : `Cheapest first, top ${ready.length}.`}
        </CardDescription>
        <CardAction>
          <TableSearch value={query} onChange={setQuery} placeholder="Filter research" />
        </CardAction>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader>
            <TableRow>
              <SortableHead sorter={sorted.sorter} column="name">
                Research
              </SortableHead>
              <SortableHead sorter={sorted.sorter} column="steps" align="right">
                Steps
              </SortableHead>
              <TableHead className="text-right">Takes</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {sorted.rows.map((n) => (
              <TableRow key={n.id}>
                <TableCell className="font-medium">{n.name}</TableCell>
                <TableCell className="text-right tabular-nums">{fmt(remaining(n), 0)}</TableCell>
                <TableCell className="text-right tabular-nums">{minutes(remaining(n), speed)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

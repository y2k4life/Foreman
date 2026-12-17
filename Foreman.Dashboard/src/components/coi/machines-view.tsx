"use client"

import { useMemo, useState } from "react"
import { FactoryIcon } from "lucide-react"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { ToggleGroup, ToggleGroupItem } from "@/components/ui/toggle-group"
import { useBuildings, useGameData, useNames, useRecipeNames } from "@/hooks/use-coi"
import { groupsOf, pct, totalTime, type GroupView } from "@/lib/coi/derive"
import { outputsByRecipe, productsMade } from "@/lib/coi/recipe-outputs"

import { FilterSelect, SortableHead, TableSearch, matches, useSorted, type SortColumns } from "./data-table"

import { LiveState } from "./live-state"
import { ProductivityBar } from "./productivity-bar"
import { ProtoIcon } from "./proto-icon"
import { DisposalBadge, FlagBadge, PausedBadge, TimeLegend } from "./status"
import { Hint } from "./hint"

type Span = "lastMonth" | "lastYear"
type Filter = "problems" | "starved" | "backedUp" | "cannotWork" | "paused" | "all"

const COLUMNS: SortColumns<GroupView, "name" | "count" | "working" | "flags"> = {
  name: (g) => g.name,
  count: (g) => g.count,
  working: (g) => g.time?.working,
  flags: (g) => severity(g),
}

const keeps = (g: GroupView, filter: Filter) =>
  filter === "all" ||
  (filter === "problems" && g.flags.length > 0) ||
  (filter === "paused" && g.paused > 0) ||
  g.flags.includes(filter as GroupView["flags"][number])

export function MachinesView() {
  const { data, error, isLoading } = useBuildings()
  const [span, setSpan] = useState<Span>("lastMonth")
  const [filter, setFilter] = useState<Filter>("problems")
  const [query, setQuery] = useState("")
  const recipeName = useRecipeNames()

  const groups = useMemo(() => (data ? groupsOf(data, span) : []), [data, span])
  const total = useMemo(() => totalTime(groups), [groups])
  const rows = useMemo(
    () =>
      groups
        .filter((g) => keeps(g, filter) && matches(query, g.name, ...g.recipes.map(recipeName)))
        // Worst first: no-work, then starved, then backed up; within that by time lost.
        .sort((a, b) => severity(b) - severity(a) || (a.time?.working ?? 100) - (b.time?.working ?? 100)),
    [groups, filter, query, recipeName],
  )
  const sorted = useSorted(rows, COLUMNS)
  const filters: { value: Filter; label: string; count: number }[] = (
    [
      ["problems", "With problems"],
      ["starved", "Starved"],
      ["backedUp", "Backed up"],
      ["cannotWork", "Can't work"],
      ["paused", "Paused"],
      ["all", "All"],
    ] as const
  ).map(([value, label]) => ({ value, label, count: groups.filter((g) => keeps(g, value)).length }))
  const flagged = (f: GroupView["flags"][number]) => groups.filter((g) => g.flags.includes(f))

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard
          loading={!data}
          label="Machine time working"
          value={pct(total.working)}
          headline={`${total.machines} running machines`}
          detail={`${span === "lastMonth" ? "Last full month" : "Last 12 months"}, without flares and stacks`}
        />
        <StatCard
          loading={!data}
          label="Starved"
          value={flagged("starved").length}
          badge={<FlagBadge flag="starved" />}
          headline={`${pct(total.missingInput)} of machine time`}
          detail="Groups waiting for input 20% or more"
        />
        <StatCard
          loading={!data}
          label="Backed up"
          value={flagged("backedUp").length}
          badge={<FlagBadge flag="backedUp" />}
          headline={`${pct(total.fullOutput)} of machine time`}
          detail="Normal when sized above demand"
        />
        <StatCard
          loading={!data}
          label="Can't work"
          value={flagged("cannotWork").length}
          badge={<FlagBadge flag="cannotWork" />}
          headline={`${pct(total.cannotWork)} of machine time`}
          detail="No power, workers or maintenance"
        />
      </SectionCards>
      <Section>
        <Card>
          <CardHeader>
            <CardTitle>Machine time</CardTitle>
            <CardDescription>Share of time each building group spent in each state, by recipe</CardDescription>
            <CardAction className="flex flex-wrap justify-end gap-2">
              <TableSearch value={query} onChange={setQuery} placeholder="Filter building or recipe" />
              <FilterSelect value={filter} onChange={setFilter} options={filters} label="Show" />
              <ToggleGroup type="single" variant="outline" size="sm" value={span} onValueChange={(v) => v && setSpan(v as Span)}>
                <ToggleGroupItem value="lastMonth">Month</ToggleGroupItem>
                <ToggleGroupItem value="lastYear">Year</ToggleGroupItem>
              </ToggleGroup>
            </CardAction>
          </CardHeader>
          <CardContent className="flex flex-col gap-4">
            <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={8}>
              <ProductivityBar time={total} size="tall" />
              <TimeLegend />
              <div className="overflow-hidden rounded-lg border">
                <Table>
                  <TableHeader className="sticky top-0 z-10 bg-muted">
                    <TableRow>
                      <SortableHead sorter={sorted.sorter} column="name">
                        Building
                      </SortableHead>
                      <TableHead>Recipe</TableHead>
                      <TableHead>Makes</TableHead>
                      <SortableHead sorter={sorted.sorter} column="count" align="right">
                        Count
                      </SortableHead>
                      <TableHead className="w-72">Time</TableHead>
                      <SortableHead sorter={sorted.sorter} column="working" align="right">
                        Working
                      </SortableHead>
                      <SortableHead sorter={sorted.sorter} column="flags">
                        Flags
                      </SortableHead>
                    </TableRow>
                  </TableHeader>
                  <TableBody>
                    {rows.length === 0 ? (
                      <TableRow>
                        <TableCell colSpan={7} className="h-24 text-center text-muted-foreground">
                          {query || filter !== "problems" ? "No machine group matches." : "Every machine group is keeping up."}
                        </TableCell>
                      </TableRow>
                    ) : (
                      sorted.rows.map((g) => <GroupRow key={g.key} group={g} />)
                    )}
                  </TableBody>
                </Table>
              </div>
            </LiveState>
          </CardContent>
        </Card>
      </Section>
    </>
  )
}

const severity = (g: GroupView) =>
  (g.flags.includes("cannotWork") ? 4 : 0) + (g.flags.includes("starved") ? 2 : 0) + (g.flags.includes("backedUp") ? 1 : 0)

/** One building group. Compact (for half-width cards) puts the recipe under the name and drops count and percent. */
export function GroupRow({ group: g, compact }: { group: GroupView; compact?: boolean }) {
  const recipeName = useRecipeNames()
  const recipes = g.recipes.map(recipeName).join(", ") || "–"
  const names = useNames()
  const { data: gameData } = useGameData()
  const byRecipe = useMemo(() => outputsByRecipe(gameData?.recipes), [gameData])
  const makes = productsMade(g.recipes, byRecipe).map(names).join(", ") || "–"
  return (
    <TableRow>
      <TableCell className={compact ? "max-w-52" : undefined}>
        <span className="flex items-center gap-2">
          <ProtoIcon id={g.building} fallback={FactoryIcon} />
          <span className="flex min-w-0 flex-col">
            <span className="truncate">{g.name}</span>
            {compact && (
              <Hint text={recipes}>
                <span className="truncate text-xs text-muted-foreground">{recipes}</span>
              </Hint>
            )}
          </span>
        </span>
      </TableCell>
      {!compact && (
        <TableCell className="max-w-72 text-muted-foreground">
          <Hint text={recipes}>
            <span className="block truncate">{recipes}</span>
          </Hint>
        </TableCell>
      )}
      {!compact && (
        <TableCell className="max-w-56">
          <Hint text={makes}>
            <span className="block truncate">{makes}</span>
          </Hint>
        </TableCell>
      )}
      {!compact && (
        <TableCell className="text-right tabular-nums">
          {g.count}
          {g.constructed < g.count && <span className="text-muted-foreground"> ({g.count - g.constructed} building)</span>}
        </TableCell>
      )}
      <TableCell>
        <ProductivityBar time={g.time} />
      </TableCell>
      {!compact && <TableCell className="text-right tabular-nums">{g.time ? pct(g.time.working) : "–"}</TableCell>}
      <TableCell>
        <div className="flex flex-wrap gap-1">
          {g.disposal && <DisposalBadge />}
          <PausedBadge paused={g.paused} count={g.count} />
          {g.flags.map((f) => (
            <FlagBadge key={f} flag={f} />
          ))}
        </div>
      </TableCell>
    </TableRow>
  )
}

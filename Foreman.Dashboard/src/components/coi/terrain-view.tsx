"use client"

import { useMemo, useState } from "react"
import dynamic from "next/dynamic"

import { Section } from "@/components/dashboard-shell"
import { SectionCards, StatCard } from "@/components/section-cards"
import { Card, CardAction, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from "@/components/ui/table"
import { useLayout, useTerrain } from "@/hooks/use-coi"
import { fmt } from "@/lib/coi/derive"
import { Skeleton } from "@/components/ui/skeleton"
import type { LayoutBuilding, Terrain } from "@/lib/coi/types"

import { LiveState } from "./live-state"
import { big, DEEP, DEPTH_SCALE_MAX, DEPTH_VIEW, ORE, oreIn, oresOf, SHALLOW, type Ore, type Rgba } from "./terrain-shared"

// WebGL only runs in the browser.
const TerrainMap = dynamic(() => import("./terrain-deck").then((m) => m.TerrainMap), {
  ssr: false,
  loading: () => <Skeleton className="h-[560px] w-full" />,
})

export function TerrainView() {
  const { data, error, isLoading } = useTerrain()
  const { data: layout } = useLayout()
  const [view, setView] = useState(DEPTH_VIEW)
  const ores = useMemo(() => (data ? oresOf(data) : []), [data])
  const ore = ores.find((o) => o.product === view)
  const landTiles = data?.cells.reduce((s, c) => s + c.land, 0) ?? 0
  const seaTiles = data?.cells.reduce((s, c) => s + c.sea, 0) ?? 0

  return (
    <>
      <SectionCards offline={!!error && !data}>
        <StatCard
          loading={!data}
          label="Map"
          value={data ? `${data.width} × ${data.height}` : "–"}
          headline={data ? `${fmt((100 * landTiles) / Math.max(1, landTiles + seaTiles), 0)}% land` : undefined}
          detail={data ? `Cells of ${data.cell} tiles` : undefined}
        />
        <StatCard
          loading={!data}
          label="Ores"
          value={data ? String(ores.length) : "–"}
          headline={ores.slice(0, 3).map((o) => o.name).join(", ") || "None found"}
          detail={data ? `Within ${data.depth} tiles of the surface` : undefined}
        />
        <StatCard
          loading={!data}
          label="Mine towers"
          value={data ? String(data.mineTowers.length) : "–"}
          headline="Outlined on the map"
          detail="Their mining areas"
        />
        <StatCard
          loading={!data}
          label="Crossings"
          value="live_terrain"
          headline="Ask Claude for the cheapest crossing"
          detail="Sea tiles, depth and fill per island"
        />
      </SectionCards>
      <Section>
        <LiveState error={error} isLoading={isLoading} hasData={!!data} rows={6}>
          {data && (
            <div className="flex flex-col gap-4">
              <Card>
                <CardHeader>
                  <CardTitle>{ore ? `${ore.name} on the map` : "Land and sea depth"}</CardTitle>
                  <CardDescription>
                    {ore
                      ? `Darker orange holds more ${ore.name.toLowerCase()} within ${data.depth} tiles. Your buildings are white, mine tower areas outlined.`
                      : "Darker blue is deeper water: shallow water is the cheap place to cross. Your buildings are white."}
                  </CardDescription>
                  <CardAction>
                    <Select value={view} onValueChange={setView}>
                      <SelectTrigger size="sm" className="w-48" aria-label="What to show">
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value={DEPTH_VIEW}>Land and sea depth</SelectItem>
                        {ores.map((o) => (
                          <SelectItem key={o.product} value={o.product}>
                            {o.name}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </CardAction>
                </CardHeader>
                <CardContent className="flex flex-col gap-3">
                  <TerrainMap terrain={data} ore={ore} buildings={layout?.buildings ?? []} />
                  <Legend ore={ore} />
                </CardContent>
              </Card>
              {ore ? <OreCells terrain={data} ore={ore} buildings={layout?.buildings ?? []} /> : <OreTotals ores={ores} />}
            </div>
          )}
        </LiveState>
      </Section>
    </>
  )
}

function Legend({ ore }: { ore?: Ore }) {
  const ramp = (from: Rgba | [number, number, number, number], to: Rgba) =>
    `linear-gradient(to right, rgba(${from.join(",")}), rgba(${to.join(",")}))`
  return (
    <div className="flex flex-wrap items-center gap-x-6 gap-y-2 text-xs text-muted-foreground">
      <span className="flex items-center gap-2">
        Sea depth 0
        <span className="h-2.5 w-28 rounded-sm" style={{ background: ramp(SHALLOW, DEEP) }} aria-hidden />
        {DEPTH_SCALE_MAX}+ tiles
      </span>
      <span className="flex items-center gap-2">
        <span className="size-2.5 rounded-sm bg-[rgb(180,180,175)]" aria-hidden /> Land (lighter is higher)
      </span>
      {ore && (
        <span className="flex items-center gap-2">
          {ore.name}: little
          <span className="h-2.5 w-28 rounded-sm" style={{ background: ramp([...ORE, 60] as Rgba, [...ORE, 255] as Rgba) }} aria-hidden />
          most
        </span>
      )}
      <span className="flex items-center gap-2">
        <span className="size-2.5 rounded-sm border border-foreground bg-white" aria-hidden /> Your buildings, mine tower areas
      </span>
    </div>
  )
}

function OreTotals({ ores }: { ores: Ore[] }) {
  if (ores.length === 0) return null
  return (
    <Card>
      <CardHeader>
        <CardTitle>Ore on the map</CardTitle>
        <CardDescription>Product units a mine would get within the counted depth. Pick one above to see where it is.</CardDescription>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Ore</TableHead>
              <TableHead className="text-right">Quantity</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {ores.map((o) => (
              <TableRow key={o.product}>
                <TableCell className="font-medium">{o.name}</TableCell>
                <TableCell className="text-right tabular-nums">{big(o.total)}</TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

/** The richest cells for one ore, with their distance from the middle of the base. */
function OreCells({ terrain, ore, buildings }: { terrain: Terrain; ore: Ore; buildings: LayoutBuilding[] }) {
  const center = useMemo(() => {
    const own = buildings.filter((b) => b.kind === "machine" || b.kind === "storage")
    if (own.length === 0) return undefined
    return {
      x: own.reduce((s, b) => s + (b.minX + b.maxX) / 2, 0) / own.length,
      y: own.reduce((s, b) => s + (b.minY + b.maxY) / 2, 0) / own.length,
    }
  }, [buildings])
  const rows = useMemo(
    () =>
      terrain.cells
        .map((c) => ({ c, q: oreIn(c, ore) }))
        .filter((r) => r.q > 0)
        .sort((a, b) => b.q - a.q)
        .slice(0, 15),
    [terrain, ore],
  )
  return (
    <Card>
      <CardHeader>
        <CardTitle>Richest {ore.name.toLowerCase()} cells</CardTitle>
        <CardDescription>
          Top {rows.length} of {terrain.cell}×{terrain.cell}-tile cells, {big(ore.total)} in all. Distance is from the middle of your base.
        </CardDescription>
      </CardHeader>
      <CardContent className="overflow-x-auto">
        <Table>
          <TableHeader>
            <TableRow>
              <TableHead>Area (x, y)</TableHead>
              <TableHead className="text-right">Quantity</TableHead>
              <TableHead className="text-right">Land</TableHead>
              <TableHead className="text-right">Distance</TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {rows.map(({ c, q }) => (
              <TableRow key={`${c.cx}-${c.cy}`}>
                <TableCell className="font-medium tabular-nums">
                  {c.x0}..{c.x1}, {c.y0}..{c.y1}
                </TableCell>
                <TableCell className="text-right tabular-nums">{big(q)}</TableCell>
                <TableCell className="text-right tabular-nums">{fmt((100 * c.land) / Math.max(1, c.land + c.sea), 0)}%</TableCell>
                <TableCell className="text-right tabular-nums">
                  {center ? `${fmt(Math.hypot((c.x0 + c.x1) / 2 - center.x, (c.y0 + c.y1) / 2 - center.y), 0)} tiles` : "–"}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </CardContent>
    </Card>
  )
}

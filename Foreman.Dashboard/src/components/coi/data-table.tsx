"use client"

import { useMemo, useState } from "react"
import { ArrowDownIcon, ArrowUpIcon, ChevronsUpDownIcon, SearchIcon } from "lucide-react"

import { Button } from "@/components/ui/button"
import { Input } from "@/components/ui/input"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { TableHead } from "@/components/ui/table"
import { cn } from "@/lib/utils"

type SortValue = number | string | null | undefined

/** How to read each sortable column from a row. Define it outside the component so it stays the same object. */
export type SortColumns<T, K extends string> = Record<K, (row: T) => SortValue>

type SortState<K extends string> = { key: K; dir: "asc" | "desc" } | null

export type Sorter<K extends string> = { sort: SortState<K>; toggle: (key: K) => void }

/**
 * Sorts rows by a clicked column. Numbers start high-first and text A-Z; a second click reverses, a third goes back
 * to the page's own order (usually worst first). Empty values always go last.
 */
export function useSorted<T, K extends string>(rows: T[], columns: SortColumns<T, K>): { rows: T[]; sorter: Sorter<K> } {
  const [sort, setSort] = useState<SortState<K>>(null)

  const sorted = useMemo(() => {
    if (!sort) return rows
    const read = columns[sort.key]
    const sign = sort.dir === "asc" ? 1 : -1
    return rows
      .map((row, index) => ({ row, index, value: read(row) }))
      .sort((a, b) => {
        const empty = Number(a.value == null || a.value === "") - Number(b.value == null || b.value === "")
        if (empty !== 0) return empty
        const order =
          typeof a.value === "number" && typeof b.value === "number"
            ? a.value - b.value
            : String(a.value).localeCompare(String(b.value), undefined, { numeric: true, sensitivity: "base" })
        return order * sign || a.index - b.index
      })
      .map((x) => x.row)
  }, [rows, columns, sort])

  const toggle = (key: K) =>
    setSort((current) => {
      const numeric = rows.some((r) => typeof columns[key](r) === "number")
      const first = numeric ? "desc" : "asc"
      if (!current || current.key !== key) return { key, dir: first }
      if (current.dir === first) return { key, dir: first === "asc" ? "desc" : "asc" }
      return null
    })

  return { rows: sorted, sorter: { sort, toggle } }
}

/** A table header that sorts its column; the arrow shows the direction. */
export function SortableHead<K extends string>({
  sorter,
  column,
  align = "left",
  className,
  children,
}: {
  sorter: Sorter<K>
  column: K
  align?: "left" | "right"
  className?: string
  children: React.ReactNode
}) {
  const active = sorter.sort?.key === column ? sorter.sort.dir : null
  const Icon = active === "asc" ? ArrowUpIcon : active === "desc" ? ArrowDownIcon : ChevronsUpDownIcon
  return (
    <TableHead
      className={cn(align === "right" && "text-right", className)}
      aria-sort={active === "asc" ? "ascending" : active === "desc" ? "descending" : "none"}
    >
      <Button
        variant="ghost"
        size="sm"
        className={cn("h-8 gap-1 px-2 font-medium", align === "right" ? "-mr-2 flex-row-reverse" : "-ml-2", !active && "text-foreground")}
        onClick={() => sorter.toggle(column)}
      >
        {children}
        <Icon className={cn("size-3.5", !active && "text-muted-foreground/60")} aria-hidden />
      </Button>
    </TableHead>
  )
}

/** Filters a table by text; every word typed must appear in the row's text. */
export function TableSearch({
  value,
  onChange,
  placeholder = "Filter",
  className,
}: {
  value: string
  onChange: (value: string) => void
  placeholder?: string
  className?: string
}) {
  return (
    <div className={cn("relative w-full @xl/main:w-56", className)}>
      <SearchIcon className="pointer-events-none absolute top-1/2 left-2.5 size-4 -translate-y-1/2 text-muted-foreground" aria-hidden />
      <Input
        type="search"
        value={value}
        onChange={(e) => onChange(e.target.value)}
        placeholder={placeholder}
        aria-label={placeholder}
        className="h-8 pl-8"
      />
    </div>
  )
}

/** True when every word of the query appears in one of the texts (case ignored). */
export function matches(query: string, ...texts: (string | null | undefined)[]): boolean {
  const words = query.toLowerCase().split(/\s+/).filter(Boolean)
  if (words.length === 0) return true
  const haystack = texts.filter(Boolean).join(" ").toLowerCase()
  return words.every((w) => haystack.includes(w))
}

/** Filters a table by one property, such as status or type; each option can show how many rows it would keep. */
export function FilterSelect<V extends string>({
  value,
  onChange,
  options,
  label,
}: {
  value: V
  onChange: (value: V) => void
  options: { value: V; label: string; count?: number }[]
  label: string
}) {
  return (
    <Select value={value} onValueChange={(v) => onChange(v as V)}>
      <SelectTrigger size="sm" className="w-full @xl/main:w-44" aria-label={label}>
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        {options.map((o) => (
          <SelectItem key={o.value} value={o.value}>
            {o.label}
            {o.count !== undefined && <span className="text-muted-foreground tabular-nums">{o.count}</span>}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  )
}

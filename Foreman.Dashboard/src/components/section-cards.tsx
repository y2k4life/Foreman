import { Skeleton } from "@/components/ui/skeleton"
import { Card, CardAction, CardDescription, CardFooter, CardHeader, CardTitle } from "@/components/ui/card"

/** The stat card grid at the top of each page: 1 / 2 / 4 columns by container width, with a light gradient. */
export function SectionCards({ children, offline }: { children: React.ReactNode; offline?: boolean }) {
  // Without a connection the page shows how to connect instead; empty stat cards would only add noise.
  if (offline) return null
  return (
    <div className="grid grid-cols-1 gap-4 px-4 *:data-[slot=card]:bg-gradient-to-t *:data-[slot=card]:from-primary/5 *:data-[slot=card]:to-card *:data-[slot=card]:shadow-xs lg:px-6 @xl/main:grid-cols-2 @5xl/main:grid-cols-4 dark:*:data-[slot=card]:bg-card">
      {children}
    </div>
  )
}

/** One stat card: label, headline value, an optional badge, and two footer lines. */
export function StatCard({
  label,
  value,
  badge,
  headline,
  detail,
  loading,
}: {
  label: string
  value: React.ReactNode
  badge?: React.ReactNode
  headline?: React.ReactNode
  detail?: React.ReactNode
  loading?: boolean
}) {
  return (
    <Card className="@container/card">
      <CardHeader>
        <CardDescription>{label}</CardDescription>
        <CardTitle className="text-2xl font-semibold tabular-nums @[250px]/card:text-3xl">
          {loading ? <Skeleton className="h-8 w-24" /> : value}
        </CardTitle>
        {badge && !loading && <CardAction>{badge}</CardAction>}
      </CardHeader>
      <CardFooter className="flex-col items-start gap-1.5 text-sm">
        {headline && <div className="line-clamp-1 flex items-center gap-2 font-medium">{headline}</div>}
        {detail && <div className="line-clamp-1 text-muted-foreground">{detail}</div>}
      </CardFooter>
    </Card>
  )
}

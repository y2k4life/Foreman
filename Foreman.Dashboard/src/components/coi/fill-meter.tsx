import { Progress } from "@/components/ui/progress"
import { fmt, pct } from "@/lib/coi/derive"
import { cn } from "@/lib/utils"

/** Storage fill as a meter: the shadcn Progress, recoloured to the sequential fill hue with a same-hue track. `showAmount={false}` leaves out the quantity / capacity text. */
export function FillMeter({
  quantity,
  capacity,
  className,
  showAmount = true,
}: {
  quantity: number
  capacity: number
  className?: string
  showAmount?: boolean
}) {
  const fill = capacity > 0 ? Math.min(100, (100 * quantity) / capacity) : 0
  return (
    <div className={cn("flex min-w-32 items-center gap-3", className)}>
      <Progress
        value={fill}
        aria-label={`${pct(fill)} full`}
        className="h-1.5 bg-fill-track [&_[data-slot=progress-indicator]]:rounded-full [&_[data-slot=progress-indicator]]:bg-fill"
      />
      {showAmount && (
        <span className="w-20 shrink-0 text-right text-xs tabular-nums text-muted-foreground">
          {fmt(quantity, 0)}
          <span className="text-muted-foreground/60"> / {fmt(capacity, 0)}</span>
        </span>
      )}
    </div>
  )
}

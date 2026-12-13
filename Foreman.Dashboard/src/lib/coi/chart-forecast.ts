import { forecastOf } from "./trend"

/** The data key of a line's forecast. */
export const forecastKey = (key: string) => `${key}Forecast`

/** How many periods the charts draw ahead. */
export const CHART_FORECAST = 6

type Point = Record<string, unknown>

/**
 * Appends the next `periods` points to a chart's points (oldest first), with each key's forecast from its own values
 * (`forecastOf`) under `forecastKey(key)`, also set on the last real point so the dotted line starts where the solid
 * one ends. `future(k)` makes the axis fields of the k-th point ahead (1 = the next period). Keys without a forecast
 * (too short, a single delivery) get none; with no forecast at all the points come back as they were.
 */
export function withForecast(points: readonly Point[], keys: readonly string[], future: (k: number) => Point, periods = CHART_FORECAST): Point[] {
  const forecasts = keys
    .map((key) => {
      const values = points.map((p) => p[key]).filter((v): v is number => typeof v === "number")
      return { key, next: forecastOf(values, periods) }
    })
    .filter((f) => f.next.length > 0)
  if (forecasts.length === 0 || points.length === 0) return [...points]

  const last = points.length - 1
  const real = points.map((p, i) => (i === last ? { ...p, ...Object.fromEntries(forecasts.map((f) => [forecastKey(f.key), p[f.key]])) } : p))
  const ahead = Array.from({ length: periods }, (_, i) => ({
    ...future(i + 1),
    future: true,
    ...Object.fromEntries(forecasts.map((f) => [forecastKey(f.key), f.next[i] ?? null])),
  }))
  return [...real, ...ahead]
}

/** The keys that got a forecast, for drawing their dotted lines. */
export const forecastKeys = (points: readonly Point[], keys: readonly string[]) => keys.filter((key) => points.some((p) => p[forecastKey(key)] != null))

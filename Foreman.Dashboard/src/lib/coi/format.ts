// Formatters shared by the vitals pages and their tests (no imports, so `npm test` can load it directly).

/** Real minutes as people read them: "under a minute", "~35 min", "~2.5 h" (same as RunOutRules.FormatMinutes). */
export function fmtMinutes(minutes: number): string {
  if (minutes < 1) return "under a minute"
  if (minutes < 120) return `~${Math.round(minutes)} min`
  return `~${(Math.round(minutes / 6) / 10).toString()} h`
}

/** A speed as "1x", "2.6x". */
export const fmtSpeed = (speed: number) => `${Math.round(speed * 10) / 10}x`

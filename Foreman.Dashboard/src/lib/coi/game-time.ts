// Game time and real time: at a true 1x a game day is 2 real seconds, a month (30 days) 1 minute, a year 12 minutes.
// The game often runs slower than the speed chosen (a big base, a busy computer), so real time uses the speed
// Foreman measured (/vitals speedUsed). Pure logic, tested in game-time.test.ts.

export const DAYS_PER_MONTH = 30
export const MONTHS_PER_YEAR = 12
/** Real seconds of one game day at a true 1x. */
export const DAY_SECONDS_AT_1X = 2

/** The game months that pass in these real minutes at this speed. */
export const gameMonthsIn = (realMinutes: number, speed: number) => realMinutes * speed

/** The real seconds these game days take at this speed. */
export const realSecondsOf = (gameDays: number, speed: number) => (gameDays * DAY_SECONDS_AT_1X) / speed

/** Game time in the calendar's words: "15 days", "10 months", "1 year 8 months". */
export function fmtGameTime(months: number): string {
  const days = Math.round(months * DAYS_PER_MONTH)
  if (days < DAYS_PER_MONTH) return `${days} ${days === 1 ? "day" : "days"}`
  const whole = Math.round(months)
  if (whole < MONTHS_PER_YEAR) return `${whole} ${whole === 1 ? "month" : "months"}`
  const years = Math.floor(whole / MONTHS_PER_YEAR)
  const rest = whole % MONTHS_PER_YEAR
  const y = `${years} ${years === 1 ? "year" : "years"}`
  return rest === 0 ? y : `${y} ${rest} ${rest === 1 ? "month" : "months"}`
}

/** Real time as a stopwatch reads it: "0.7 s", "6.7 s", "20 s", "1 min", "1 min 30 s", "36 min", "1 h 12 min". */
export function fmtRealTime(seconds: number): string {
  if (seconds < 10 && Math.abs(seconds - Math.round(seconds)) > 0.05) return `${seconds.toFixed(1)} s`
  const s = Math.round(seconds)
  if (s < 60) return `${s} s`
  const m = Math.floor(s / 60)
  if (m < 60) return s % 60 === 0 || m >= 10 ? `${Math.round(s / 60)} min` : `${m} min ${s % 60} s`
  const h = Math.floor(m / 60)
  return m % 60 === 0 ? `${h} h` : `${h} h ${m % 60} min`
}

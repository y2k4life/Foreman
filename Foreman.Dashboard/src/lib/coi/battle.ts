// A fight against a known enemy, by battle score, with the main ship's damage taken into account. The port of
// Foreman.Application/World/BattleRules.cs (the Foreman Advisor's live_world): keep the two in step. Tested in
// battle.test.ts.
//
// The game's battle score is built from the ship's parts at full HP, so a damaged ship scores as a new one. HP counts in
// it as HP / 20, so the score now is the score less the missing HP / 20; below minOperableHp the ship cannot leave.

export type BattleOdds = "win" | "risky" | "stronger" | "noWeapons" | "cannotSail" | "unknown"

/** HP per point of battle score (FleetEntityStats.GetBattleScore). */
export const HP_PER_SCORE_POINT = 20

/** 1.5x the enemy's score should win, at least equal is risky. */
export function oddsOf(myScore: number, enemyScore: number): BattleOdds {
  if (myScore <= 0) return "noWeapons"
  if (myScore >= enemyScore * 1.5) return "win"
  if (myScore >= enemyScore) return "risky"
  return "stronger"
}

/** The battle score with the ship's current damage: the missing HP / 20 taken off. */
export function scoreNow(battleScore: number, hp: number, maxHp: number): number {
  if (battleScore <= 0) return 0
  return Math.max(0, battleScore - Math.max(0, maxHp - hp) / HP_PER_SCORE_POINT)
}

export type ShipForBattle = { battleScore: number; hp: number; maxHp: number; minOperableHp: number }

export type BattleVerdict = {
  /** With the ship as it is now. */
  odds: BattleOdds
  /** With a full hull: differs from odds only when the damage changes it. */
  repaired: BattleOdds
  scoreNow: number
  /** The hull's HP as a share of its max, 0-100. */
  hpPercent: number
  repairChangesIt: boolean
}

export function verdictOf(ship: ShipForBattle | undefined, enemyScore: number | undefined): BattleVerdict {
  if (!ship || enemyScore == null) return { odds: "unknown", repaired: "unknown", scoreNow: ship?.battleScore ?? 0, hpPercent: 100, repairChangesIt: false }
  const hpPercent = ship.maxHp > 0 ? Math.round((100 * Math.min(ship.hp, ship.maxHp)) / ship.maxHp) : 100
  const repaired = oddsOf(ship.battleScore, enemyScore)
  const now = scoreNow(ship.battleScore, ship.hp, ship.maxHp)
  const odds = ship.hp < ship.minOperableHp ? "cannotSail" : oddsOf(now, enemyScore)
  return { odds, repaired, scoreNow: now, hpPercent, repairChangesIt: odds !== repaired }
}

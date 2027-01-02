/**
 * What a storage building is and its limits, from its building id: the game's four tiers of unit, loose and fluid
 * storage share the same numbers (`coi-src/notes/storages.md`, `StoragesData.cs`).
 */
export type StorageInfo = {
  kind: "Unit" | "Loose" | "Fluid" | "Other"
  tier: number
  /** All its belt or pipe inputs together store at most this much a minute. */
  portLimitPerMinute?: number
  /** Drawn only for a second after it moves goods; fluid storages draw none. */
  powerKw: number
}

const TIERS: Record<number, { portLimitPerMinute: number; powerKw: number }> = {
  1: { portLimitPerMinute: 400, powerKw: 4 },
  2: { portLimitPerMinute: 900, powerKw: 8 },
  3: { portLimitPerMinute: 1800, powerKw: 16 },
  4: { portLimitPerMinute: 3600, powerKw: 24 },
}

export function storageInfo(building: string): StorageInfo {
  const match = /^Storage(Unit|Loose|Fluid)(?:T(\d))?$/.exec(building)
  if (!match) return { kind: "Other", tier: 1, powerKw: 0 }
  const kind = match[1] as StorageInfo["kind"]
  const tier = Number(match[2] ?? 1)
  const limits = TIERS[tier]
  if (!limits) return { kind, tier, powerKw: 0 }
  return { kind, tier, portLimitPerMinute: limits.portLimitPerMinute, powerKw: kind === "Fluid" ? 0 : limits.powerKw }
}

const ROMAN = ["", "I", "II", "III", "IV"]
/** "Unit storage II": how the game names its tiers. */
export const storageLabel = (info: StorageInfo) => (info.kind === "Other" ? "Storage" : `${info.kind} storage ${ROMAN[info.tier] ?? info.tier}`)

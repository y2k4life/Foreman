// Demo responses for COI_MOCK=1, shaped exactly like the game's web API and the Foreman routes. Modelled on a
// real early-game base so the dashboard can be developed and reviewed without the game running. The header shows a
// "Demo data" badge whenever this is active.
import type {
  GameBuilding,
  GameData,
  GameState,
  Balancer,
  Buildings,
  Flow,
  GameInfo,
  History,
  HistoryRange,
  HistorySeries,
  MachineGroup,
  Network,
  NetworkNode,
  Wells,
  ProductCatalog,
  ProductHistory,
  ProductSources,
  ProductStats,
  Alerts,
  Farms,
  Population,
  Power,
  Research,
  Terrain,
  Layout,
  LayoutBuilding,
  MachineDetail,
  Maintenance,
  Ships,
  Unity,
  Vitals,
  SettingsResponse,
  ModSetting,
  VitalsSettings,
  VitalsLevel,
  VitalsRow,
  VitalsSupply,
  VitalsSupplyFix,
  VitalsRunOut,
  World,
} from "./types"
import { readFileSync } from "node:fs"
import { join } from "node:path"

import { forecastOf, MAX_FORECAST } from "./trend"

const DATE = "58-7-12"

const PRODUCTS: [id: string, name: string, kind: string, stored: number, capacity: number, made: number, used: number][] = [
  ["Product_ConstructionParts", "Construction Parts", "Countable", 208, 200, 16, 30],
  ["Product_ConstructionParts2", "Construction Parts II", "Countable", 258, 200, 4, 0],
  ["Product_ConstructionParts3", "Construction Parts III", "Countable", 200, 200, 0, 0],
  ["Product_Electronics", "Electronics", "Countable", 208, 200, 12, 7],
  ["Product_MechanicalParts", "Mechanical Parts", "Countable", 207, 200, 16, 14],
  ["Product_Steel", "Steel", "Countable", 605, 600, 16, 12],
  ["Product_Copper", "Copper", "Countable", 257, 200, 13, 12],
  ["Product_Rubber", "Rubber", "Countable", 594, 200, 0, 2],
  ["Product_VehicleParts", "Vehicle Parts", "Countable", 200, 200, 0, 0],
  ["Product_LabEquipment", "Lab Equipment", "Countable", 200, 200, 6, 6],
  ["Product_Diesel", "Diesel", "Fluid", 1412, 800, 24, 5],
  ["Product_CrudeOil", "Crude oil", "Fluid", 772, 1200, 0, 60],
  ["Product_Water", "Water", "Fluid", 1314, 800, 344, 155],
  ["Product_WasteWater", "Waste water", "Fluid", 4, 200, 22, 22],
  ["Product_Virtual_PollutedAir", "Air pollution", "Virtual", 0, 0, 96, 0],
  ["Product_Virtual_PollutedWater", "Water pollution", "Virtual", 0, 0, 22, 0],
  ["Product_Sulfur", "Sulfur", "Loose", 2, 200, 6, 6],
  ["Product_Acid", "Acid", "Fluid", 200, 200, 6, 0],
  ["Product_SourWater", "Sour water", "Fluid", 3, 200, 12, 24],
  ["Product_LightOil", "Light oil", "Fluid", 6, 200, 20, 36],
  ["Product_HeavyOil", "Heavy oil", "Fluid", 1, 200, 8, 6],
  ["Product_Coal", "Coal", "Loose", 1550, 800, 54, 38],
  ["Product_IronOre", "Iron ore", "Loose", 790, 400, 36, 30],
  ["Product_CopperOre", "Copper ore", "Loose", 440, 200, 0, 20],
  ["Product_Limestone", "Limestone", "Loose", 627, 200, 10, 12],
  ["Product_Potato", "Potato", "Loose", 408, 400, 46, 23],
  ["Product_Slag", "Slag", "Loose", 150, 400, 20, 0],
  ["Product_ConcreteSlab", "Concrete slab", "Countable", 383, 200, 16, 0],
]

const flow = (perMonth: number, month: number): Flow => {
  const months = 6 + month / 30
  return [Math.round(perMonth * (month / 30)), perMonth, Math.round(perMonth * months), perMonth * 12, perMonth * 12 * 58]
}

/**
 * The demo walks 24 real seconds per step through a 2-minute cycle so every alert can be seen without the game
 * (steps longer than the 5-second vitals poll, so none is missed): maintenance ok -> watch -> critical -> back up, then
 * the speed goes from 2x to 3x for one step (a level changed by the speed): 120 game months is ok at 1.8x (67 min) and
 * watch at 3x (40 min). The green "back to normal" needs the row better for the recover time in Settings: set it to 0.
 */
const DEMO_STEP_MS = 24_000
const DEMO_MAINTENANCE_MONTHS = [200, 80, 40, 120, 120] as const
/** Step at 3x: after a 120-month step at 2x, so going up changes only the speed. */
const DEMO_FAST_STEPS = [4]

function demoStep(): number {
  return Math.floor(Date.now() / DEMO_STEP_MS) % DEMO_MAINTENANCE_MONTHS.length
}

/** Chosen speed in the demo, and what the game "manages" at it. */
function demoSpeed(): { chosen: number; measured: number } {
  return DEMO_FAST_STEPS.includes(demoStep()) ? { chosen: 3, measured: 3 } : { chosen: 2, measured: 1.8 }
}

function gameInfo(): GameInfo {
  return { date: DATE, tick: 1_254_000, isPaused: false, speed: demoSpeed().chosen, gameId: "demo", sessionId: "demo" }
}

function catalog(): ProductCatalog {
  return {
    date: DATE,
    tick: 0,
    products: PRODUCTS.map(([id, name, kind]) => ({ id, name, kind, isUnlocked: true })).sort((a, b) => a.name.localeCompare(b.name)),
  }
}

function stats(): ProductStats {
  return {
    date: DATE,
    tick: 0,
    products: Object.fromEntries(
      PRODUCTS.map(([id, , , stored, capacity, made, used]) => [
        id,
        { quantity: stored, stored, storageCapacity: capacity, produced: flow(made, 12), consumed: flow(used, 12) },
      ]),
    ),
  }
}

/** Deterministic wobble so every product gets a distinct but stable history. */
function series(base: number, seed: number, count: number): number[] {
  return Array.from({ length: count + 1 }, (_, i) => {
    const wave = Math.sin((i + seed) * 0.9) * 0.25 + Math.cos((i * seed) % 7) * 0.1
    const ramp = i < 3 ? 0.6 + i * 0.13 : 1
    const value = Math.max(0, Math.round(base * ramp * (1 + wave)))
    return i === count ? Math.round(value * 0.4) : value // the month in progress is partial
  })
}

function history(params: URLSearchParams): ProductHistory {
  const ids = params.get("ids")?.split(",").filter(Boolean)
  const count = Number(params.get("count") ?? 12)
  const wanted = (params.get("series") ?? "produced,consumed").split(",")
  const chosen = PRODUCTS.filter(([id]) => !ids || ids.includes(id))
  return {
    date: DATE,
    tick: 0,
    resolution: "month",
    start: "57-7-1",
    products: Object.fromEntries(
      chosen.map(([id, , , stored, capacity, made, used], i) => {
        const produced = series(made, i + 1, count)
        const consumed = series(used, i + 4, count)
        const out: Record<string, (number | null)[]> = { produced, consumed }
        if (wanted.includes("stored")) {
          // Walk back from the stock now through each minute's made − used, kept between empty and full.
          const levels = new Array<number>(count + 1)
          levels[count] = stored
          for (let m = count - 1; m >= 0; m--) levels[m] = Math.min(capacity || Infinity, Math.max(0, levels[m + 1] - (produced[m + 1] - consumed[m + 1])))
          out.stored = levels
        }
        return [id, Object.fromEntries(wanted.filter((s) => out[s]).map((s) => [s, out[s]]))]
      }),
    ),
  }
}

const SOURCES: Record<string, { produced: [string, number, string?][]; consumed: [string, number, string?][] }> = {
  Product_Steel: { produced: [["Cooled caster", 16, "SteelCastingCooled"]], consumed: [["Assembly III", 8, "CpAssemblySteel"], ["Assembly III", 4, "MechPartsSteelAssembly"]] },
  Product_Electronics: { produced: [["Assembly III", 12, "ElectronicsAssembly"]], consumed: [["Maintenance depot", 3], ["Assembly III", 2, "Cp2Assembly"], ["Assembly II", 2, "LabEquipment1Assembly"]] },
  Product_ConstructionParts: { produced: [["Assembly III", 16, "CpAssemblySteel"]], consumed: [["construction", 26], ["Assembly III", 4, "Cp2Assembly"]] },
  Product_Diesel: { produced: [["Distillation (stage II)", 24, "CrudeOilRefiningT2"]], consumed: [["fuel", 5]] },
  Product_Sulfur: { produced: [["Sour water stripper", 6, "SourWaterStripping"]], consumed: [["Rubber maker", 3, "RubberProductionDiesel"], ["Mixer", 3, "SulfurNeutralization"]] },
  Product_Water: { produced: [["Groundwater pump", 330], ["Sour water stripper", 14, "SourWaterStripping"]], consumed: [["Irrigated Farm", 101], ["Boiler (gas)", 24], ["Water facility", 22], ["Cooled caster", 8]] },
  Product_WasteWater: { produced: [["Water facility", 22]], consumed: [["Liquid dump", 22, "OceanWasteWaterPumping"]] },
  Product_Virtual_PollutedAir: { produced: [["Smoke stack (large)", 60, "SmokeStackExhaust"], ["Smoke stack", 21, "SmokeStackCarbonDioxide"], ["Exhaust scrubber", 15, "ExhaustFiltering"]], consumed: [] },
  Product_Virtual_PollutedWater: { produced: [["Liquid dump", 22, "OceanWasteWaterPumping"]], consumed: [] },
  Product_CopperOre: { produced: [], consumed: [["Blast furnace", 20, "CopperSmeltingT1"]] },
  Product_MechanicalParts: { produced: [["Assembly III", 16, "MechPartsSteelAssembly"]], consumed: [["Maintenance depot", 8], ["Assembly II", 4, "VehicleParts1Assembly"], ["Assembly II", 2, "LabEquipment1Assembly"]] },
}

function sources(params: URLSearchParams): ProductSources {
  const ids = params.get("ids")?.split(",").filter(Boolean) ?? Object.keys(SOURCES)
  const names: Record<string, string> = {}
  const side = (rows: [string, number, string?][]) => ({
    total: rows.reduce((sum, r) => sum + r[1], 0),
    rows: rows.map(([what, quantity, recipe]) => {
      if (what === "construction" || what === "fuel") return { type: what, quantity }
      // The game names a recipe row's machine by its proto id, the same id as the machine groups.
      const machine = buildings().machines.find((g) => g.name === what && (!recipe || g.recipes.includes(recipe)))?.building ?? what.replace(/\W/g, "")
      names[machine] = what
      if (recipe) names[recipe] = recipe.replace(/(?<=[a-z0-9])(?=[A-Z])|(?<=[a-z])(?=[0-9])/g, " ")
      return recipe ? { type: "recipe", quantity, recipe, machine } : { type: "entity", quantity, entity: machine }
    }),
  })
  const products = Object.fromEntries(
    ids.map((id) => {
      const s = SOURCES[id] ?? { produced: [], consumed: [] }
      return [id, { produced: side(s.produced), consumed: side(s.consumed) }]
    }),
  )
  return { date: DATE, period: (params.get("period") as ProductSources["period"]) ?? "lastMonth", products, names }
}

const p = (working: number, missingInput: number, fullOutput: number, cannotWork = 0) => ({ working, missingInput, fullOutput, cannotWork })
const group = (building: string, name: string, recipes: string[], count: number, states: Record<string, number>, lastMonth: ReturnType<typeof p>, paused = 0): MachineGroup => ({
  building, name, recipes, count, constructed: count, paused, states, lastMonth, lastYear: lastMonth,
})

function buildings(): Buildings {
  return {
    note: "productivity values are % of ticks; lastMonth is the last full month, lastYear the last 12 months",
    machines: [
      group("AirSeparator", "Air separator", ["AirSeparation"], 1, { OutputFull: 1 }, p(38.2, 0, 61.8)),
      group("AssemblyElectrified", "Assembly II", ["LabEquipment1Assembly"], 1, { Working: 1 }, p(100, 0, 0)),
      group("AssemblyElectrified", "Assembly II", ["VehicleParts1Assembly"], 1, { OutputFull: 1 }, p(0, 0, 100)),
      group("AssemblyElectrifiedT2", "Assembly III", ["CpAssemblySteel"], 1, { OutputFull: 1 }, p(0, 0, 100)),
      group("AssemblyElectrifiedT2", "Assembly III", ["Cp2Assembly"], 1, { OutputFull: 1 }, p(0, 0, 100)),
      group("AssemblyElectrifiedT2", "Assembly III", ["Cp3Assembly"], 1, { OutputFull: 1 }, p(0, 0, 100)),
      group("AssemblyElectrifiedT2", "Assembly III", ["ElectronicsAssembly"], 1, { Working: 1 }, p(38.5, 0, 61.5)),
      group("AssemblyElectrifiedT2", "Assembly III", ["MechPartsSteelAssembly"], 1, { Working: 1 }, p(80.7, 0, 19.3)),
      group("BoilerCoal", "Boiler", ["SteamGenerationCoal"], 5, { Paused: 3, OutputFull: 2 }, p(25.6, 0, 74.4), 3),
      group("BoilerGas", "Boiler (gas)", ["SteamGenerationHeavyOil", "SteamGenerationLightOil"], 3, { NotEnoughInput: 2, Working: 1 }, p(27, 37.7, 35.3)),
      group("CasterCooled", "Cooled caster", ["SteelCastingCooled"], 2, { Working: 1, OutputFull: 1 }, p(38, 0, 62)),
      group("Caster", "Metal caster", ["CopperCasting"], 4, { NotEnoughInput: 2, OutputFull: 2 }, p(23.2, 50, 26.8)),
      group("CopperElectrolysis", "Copper electrolysis", ["CopperElectrolysisWithWater"], 2, { NotEnoughInput: 1, OutputFull: 1 }, p(32.1, 50, 17.9)),
      group("DistillationTowerT1", "Distillation (stage I)", ["CrudeOilRefiningT1"], 1, { Working: 1 }, p(66, 0, 34)),
      group("DistillationTowerT2", "Distillation (stage II)", ["CrudeOilRefiningT2"], 1, { Working: 1 }, p(96.7, 0, 3.3)),
      group("LandWaterPump", "Groundwater pump", ["LandWaterPumping"], 7, { Working: 3, OutputFull: 2, Paused: 2 }, p(50.6, 0, 49.4), 2),
      group("MaintenanceDepotT0", "Maintenance depot (basic)", ["MaintenanceT0Recipe"], 1, { Working: 1 }, p(93, 0, 7)),
      group("IndustrialMixer", "Mixer", ["AcidMixMixing", "SulfurNeutralization"], 1, { NotEnoughInput: 1 }, p(26.7, 31.7, 41.6)),
      group("OilPump", "Oil pump", ["OilGroundPumping"], 3, { Working: 3 }, p(100, 0, 0)),
      group("OxygenFurnace", "Oxygen furnace", ["SteelSmelting"], 2, { Working: 1, OutputFull: 1 }, p(49, 0, 51)),
      group("SmeltingFurnaceT1", "Blast furnace", ["CopperSmeltingT1"], 2, { Working: 1, Paused: 1 }, p(65.8, 0, 34.2), 1),
      group("SmeltingFurnaceT1", "Blast furnace", ["IronSmeltingT1Coal"], 2, { Working: 1, OutputFull: 1 }, p(49.7, 0, 50.3)),
      group("SourWaterStripper", "Sour water stripper", ["SourWaterStripping"], 1, { NotEnoughInput: 1 }, p(47.7, 52.3, 0)),
      group("VacuumDistillationTower", "Rubber maker", ["RubberProductionDiesel"], 1, { OutputFull: 1 }, p(0, 0, 100)),
      group("WasteDump", "Liquid dump", ["OceanWasteWaterPumping"], 1, { Working: 1 }, p(91.3, 8.7, 0)),
    ],
    others: [
      { building: "StorageUnit", name: "Unit storage", count: 24, constructed: 24, paused: 0 },
      { building: "StorageFluid", name: "Fluid storage", count: 15, constructed: 15, paused: 0 },
      { building: "StorageLoose", name: "Loose storage", count: 18, constructed: 18, paused: 0 },
      { building: "Housing", name: "Housing", count: 6, constructed: 6, paused: 0 },
      { building: "FarmT2", name: "Irrigated Farm", count: 3, constructed: 3, paused: 0 },
      { building: "PowerGeneratorT1", name: "Power generator", count: 9, constructed: 9, paused: 0 },
      { building: "TurbineHighPress", name: "High-pressure turbine", count: 6, constructed: 6, paused: 0 },
      { building: "FlatConveyorT1", name: "Flat conveyor I", count: 47, constructed: 46, paused: 0 },
      { building: "PipeT1", name: "Pipe I", count: 80, constructed: 80, paused: 0 },
      { building: "ResearchLab2", name: "Research lab I", count: 2, constructed: 2, paused: 0 },
    ],
  }
}

// ---------------------------------------------------------------- network

type Wire = [from: number, to: number]
const storage = (id: number, building: string, name: string, product: string | undefined, quantity: number, capacity: number, title?: string): NetworkNode =>
  ({ id, building, name, title, kind: "storage", product, quantity, capacity, ports: [] })
const machine = (id: number, building: string, name: string, recipes: string[]): NetworkNode =>
  ({ id, building, name, kind: "machine", recipes, ports: [] })

const NODES: NetworkNode[] = [
  storage(47, "StorageUnit", "Unit storage", "Product_MechanicalParts", 200, 200),
  storage(49, "StorageUnit", "Unit storage", "Product_Electronics", 200, 200),
  storage(51, "StorageUnit", "Unit storage", "Product_Copper", 200, 200),
  storage(52, "StorageUnit", "Unit storage", "Product_ConstructionParts", 200, 200),
  storage(188, "StorageUnit", "Unit storage", "Product_ConstructionParts2", 200, 200),
  storage(1007, "StorageUnit", "Unit storage", "Product_ConstructionParts3", 200, 200),
  storage(41, "StorageUnit", "Unit storage", "Product_Steel", 200, 200),
  storage(1013, "StorageUnit", "Unit storage", "Product_Steel", 200, 200),
  storage(1056, "StorageUnit", "Unit storage", "Product_Steel", 186, 200),
  storage(149, "StorageUnit", "Unit storage", "Product_Rubber", 200, 200),
  storage(292, "StorageUnit", "Unit storage", "Product_VehicleParts", 200, 200),
  storage(573, "StorageUnit", "Unit storage", "Product_LabEquipment", 152, 200),
  storage(147, "StorageFluid", "Fluid storage", "Product_Diesel", 108, 200, "Fuel Near Plant"),
  storage(2158, "StorageFluid", "Fluid storage", "Product_Diesel", 177, 200, "Assembly Fuel"),
  storage(2301, "StorageFluid", "Fluid storage", "Product_Diesel", 200, 200, "Assembly Fuel II"),
  storage(255, "StorageFluid", "Fluid storage", "Product_Diesel", 158, 200),
  storage(2353, "StorageFluid", "Fluid storage", "Product_Acid", 200, 200),
  storage(1806, "StorageFluid", "Fluid storage", "Product_SourWater", 0, 200),
  storage(1639, "StorageFluid", "Fluid storage", "Product_HeavyOil", 0, 200),
  storage(1640, "StorageFluid", "Fluid storage", "Product_LightOil", 0, 200),
  storage(352, "StorageFluid", "Fluid storage", "Product_Water", 130, 200),
  storage(1801, "StorageLoose", "Loose storage", "Product_Sulfur", 9, 200),
  storage(401, "StorageLoose", "Loose storage", undefined, 0, 200),
  storage(2351, "StorageLoose", "Loose storage", "Product_Limestone", 195, 200),
  storage(2355, "StorageLoose", "Loose storage", "Product_Slag", 10, 200),
  machine(46, "AssemblyElectrifiedT2", "Assembly III", ["MechPartsSteelAssembly"]),
  machine(48, "AssemblyElectrifiedT2", "Assembly III", ["ElectronicsAssembly"]),
  machine(93, "AssemblyElectrifiedT2", "Assembly III", ["Cp2Assembly"]),
  machine(971, "AssemblyElectrifiedT2", "Assembly III", ["Cp3Assembly"]),
  machine(35, "AssemblyElectrifiedT2", "Assembly III", ["CpAssemblySteel"]),
  machine(271, "AssemblyElectrified", "Assembly II", ["VehicleParts1Assembly"]),
  machine(559, "AssemblyElectrified", "Assembly II", ["LabEquipment1Assembly"]),
  machine(54, "MaintenanceDepotT0", "Maintenance depot (basic)", ["MaintenanceT0Recipe"]),
  machine(934, "CasterCooled", "Cooled caster", ["SteelCastingCooled"]),
  machine(938, "CasterCooled", "Cooled caster", ["SteelCastingCooled"]),
  machine(142, "VacuumDistillationTower", "Rubber maker", ["RubberProductionDiesel"]),
  machine(2318, "IndustrialMixer", "Mixer", ["AcidMixMixing", "SulfurNeutralization"]),
  machine(1792, "SourWaterStripper", "Sour water stripper", ["SourWaterStripping"]),
  machine(1686, "DistillationTowerT1", "Distillation (stage I)", ["CrudeOilRefiningT1"]),
  machine(1636, "DistillationTowerT2", "Distillation (stage II)", ["CrudeOilRefiningT2"]),
  machine(1697, "BoilerGas", "Boiler (gas)", ["SteamGenerationHeavyOil", "SteamGenerationLightOil"]),
  machine(84, "CopperElectrolysis", "Copper electrolysis", ["CopperElectrolysisWithWater"]),
  machine(1102, "CopperElectrolysis", "Copper electrolysis", ["CopperElectrolysisWithWater"]),
  machine(260, "FuelStationT1", "Fuel station", []),
]

const WIRES: Wire[] = [
  [46, 47], [47, 271], [47, 559], [47, 54],
  [48, 49], [49, 54], [49, 559], [49, 93], [49, 271],
  [84, 51], [1102, 51], [51, 48],
  [35, 52], [52, 93], [93, 188], [188, 971], [971, 1007], [1056, 971], [1013, 46], [41, 35],
  [934, 41], [938, 41], [934, 1056], [938, 1056], [934, 1013], [938, 1013],
  [142, 149], [271, 292], [559, 573],
  [1636, 147], [147, 142], [147, 2158], [2158, 2301], [255, 260],
  [1686, 1806], [1806, 1792], [1792, 1801], [1801, 142], [1801, 2318], [2351, 2318], [2318, 2353], [2318, 2355],
  [1686, 1639], [1636, 1640], [1639, 1697], [1640, 1697], [1686, 1636], [352, 84], [352, 1102],
]

/** Belts placed but not built yet: the ports are joined, nothing moves. */
const PLACED: Wire[] = [[142, 573]]

function network(): Network {
  const byId = new Map(NODES.map((n) => [n.id, structuredClone(n)]))
  for (const [from, to] of [...WIRES, ...PLACED]) {
    const built = !PLACED.some(([f, t]) => f === from && t === to)
    const a = byId.get(from)!
    const b = byId.get(to)!
    const out = a.kind === "storage" ? "any" : "output"
    const inp = b.kind === "storage" ? "any" : "input"
    const mark = built ? {} : { built: false }
    a.ports.push({ name: String.fromCharCode(65 + a.ports.length), type: out, to: [{ id: to, port: "A", type: inp, ...mark }], from: [] })
    b.ports.push({ name: String.fromCharCode(65 + b.ports.length), type: inp, to: [], from: [{ id: from, port: "A", type: out, ...mark }] })
  }
  const end = (id: number) => ({ id, port: "A", type: "input" })
  const balancers: Balancer[] = [
    { id: 2341, name: "U-shape balancer", paused: false, evenInputs: false, evenOutputs: false, ports: [
      { name: "A", side: "in", priority: false, ends: [end(1801)] },
      { name: "B", side: "out", priority: true, ends: [end(142)] },
      { name: "C", side: "out", priority: false, ends: [end(2318)] },
    ] },
    { id: 269, name: "Flat balancer", paused: false, evenInputs: false, evenOutputs: false, ports: [
      { name: "A", side: "in", priority: false, ends: [end(47)] },
      { name: "B", side: "out", priority: true, ends: [end(54)] },
      { name: "C", side: "out", priority: false, ends: [end(271)] },
      { name: "D", side: "out", priority: false, ends: [end(559)] },
    ] },
    { id: 550, name: "Flat balancer", paused: false, evenInputs: false, evenOutputs: false, ports: [
      { name: "A", side: "in", priority: false, ends: [end(49)] },
      { name: "B", side: "out", priority: true, ends: [end(93)] },
      { name: "C", side: "out", priority: false, ends: [end(559)] },
    ] },
    { id: 1054, name: "Flat balancer", paused: false, evenInputs: false, evenOutputs: false, ports: [
      { name: "A", side: "in", priority: false, ends: [end(934), end(938)] },
      { name: "B", side: "out", priority: true, ends: [end(41)] },
      { name: "C", side: "out", priority: false, ends: [end(1056)] },
    ] },
    { id: 1671, name: "Pipe balancer", paused: false, evenInputs: false, evenOutputs: false, ports: [
      { name: "A", side: "in", priority: true, ends: [end(1640)] },
      { name: "B", side: "in", priority: false, ends: [end(1639)] },
      { name: "C", side: "out", priority: false, ends: [end(1697)] },
    ] },
    { id: 1703, name: "Pipe balancer", paused: false, evenInputs: false, evenOutputs: true, ports: [
      { name: "A", side: "in", priority: false, ends: [end(1636)] },
      { name: "B", side: "out", priority: false, ends: [end(1697)] },
      { name: "C", side: "out", priority: false, ends: [] },
    ] },
  ]
  return { nodes: [...byId.values()], balancers }
}

function ships(): Ships {
  const fuel = (quantity: number, capacity: number, perJourney?: number) => ({ product: "Product_Diesel", quantity, capacity, perJourney })
  return {
    note: "times in game months, rates per month; a ship on a mine or oil rig departs only when it can fill its hold",
    ships: [
      {
        id: 2600, name: "Cargo ship", depotId: 2620, job: "worldCargo", status: "Transferring cargo", paused: false,
        atWorld: false, docked: true, roundTripMonths: 14.5, fuelSaver: false, fuel: fuel(180, 400, 90),
        cargo: [
          { product: "Product_CrudeOil", quantity: 420, capacity: 800 },
          { product: "Product_CrudeOil", quantity: 380, capacity: 800 },
        ],
      },
      {
        id: 2601, name: "Cargo ship", job: "none", paused: false, atWorld: false, docked: false, fuelSaver: false,
        fuel: { quantity: 0, capacity: 400 }, cargo: [],
      },
    ],
    depots: [{ id: 2620, name: "Cargo depot (2)", constructed: true, shipId: 2600, slots: 2, modules: 2, fuel: fuel(320, 400) }],
    mines: [
      {
        id: 3001, name: "Oil rig", product: "Product_CrudeOil", repaired: true, paused: false, state: "Working", level: 2,
        productionStep: 2, maxProductionSteps: 2, perMonth: 96, penaltyPercent: 0, stock: 640, stockCapacity: 2000,
      },
    ],
  }
}

function maintenance(): Maintenance {
  return {
    note: "per game month",
    kinds: [
      {
        product: "Product_Maintenance1",
        name: "Maintenance I",
        stored: 412,
        capacity: 1200,
        neededPerMonth: 38.5,
        neededMaxPerMonth: 44,
        changeLastMonth: -6.2,
        producedLastMonth: 32,
        consumedLastMonth: 38,
        consumers: [
          { building: "TruckT1", name: "Pickup", count: 14, demandPerMonth: 9.8 },
          { building: "ExcavatorT1", name: "Excavator", count: 4, demandPerMonth: 6.4 },
          { building: "OilRefinery", name: "Oil refinery", count: 1, demandPerMonth: 4.5 },
        ],
      },
    ],
    depots: [{ id: 501, building: "MaintenanceDepotT1", name: "Maintenance depot", paused: false, boosted: false, state: "Working", perMonthNow: 32 }],
  }
}

function unity(): Unity {
  return {
    available: true,
    stored: 186,
    cap: 300,
    changeLastMonth: 1.4,
    possibleChangeLastMonth: 1.9,
    generated: [{ category: "Settlement", name: "Settlement", lastMonth: 4.2 }],
    consumed: [
      { category: "WorldMines", name: "World mines", lastMonth: 2 },
      { category: "Boosts", name: "Boosts", lastMonth: 0.8 },
    ],
  }
}

function alerts(): Alerts {
  return {
    alerts: [
      { kind: "NotEnoughMaintenance", message: "Not enough maintenance", style: "Critical", suppressed: false },
      { kind: "MissingInput", message: "Missing input", style: "Warning", suppressed: false, about: "Oil refinery", entityId: 330, building: "OilRefinery" },
      { kind: "StorageFull", message: "Storage is full", style: "Warning", suppressed: false, about: "Storage (Coal)", entityId: 221, building: "StorageLoose" },
    ],
  }
}

function farms(): Farms {
  const farm = (id: number, product: string, growth: number, monthsToHarvest: number, soilWater: number, missingWater = false): Farms["farms"][number] => ({
    id,
    building: "FarmT1",
    name: "Farm",
    constructed: true,
    paused: false,
    state: missingWater ? "NotEnoughWater" : "Growing",
    crop: {
      crop: `Crop_${product.replace("Product_", "")}`,
      name: product.replace("Product_", ""),
      product,
      started: true,
      growth,
      monthsToHarvest,
      monthsToGrow: 12,
      harvestEstimate: 120,
      missingWater,
      daysMissingWater: missingWater ? 6 : 0,
      willDrySoon: false,
    },
    irrigating: true,
    soilWater,
    soilWaterCapacity: 100,
    waterNeedPerMonth: 12,
    fertility: 92,
    fertilityTarget: 100,
    fertilityNeededPerDay: 0.2,
    irrigationWater: 38,
    irrigationWaterCapacity: 60,
    fertilizer: 21,
    fertilizerCapacity: 50,
    rotation: [`Crop_${product.replace("Product_", "")}`, "Crop_GreenManure", null, null],
    rotationIndex: 0,
    rotationMonths: 24,
    yieldPerYear: [{ product, quantity: 240 }],
    waiting: [],
  })
  return { note: "times in game months", farms: [farm(601, "Product_Potato", 62, 4.5, 80), farm(602, "Product_Potato", 20, 9.6, 6, true)] }
}

function wells(): Wells {
  const pump = (id: number, title: string, working: number, paused = false) => ({
    id, building: "LandWaterPump", name: "Groundwater pump", title, constructed: true, paused,
    maxPerMonth: 48, workingLastMonth: paused ? undefined : working, drawPerMonth: paused ? undefined : 48 * working / 100,
  })
  return {
    weather: { current: "Sunny", next: "Rainy", rainIntensity: 0, rainThisYear: 300 },
    depletedPumpSpeed: 40,
    reserves: [
      {
        product: "Product_Water", name: "Water", quantity: 41_200, capacity: 60_000, percentFull: 69, refillsFromRain: true,
        refillPerMonthNow: 0, refillThisYear: 5_000, drawPerMonth: 96, pumps: [pump(316, "Farm pump A", 100), pump(387, "Farm pump B", 100)],
      },
      {
        product: "Product_Water", name: "Water", quantity: 58_900, capacity: 60_000, percentFull: 98, refillsFromRain: true,
        refillPerMonthNow: 0, refillThisYear: 5_000, drawPerMonth: 31, pumps: [pump(459, "Concrete pump", 33), pump(606, "Spare pump", 0, true)],
      },
      {
        product: "Product_CrudeOil", name: "Crude oil", quantity: 3_400, capacity: 20_000, percentFull: 17, refillsFromRain: false,
        drawPerMonth: 0, pumps: [{ id: 162, building: "OilPump", name: "Oil pump", constructed: true, paused: true, maxPerMonth: 30 }],
      },
    ],
  }
}

function world(): World {
  return {
    note: "times in game months",
    homeId: 0,
    mapWidth: 1200,
    mapHeight: 800,
    routes: [
      { from: 0, to: 4 },
      { from: 0, to: 21 },
      { from: 4, to: 9 },
      { from: 9, to: 18 },
      { from: 12, to: 17 },
      { from: 12, to: 21 },
    ],
    ship: {
      id: 700,
      title: "Main ship",
      status: "Docked",
      x: 560,
      y: 380,
      atHome: true,
      atWorld: false,
      docked: true,
      inBattle: false,
      exploring: false,
      hp: 1200,
      maxHp: 2000,
      minOperableHp: 600,
      fuel: 240,
      fuelCapacity: 400,
      fuelProduct: "Product_Diesel",
      crewRequired: 20,
      hasCrew: true,
      battleScore: 210,
      weapons: [{ part: "Gun0", name: "Gun I", damage: 30, range: 4, avgDamagePer10Rounds: 210 }],
      parts: ["Gun0", "ArmorT1", "EngineT1", "BridgeT1"],
      cargo: [],
    },
    locations: [
      { id: 0, name: "Home", state: "Explored", x: 560, y: 380 },
      {
        id: 4,
        name: "Oil rig",
        state: "Explored",
        x: 700,
        y: 440,
        site: { id: 391, kind: "mine", name: "Oil rig", product: "Product_CrudeOil", repaired: true, level: 1, perMonth: 60, unityPerMonth: 1 },
        roundTrip: { distance: 6, months: 6.6, fuel: 48 },
      },
      {
        id: 9,
        name: "Oil rig",
        state: "NotExplored",
        x: 860,
        y: 520,
        site: { id: 2837, kind: "mine", name: "Oil rig", product: "Product_CrudeOil", repaired: false, repairCost: [{ product: "Product_ConstructionParts2", quantity: 120 }] },
        enemy: { known: true, battleScore: 340, hp: 900, ships: 2 },
        roundTrip: { distance: 11, months: 12.2, fuel: 88 },
      },
      {
        id: 21,
        name: "Coal mine",
        state: "Explored",
        x: 450,
        y: 500,
        site: { id: 2901, kind: "mine", name: "Coal mine", product: "Product_Coal", repaired: false, repairCost: [{ product: "Product_ConstructionParts", quantity: 60 }] },
        enemy: { known: true, battleScore: 130, hp: 400, ships: 1 },
        roundTrip: { distance: 8, months: 8.8, fuel: 64 },
      },
      {
        id: 12,
        name: "Wreck",
        state: "Explored",
        x: 330,
        y: 420,
        site: { id: 3001, kind: "cargoShipWreck", name: "Cargo ship wreck", repaired: false, repairCost: [{ product: "Product_ConstructionParts", quantity: 80 }] },
        hasLoot: true,
        roundTrip: { distance: 8, months: 8.8, fuel: 64 },
      },
      { id: 17, name: "Location 17", state: "NotExplored", x: 240, y: 300, roundTrip: { distance: 14, months: 15.4, fuel: 112 } },
      { id: 18, name: "Location 18", state: "NotExplored", x: 960, y: 380, hasLoot: true, roundTrip: { distance: 15, months: 16.5, fuel: 120 } },
      { id: 15, state: "Hidden" },
    ],
  }
}

export function mockResponse(route: string, params: URLSearchParams): Response {
  const json = (body: unknown) => Response.json(body, { headers: { "x-coi-mock": "1", "cache-control": "no-store" } })
  switch (route) {
    case "api/v1/game-info": return json(gameInfo())
    case "api/v1/server-info": return json({ date: DATE, tick: 0, port: 3073, otherOrigins: "get" })
    case "api/v1/products": return json(catalog())
    case "api/v1/products/stats": return json(stats())
    case "api/v1/products/history": return json(history(params))
    case "api/v1/products/sources": return json(sources(params))
    case "api/v1/mod/foreman/buildings": return json(params.get("detail") === "true" ? { ...buildings(), detail: machineDetail() } : buildings())
    case "api/v1/mod/foreman/network": return json(network())
    case "api/v1/mod/foreman/ships": return json(ships())
    case "api/v1/mod/foreman/maintenance": return json(maintenance())
    case "api/v1/mod/foreman/unity": return json(unity())
    case "api/v1/mod/foreman/alerts": return json(alerts())
    case "api/v1/mod/foreman/farms": return json(farms())
    case "api/v1/mod/foreman/world": return json(world())
    case "api/v1/mod/foreman/wells": return json(wells())
    case "api/v1/mod/foreman/population": return json(population())
    case "api/v1/mod/foreman/layout": return json(layout())
    case "api/v1/mod/foreman/power": return json(power(params))
    case "api/v1/mod/foreman/research": return json(research())
    case "api/v1/mod/foreman/terrain": return json(terrain())
    case "api/v1/mod/foreman/vitals": return json(vitals())
    case "api/v1/mod/foreman/settings": return json(modSettings())
    case "api/v1/mod/foreman/recipes": return json(gameData())
    case "api/v1/mod/foreman/recipes/state": return json(gameState())
    case "api/v1/mod/foreman/history": return json(vitalsHistory(params))
  }
  if (route.startsWith("api/v1/icons/")) return new Response(null, { status: 404 }) // no icons offline
  return Response.json({ error: "not in demo data" }, { status: 404 })
}

/**
 * /api/v1/mod/foreman/power: one plant with two boilers, four turbines (auto-balance on two) and eight generators. Demand
 * jumps now and then; while the stopped turbines spin up again the grid is short for a few seconds. A second shaft has
 * two turbines and no generators (as the vitals note says).
 */
function power(params: URLSearchParams): Power {
  const seconds = Math.min(600, Math.max(1, Number(params.get("seconds") ?? 60) || 60))
  const series = Array.from({ length: seconds }, (_, i) => {
    const demand = 9000 + 2500 * Math.sin(i / 9) + (i % 37 < 4 ? 3500 : 0)
    const capacity = i % 37 < 4 ? 11000 : 16000
    return {
      capacityKw: capacity,
      capacityMinKw: capacity - 300,
      demandKw: Math.round(demand),
      demandMaxKw: Math.round(demand + 400),
      consumedKw: Math.round(Math.min(demand, capacity)),
      shortTicks: demand + 400 > capacity - 300 ? 4 : 0,
    }
  })
  const shortTicks = series.reduce((s, r) => s + r.shortTicks, 0)
  const productivity = (working: number, missingInput = 0) => ({ working, missingInput, fullOutput: 100 - working - missingInput, cannotWork: 0 })
  const turbine = (id: number, title: string, autoBalance: boolean, powerKw: number) => ({
    id, building: "TurbineHighPress", name: "High-pressure turbine", title, constructed: true, paused: false,
    state: powerKw > 0 ? "Working" : "Idle", autoBalance, offByAutoBalance: autoBalance && powerKw === 0,
    spinUpPct: powerKw > 0 ? 100 : 0, powerKw, maxPowerKw: 6000, efficiencyPct: powerKw > 0 ? 100 : 0, input: "Product_SteamHi",
    lastMonth: productivity(autoBalance ? 55 : 90),
    recent: { seconds, runningPct: autoBalance ? 58 : 96, autoBalanceOffPct: autoBalance ? 40 : 0, starts: autoBalance ? 6 : 1,
      powerAvgKw: autoBalance ? 2900 : 4800, spinUpAvgPct: autoBalance ? 71 : 99, chargeMinPct: 22, chargeMaxPct: 81 },
  })
  const generators = Array.from({ length: 8 }, (_, i) => ({
    id: 625 + i, building: "PowerGeneratorT1", name: "Power generator", constructed: true, paused: false, state: "Working",
    usedMechKw: 2100, mechInputKw: 3000, generatedKw: 1400, maxKw: 2000, priority: 5, surplusGenerator: false,
  }))
  return {
    spinUpKnown: true,
    grid: {
      capacityKw: 16000, maxCapacityKw: 16000, demandKw: 11200, consumedKw: 11200, generatedKw: 11200, wastedKw: 0,
      surplusDemandKw: 0, generators: 8, consumers: 214,
      lastMonth: { generatedKw: 9800, consumedKw: 9800, capacityKw: 15200 },
    },
    recent: {
      seconds, ticksPerSecond: 10, ticks: seconds * 10, shortTicks, shortPct: Math.round((1000 * shortTicks) / (seconds * 10)) / 10,
      shortSpells: Math.ceil(seconds / 37), longestSpellSeconds: 4, missingMaxKw: 2100, missingAvgKw: 900,
      capacityMinKw: 10700, capacityAvgKw: 15100, demandMaxKw: 15000, demandAvgKw: 9900, consumedAvgKw: 9800, marginMinKw: -2100,
      series: params.get("series") === "true" ? series : undefined,
    },
    producers: [{ building: "PowerGeneratorT1", name: "Power generator", count: 8, producedKw: 11200, wastedKw: 0, capacityKw: 16000, lastMonthKw: 9800 }],
    consumers: [
      { building: "AssemblyElectrifiedT3", name: "Assembly III", count: 14, consumedKw: 3500, demandKw: 3500, maxKw: 4200, lastMonthKw: 3100 },
      { building: "ArcFurnace", name: "Arc furnace", count: 2, consumedKw: 2000, demandKw: 2000, maxKw: 2000, lastMonthKw: 1700 },
      { building: "AirSeparator", name: "Air separator", count: 3, consumedKw: 1500, demandKw: 1500, maxKw: 1500, lastMonthKw: 1400 },
    ],
    shafts: [{
      id: 621, connected: true, chargePct: 46, inputScalePct: 100, outputScalePct: 100, utilizationPct: 70, inputAllowed: true,
      outputAllowed: true, storedKw: 9200, storeCapacityKw: 20000, buildings: 13, turbinesKw: 18000, turbinesMaxKw: 24000,
      generatorsMechKw: 24000, generatorsMaxKw: 16000, generatedKw: 11200,
      turbines: [turbine(623, "Turbine I", false, 6000), turbine(622, "Turbine II", true, 0), turbine(621, "Turbine III", false, 6000), turbine(624, "Turbine IV", true, 6000)],
      generators,
      flywheels: [{ id: 633, building: "FlyWheel", name: "Flywheel", constructed: true }],
    }, {
      // Turbines built with no generators on the shaft: their steam makes no electricity.
      id: 4530, connected: true, chargePct: 2, inputScalePct: 100, outputScalePct: 100, utilizationPct: 0, inputAllowed: true,
      outputAllowed: true, storedKw: 0, storeCapacityKw: 0, buildings: 2, turbinesKw: 0, turbinesMaxKw: 12000,
      generatorsMechKw: 0, generatorsMaxKw: 0, generatedKw: 0,
      turbines: [4530, 4531].map((id) => ({
        ...turbine(id, "", false, 0),
        state: "NotEnoughInput", lastMonth: productivity(0, 100),
        recent: { seconds, runningPct: 0, autoBalanceOffPct: 0, starts: 0, powerAvgKw: 0, spinUpAvgPct: 0, chargeMinPct: 1, chargeMaxPct: 3 },
      })),
      generators: [],
      flywheels: [],
    }],
    boilers: [
      { id: 600, building: "BoilerCoal", name: "Boiler", recipes: ["SteamGenerationCoal"], constructed: true, paused: false, state: "Working", lastMonth: productivity(94) },
      { id: 601, building: "BoilerCoal", name: "Boiler", recipes: ["SteamGenerationCoal"], constructed: true, paused: false, state: "Working", lastMonth: productivity(100) },
    ],
  }
}

/** /api/v1/mod/foreman/research: two labs, Water recovery in progress, Power generation III queued. */
function research(): Research {
  const node = (id: string, name: string, cost: number, parents: string[], state: Research["queue"][number]["state"], stepsDone = 0, inQueue?: number) => ({
    id, name, state, stepsDone: state === "Researched" ? cost : stepsDone, cost,
    progressPct: state === "Researched" ? 100 : Math.round((1000 * stepsDone) / cost) / 10,
    timesResearched: state === "Researched" ? 1 : 0, maxResearchCount: 1, parents, lab: "ResearchLab3", labTier: 1,
    canBeEnqueued: state === "NotResearched", inQueue, lockedByCondition: false,
  })
  const nodes = [
    node("ResearchCp3Packing", "Construction III", 60, [], "Researched"),
    node("ResearchPowerGeneration2", "Power generation II", 30, [], "Researched"),
    node("ResearchResearchLab3", "Research lab II", 72, [], "Researched"),
    node("ResearchWaterRecovery", "Water recovery", 48, ["ResearchCp3Packing", "ResearchPowerGeneration2"], "InProgress", 20),
    node("ResearchPowerGeneration3", "Power generation III", 72, ["ResearchResearchLab3", "ResearchWaterRecovery"], "NotResearched", 0, 0),
    node("ResearchArcFurnaceT1", "Arc furnace I", 96, ["ResearchResearchLab3"], "NotResearched"),
    node("ResearchPlasticProduction", "Plastic", 72, [], "NotResearched"),
    node("ResearchPolySiliconProduction", "Silicon & electronics II", 96, ["ResearchArcFurnaceT1", "ResearchPlasticProduction"], "NotResearched"),
    node("ResearchCp4Packing", "Construction IV", 128, ["ResearchPolySiliconProduction"], "NotResearched"),
    node("ResearchPowerGeneration4", "Power generation IV", 108, ["ResearchCp4Packing", "ResearchPowerGeneration3"], "NotResearched"),
  ]
  const lab = (id: number, working: number) => ({
    id, building: "ResearchLab3", name: "Research lab II", tier: 1, constructed: true, paused: false, state: "Working",
    researching: "ResearchWaterRecovery", stepsPerMonth: 1.2, efficiencyPct: 100,
    lastMonth: { working, missingInput: 100 - working, idle: 0, cannotWork: 0 },
  })
  return {
    available: true, hasActiveLab: true, researchedCount: 141, nodeCount: 228,
    stepsPerMonthAtFullSpeed: 2.4, stepsPerMonthLastMonth: 2.04,
    current: nodes[3], queue: [nodes[4]], labs: [lab(3021, 90), lab(3022, 80)], nodes,
  }
}

/** /api/v1/mod/foreman/population: a settlement close to full, with a few free workers and two foods. */
function population(): Population {
  const house = (id: number, population: number) => ({ id, building: "HousingT1", name: "Housing I", population, capacity: 120 })
  const housing = [house(21, 120), house(22, 120), house(23, 120), house(24, 96)]
  const workers = (building: string, name: string, count: number, needed: number, assigned = needed) => ({ building, name, count, needed, assigned })
  return {
    population: 456,
    homeless: 0,
    housingCapacity: 480,
    freeHousing: 24,
    populationChangeLastMonth: 3,
    starvedLastMonth: 0,
    starving: false,
    monthsOfFood: 14,
    health: {
      lastMonth: -2,
      thisMonth: -1.4,
      causes: [
        { category: "AirPollution", name: "Air pollution", change: -6.5, max: -6.5 },
        { category: "WaterPollution", name: "Water pollution", change: -2.4, max: -2.4 },
        { category: "AirPollutionVehicles", name: "Vehicles pollution", change: -1.2, max: -1.2 },
        { category: "AirPollutionShips", name: "Ships pollution", change: -0.6, max: -0.6 },
        { category: "WasteInSettlement", name: "Waste in settlement", change: -4, max: -4 },
        { category: "Base", name: "Base", change: 10, max: 10 },
        { category: "Food", name: "Food", change: 1.5, max: 3 },
        { category: "WaterNeed", name: "Water", change: 1, max: 1 },
      ],
    },
    freeWorkers: 18,
    freeWorkersOrMissing: 18,
    workersWithheld: 0,
    workersNeeded: 438,
    workersAssigned: 438,
    workersByBuilding: [
      workers("TruckT1", "Pickup", 24, 96),
      workers("ExcavatorT1", "Excavator", 6, 36),
      workers("SmeltingFurnaceT1", "Blast furnace", 4, 32),
      workers("FarmT1", "Farm", 4, 24),
      workers("AssemblyElectrifiedT2", "Assembly III", 3, 24),
      workers("CasterT1", "Metal caster", 4, 16),
    ],
    settlements: [
      {
        id: 21,
        population: 456,
        housingCapacity: 480,
        freeHousing: 24,
        starving: false,
        starvedLastMonth: 0,
        monthsOfFood: 14,
        housing,
        foods: [
          { product: "Product_Potato", name: "Potato", category: "FoodCategory_Carbs", perMonth: 11.2, stored: 140, capacity: 400, satisfied: true },
          { product: "Product_Vegetables", name: "Vegetables", category: "FoodCategory_Vitamins", perMonth: 11.2, stored: 18, capacity: 400, satisfied: true },
        ],
        needs: [
          { need: "FoodNeed", name: "Food", metLastMonth: 100 },
          { need: "WaterNeed", name: "Water", metLastMonth: 100 },
          { need: "HouseholdGoodsNeed", name: "Household goods", metLastMonth: 0 },
        ],
      },
    ],
  }
}

/** /api/v1/mod/foreman/terrain: home island around the mock base, an iron island east, a copper/limestone island north. */
function terrain(): Terrain {
  const cell = 16, size = 384
  const materials = [
    { index: 0, id: "Rock_Terrain", name: "Rock", product: "Product_Rock", productName: "Rock", perTileCubed: 2 },
    { index: 1, id: "Dirt_Terrain", name: "Dirt", product: "Product_Dirt", productName: "Dirt", perTileCubed: 2 },
    { index: 2, id: "IronOre_Terrain", name: "Iron ore", product: "Product_IronOre", productName: "Iron ore", perTileCubed: 2 },
    { index: 3, id: "CopperOre_Terrain", name: "Copper ore", product: "Product_CopperOre", productName: "Copper ore", perTileCubed: 2 },
    { index: 4, id: "Limestone_Terrain", name: "Limestone", product: "Product_Limestone", productName: "Limestone", perTileCubed: 2 },
    { index: 5, id: "Coal_Terrain", name: "Coal", product: "Product_Coal", productName: "Coal", perTileCubed: 2 },
  ]
  const islands = [
    { x: 40, y: 30, r: 95, ore: { 5: 0.3, 4: 0.2 } as Record<number, number> },
    { x: 260, y: 70, r: 55, ore: { 2: 1 } as Record<number, number> },
    { x: 70, y: 280, r: 50, ore: { 3: 0.8, 4: 0.6 } as Record<number, number> },
  ]
  const cells: Terrain["cells"] = []
  for (let cy = 0; cy < size / cell; cy++) {
    for (let cx = 0; cx < size / cell; cx++) {
      const x = cx * cell + cell / 2, y = cy * cell + cell / 2
      // Distance into the nearest island, in tiles: positive on land.
      const best = islands.map((i) => ({ i, d: i.r - Math.hypot(x - i.x, y - i.y) })).sort((a, b) => b.d - a.d)[0]
      const landShare = Math.max(0, Math.min(1, 0.5 + best.d / cell))
      const land = Math.round(cell * cell * landShare), sea = cell * cell - land
      const quantity: Record<string, number> = {}
      if (land > 0) {
        quantity["0"] = land * 20
        quantity["1"] = land * 4
        for (const [k, share] of Object.entries(best.i.ore)) {
          if (best.d > 10) quantity[k] = Math.round(land * 18 * share * Math.min(1, best.d / 40))
        }
      }
      cells.push({
        cx, cy, x0: cx * cell, y0: cy * cell, x1: cx * cell + cell - 1, y1: cy * cell + cell - 1, land, sea, offLimits: 0,
        heightAvg: land > 0 ? Math.round(Math.max(1, best.d / 4)) : undefined,
        seaDepthAvg: sea > 0 ? Math.round(Math.min(18, Math.max(1, -best.d / 6)) * 10) / 10 : undefined,
        seaDepthMax: sea > 0 ? Math.round(Math.min(20, Math.max(1.5, -best.d / 5))) : undefined,
        top: land > 0 ? { "1": land } : undefined,
        quantity,
      })
    }
  }
  return {
    available: true, width: size, height: size, cell, depth: 20, materials, cells,
    mineTowers: [{ id: 901, name: "Mine control tower", x: 70, y: 70, minX: 50, minY: 50, maxX: 95, maxY: 95 }],
  }
}

/** /api/v1/mod/foreman/layout: one steel lane (ore in from the east, steel out to the west) with its storages and belts. */
const LAYOUT_BUILDINGS: LayoutBuilding[] = [
  { id: 801, building: "StorageLooseT2", name: "Loose storage II", kind: "storage", title: "Iron ore", constructed: true, x: 62, y: 22, z: 2, rotation: 270, minX: 60, minY: 20, maxX: 64, maxY: 24 },
  { id: 802, building: "CrusherLarge", name: "Crusher (large)", kind: "machine", constructed: true, x: 52, y: 22, z: 2, rotation: 270, minX: 49, minY: 15, maxX: 56, maxY: 29, recipes: ["IronOreCrushing"] },
  { id: 803, building: "SmeltingFurnaceT2", name: "Blast furnace II", kind: "machine", title: "Steel Lane I", constructed: true, x: 35, y: 24, z: 2, rotation: 180, minX: 31, minY: 22, maxX: 39, maxY: 27, recipes: ["IronSmeltingT2"] },
  { id: 804, building: "OxygenFurnaceT2", name: "Oxygen furnace II", kind: "machine", constructed: true, x: 24, y: 24, z: 2, rotation: 180, minX: 21, minY: 22, maxX: 27, maxY: 26, recipes: ["SteelSmeltingT2"] },
  { id: 805, building: "CasterCooledT2", name: "Cooled caster II", kind: "machine", constructed: true, x: 14, y: 24, z: 2, rotation: 180, minX: 12, minY: 21, maxX: 16, maxY: 27, recipes: ["SteelCastingCooled"] },
  { id: 806, building: "StorageUnitT2", name: "Unit storage II", kind: "storage", title: "Steel", constructed: true, x: 5, y: 24, z: 2, rotation: 0, minX: 3, minY: 22, maxX: 7, maxY: 26 },
  { id: 807, building: "AirSeparator", name: "Air separator", kind: "machine", constructed: true, x: 24, y: 12, z: 2, rotation: 90, minX: 21, minY: 8, maxX: 26, maxY: 16, recipes: ["AirSeparation"] },
  { id: 808, building: "SmeltingFurnaceT2", name: "Blast furnace II", kind: "machine", title: "Steel Lane II", constructed: false, x: 35, y: 33, z: 2, rotation: 180, minX: 31, minY: 31, maxX: 39, maxY: 36, recipes: ["IronSmeltingT2"] },
  { id: 809, building: "SmokeStackLarge", name: "Smoke stack (large)", kind: "machine", constructed: true, x: 29, y: 18, z: 2, rotation: 180, minX: 28, minY: 17, maxX: 29, maxY: 18 },
  { id: 810, building: "ZipperFlat", name: "Flat balancer", kind: "balancer", constructed: true, x: 9, y: 24, z: 2, rotation: 0, minX: 9, minY: 24, maxX: 9, maxY: 24 },
  // The Vitals demo's chains: diesel (distillation, one placed and not built), the diesel generators (one paused) and
  // the maintenance depots, north of the steel lane, so Show on map has something to light.
  { id: 821, building: "DistillationTowerT2", name: "Distillation (stage II)", kind: "machine", constructed: true, x: 24, y: 50, z: 2, rotation: 0, minX: 20, minY: 46, maxX: 27, maxY: 53, recipes: ["CrudeOilRefiningT2"] },
  { id: 822, building: "DistillationTowerT2", name: "Distillation (stage II)", kind: "machine", constructed: false, x: 34, y: 50, z: 2, rotation: 0, minX: 30, minY: 46, maxX: 37, maxY: 53, recipes: ["CrudeOilRefiningT2"] },
  { id: 823, building: "StorageFluid", name: "Fluid storage", kind: "storage", title: "Diesel", constructed: true, x: 43, y: 49, z: 2, rotation: 0, minX: 42, minY: 47, maxX: 45, maxY: 50 },
  { id: 824, building: "DieselGenerator", name: "Diesel generator", kind: "machine", constructed: true, x: 53, y: 48, z: 2, rotation: 0, minX: 52, minY: 46, maxX: 55, maxY: 49 },
  { id: 825, building: "DieselGenerator", name: "Diesel generator", kind: "machine", constructed: true, x: 53, y: 53, z: 2, rotation: 0, minX: 52, minY: 51, maxX: 55, maxY: 54 },
  { id: 826, building: "MaintenanceDepotT1", name: "Maintenance depot", kind: "machine", constructed: true, x: 6, y: 47, z: 2, rotation: 0, minX: 3, minY: 44, maxX: 9, maxY: 50 },
  { id: 827, building: "MaintenanceDepotT1", name: "Maintenance depot", kind: "machine", constructed: true, x: 6, y: 55, z: 2, rotation: 0, minX: 3, minY: 52, maxX: 9, maxY: 58 },
  { id: 811, building: "AssemblyElectrifiedT2", name: "Assembly III", kind: "machine", constructed: true, x: 6, y: 33, z: 2, rotation: 0, minX: 3, minY: 31, maxX: 8, maxY: 35, recipes: ["CpAssemblySteel"] },
]

function layout(): Layout {
  const belt = (id: number, building: string, name: string, pivots: [number, number, number][], constructed = true) => {
    let length = 0
    for (let i = 1; i < pivots.length; i++) length += Math.abs(pivots[i][0] - pivots[i - 1][0]) + Math.abs(pivots[i][1] - pivots[i - 1][1])
    return { id, building, name, constructed, length, pivots }
  }
  return {
    buildings: [...LAYOUT_BUILDINGS, ...yardMachines().map((m) => m.footprint)],
    transports: [
      belt(901, "LooseMaterialConveyorT1", "U-shape conveyor I", [[59, 22, 2], [57, 22, 2]]),
      belt(902, "LooseMaterialConveyorT1", "U-shape conveyor I", [[48, 22, 2], [44, 22, 2], [44, 24, 2], [40, 24, 2]]),
      belt(903, "MoltenMetalChannel", "Molten channel", [[30, 24, 2], [28, 24, 2]]),
      belt(904, "MoltenMetalChannel", "Molten channel", [[20, 24, 2], [17, 24, 2]]),
      belt(905, "PipeT2", "Pipe II", [[24, 17, 2], [24, 21, 2]]),
      belt(906, "FlatConveyorT1", "Flat conveyor I", [[11, 24, 2], [10, 24, 2]]),
      belt(907, "FlatConveyorT1", "Flat conveyor I", [[8, 24, 2], [8, 24, 2]]),
      belt(908, "FlatConveyorT1", "Flat conveyor I", [[9, 25, 2], [9, 33, 2]]),
      belt(909, "LooseMaterialConveyorT1", "U-shape conveyor I", [[44, 29, 3], [44, 33, 3], [40, 33, 2]], false),
      belt(910, "PipeT2", "Pipe II", [[30, 26, 3], [29, 26, 3], [29, 19, 3]]),
      belt(911, "PipeT2", "Pipe II", [[28, 49, 2], [41, 49, 2]]),
      belt(912, "PipeT2", "Pipe II", [[46, 48, 2], [51, 48, 2]]),
      belt(913, "PipeT2", "Pipe II", [[46, 49, 2], [48, 49, 2], [48, 52, 2], [51, 52, 2]]),
      belt(914, "FlatConveyorT1", "Flat conveyor I", [[6, 38, 2], [6, 43, 2]]),
    ],
  }
}

function layoutMachines(): MachineDetail[] {
  const time = (working: number, missingInput: number, fullOutput: number) => ({ working, missingInput, fullOutput, cannotWork: 0 })
  return LAYOUT_BUILDINGS.filter((b) => b.kind === "machine").map((b) => ({
    id: b.id,
    building: b.building,
    name: b.name,
    recipes: b.recipes ?? [],
    constructed: b.constructed,
    paused: b.id === 824,
    state: !b.constructed ? "NotConstructed" : b.id === 824 ? "Paused" : "Working",
    lastMonth: b.id === 802 ? time(0, 54, 46) : b.id === 805 ? time(25, 50, 25) : b.id === 811 ? time(30, 65, 5) : time(90, 5, 5),
  }))
}

/**
 * The machines the groups count beyond the drawn base, so the Machines page, the machine panel and the map agree: each
 * gets an id from 9001 and a 6×5 footprint in a yard north of the base, eight to a row, with its group's time and pauses.
 */
function yardMachines(): { detail: MachineDetail; footprint: LayoutBuilding }[] {
  const drawn = LAYOUT_BUILDINGS.filter((b) => b.kind === "machine")
  const yard: { detail: MachineDetail; footprint: LayoutBuilding }[] = []
  for (const g of buildings().machines) {
    const have = drawn.filter((b) => b.building === g.building && (b.recipes ?? []).some((r) => g.recipes.includes(r))).length
    for (let i = have; i < g.count; i++) {
      const n = yard.length
      const id = 9001 + n
      const minX = 3 + (n % 8) * 8
      const minY = 64 + Math.floor(n / 8) * 7
      const paused = i < g.paused
      // Paused all last month (0.8.9: nothing counted, paused 100); the first one running again was paused 40 % of it.
      const lastMonth = paused
        ? { working: 0, missingInput: 0, fullOutput: 0, cannotWork: 0, paused: 100 }
        : i === g.paused && g.paused > 0 && g.lastMonth ? { ...g.lastMonth, paused: 40 } : g.lastMonth
      yard.push({
        detail: { id, building: g.building, name: g.name, recipes: g.recipes, constructed: true, paused, state: paused ? "Paused" : "Working", lastMonth },
        footprint: { id, building: g.building, name: g.name, kind: "machine", constructed: true, x: minX + 3, y: minY + 2, z: 2, rotation: 0, minX, minY, maxX: minX + 5, maxY: minY + 4, recipes: g.recipes },
      })
    }
  }
  return yard
}

/** One detail row per machine the groups count: the drawn base's machines, then the yard's, each with its history. */
function machineDetail(): MachineDetail[] {
  return [...layoutMachines(), ...yardMachines().map((m) => m.detail)].map(withHistory)
}

/**
 * A made-up history ending in the machine's last month: healthier the further back, with a wobble per machine, so a
 * building that went wrong lately shows it, as the game's window would.
 */
function withHistory(m: MachineDetail): MachineDetail {
  if (!m.constructed || !m.lastMonth) return m
  const last = m.lastMonth
  const healthy = { working: 92, missingInput: 3, fullOutput: 5, cannotWork: 0 }
  const at = (age: number, of: number, start: typeof last) => {
    const t = Math.min(1, age / of)
    const wobble = ((m.id * 7 + age * 13) % 9) - 4
    const working = Math.max(0, Math.min(100, start.working + (healthy.working - start.working) * t * 0.85 + wobble))
    const rest = start.missingInput + start.fullOutput + start.cannotWork || 1
    const share = (v: number) => Math.round(((100 - working) * v) / rest * 10) / 10
    return { working: Math.round(working * 10) / 10, missingInput: share(start.missingInput), fullOutput: share(start.fullOutput), cannotWork: share(start.cannotWork) }
  }
  // A machine in the yard was placed a few months ago; the drawn base has been there for years.
  const months = m.id >= 9001 ? 4 + (m.id % 9) : 12
  return {
    ...m,
    months: Array.from({ length: months }, (_, i) => (i === months - 1 ? last : at(months - 1 - i, 11, last))),
    years: m.id >= 9001 ? undefined : Array.from({ length: 6 }, (_, i) => at(5 - i, 5, m.lastYear ?? last)),
  }
}

/** A row whose level comes from its run-out (worse of now and the run-out). */
function withRunOut(row: Omit<VitalsRow, "runOut">, runOut: VitalsRunOut): VitalsRow {
  const rank = { ok: 0, watch: 1, critical: 2 } as const
  return { ...row, level: rank[runOut.level] > rank[row.levelNow] ? runOut.level : row.levelNow, runOut }
}

/** The mod's own config.json: the demo has the same settings, defaults, limits and descriptions as the game. */
type ConfigEntry = { default: number | boolean | string; is_integer?: boolean; description?: string; min?: number; max?: number; max_length?: number; regex?: string }

let mockConfig: Record<string, ConfigEntry> | undefined
let mockSettingsList: ModSetting[] | undefined

/** The demo's settings for "this save": read once from the mod's config.json, kept in the dev server's memory, changed by POST like the game's. */
function mockSettings(): ModSetting[] {
  if (mockSettingsList) {
    return mockSettingsList
  }

  try {
    mockConfig = JSON.parse(readFileSync(join(process.cwd(), "..", "Foreman", "src", "Foreman", "config.json"), "utf8")) as Record<string, ConfigEntry>
  } catch {
    mockConfig = { yellowMinutes: { default: 60, is_integer: true, min: 5, max: 600 }, redMinutes: { default: 30, is_integer: true, min: 1, max: 600 }, alertsEnabled: { default: true } }
  }

  mockSettingsList = Object.entries(mockConfig)
    .sort(([x], [y]) => (x < y ? -1 : x > y ? 1 : 0))
    .map(([name, entry]): ModSetting => {
      const base = { name, description: entry.description ?? "", changed: false }
      if (typeof entry.default === "boolean") {
        return { ...base, kind: "bool", boolValue: entry.default, boolDefault: entry.default }
      }

      if (typeof entry.default === "string") {
        return { ...base, kind: "string", textValue: entry.default, textDefault: entry.default }
      }

      return { ...base, kind: entry.is_integer ? "integer" : "number", numberValue: entry.default, numberDefault: entry.default, min: entry.min, max: entry.max }
    })
  return mockSettingsList
}

/** /api/v1/mod/foreman/settings */
function modSettings(): SettingsResponse {
  return {
    note: "Foreman's settings for this save (the mod's config.json, saved with the save). The game's Mods window sets them when a game starts or Foreman is added to a save; after that, POST this route (the dashboard's Settings page does).",
    settings: mockSettings().map((s) => ({ ...s })),
  }
}

/** The settings in /vitals, made to agree as the mod does (red set at or above yellow: the smaller is red). */
function mockVitalsSettings(): VitalsSettings {
  const value = (name: string) => mockSettings().find((s) => s.name === name)
  const yellow = value("yellowMinutes")?.numberValue ?? 60
  const red = value("redMinutes")?.numberValue ?? 30
  const alertsEnabled = value("alertsEnabled")?.boolValue ?? true
  if (red > yellow) {
    return { yellowMinutes: red, redMinutes: yellow, alertsEnabled, note: `red (${red} min) was set above yellow (${yellow} min): red is used at ${yellow} and yellow at ${red}` }
  }

  return red === yellow
    ? { yellowMinutes: yellow, redMinutes: red, alertsEnabled, note: `red and yellow are both ${red} min: a row goes from ok straight to red` }
    : { yellowMinutes: yellow, redMinutes: red, alertsEnabled }
}

/** POST /api/v1/mod/foreman/settings in the demo: the game's checks (name, type, integer, min, max), all or nothing. */
export function mockPostSettings(body: string): Response {
  const headers = { "x-coi-mock": "1", "cache-control": "no-store" }
  const refuse = (message: string) => Response.json({ error: "invalidRequest", message }, { status: 400, headers })
  let values: unknown
  try {
    values = JSON.parse(body)
  } catch {
    return refuse('The body is not valid JSON. Send a JSON object of setting names and values, e.g. {"redMinutes": 45}.')
  }

  if (typeof values !== "object" || values === null || Array.isArray(values) || Object.keys(values).length === 0) {
    return refuse('Send a JSON object of setting names and values, e.g. {"redMinutes": 45}.')
  }

  const errors: string[] = []
  for (const [name, value] of Object.entries(values)) {
    const setting = mockSettings().find((s) => s.name === name)
    if (!setting) {
      errors.push(`Unknown setting '${name}'. Settings: ${mockSettings().map((s) => s.name).join(", ")}.`)
    } else if (setting.kind === "string") {
      const entry = mockConfig?.[name]
      if (typeof value !== "string") {
        errors.push(`Value for '${name}' must be a string.`)
      } else if (entry?.max_length != null && value.length > entry.max_length) {
        errors.push(`Value for '${name}' exceeds max length of ${entry.max_length}.`)
      } else if (entry?.regex != null && !new RegExp(entry.regex).test(value)) {
        errors.push(`Value for '${name}' does not match required pattern.`)
      }
    } else if (setting.kind === "bool" ? typeof value !== "boolean" : typeof value !== "number" || (setting.kind === "integer" && !Number.isInteger(value))) {
      errors.push(`Value for '${name}' must be ${setting.kind === "bool" ? "a boolean" : setting.kind === "integer" ? "an integer" : "a number"}.`)
    } else if (typeof value === "number" && setting.min != null && value < setting.min) {
      errors.push(`Value ${value} for '${name}' is below minimum ${setting.min}.`)
    } else if (typeof value === "number" && setting.max != null && value > setting.max) {
      errors.push(`Value ${value} for '${name}' is above maximum ${setting.max}.`)
    }
  }

  if (errors.length > 0) {
    return refuse(errors.join(" "))
  }

  for (const [name, value] of Object.entries(values)) {
    const setting = mockSettings().find((s) => s.name === name)!
    if (typeof value === "boolean") {
      setting.boolValue = value
      setting.changed = value !== setting.boolDefault
    } else if (typeof value === "string") {
      setting.textValue = value
      setting.changed = value !== setting.textDefault
    } else {
      setting.numberValue = value as number
      setting.changed = value !== setting.numberDefault
    }
  }

  return Response.json(modSettings(), { headers })
}

/**
 * /api/v1/mod/foreman/vitals. COI_MOCK_CALM=1 shows power, maintenance and fuel with every provider holding, to review the
 * calm state: the two problems are made to keep up.
 */
function vitals(): Vitals {
  const v = demoVitals()
  if (process.env.COI_MOCK_CALM !== "1" || !v.demands) return v
  const calm = (x: VitalsSupply): VitalsSupply => ({
    ...x,
    level: "ok",
    madePerMonth: Math.max(x.madePerMonth, x.usedPerMonth + 1),
    realMinutesLeft: null,
    fix: undefined,
    impactNote: undefined,
  })
  const demands = v.demands?.map((d) => ({
    ...d,
    made: d.made == null ? undefined : Math.max(d.made, d.used),
    stock: d.stock && { ...d.stock, level: "ok" as const, realMinutesLeft: null },
    providers: d.providers.map((p) => ({ ...p, level: "ok" as const, output: d.made == null ? p.output : Math.max(p.output, d.used), supplies: p.supplies.map(calm) })),
  }))
  const calmRow: Record<string, string> = { POWER: "every provider holds", MAINTENANCE: "the depots keep up", FUEL: "the fuel stations keep up", FOOD: "every food keeps up" }
  const rows = v.rows.map((r): VitalsRow =>
    r.area in calmRow ? { area: r.area, level: "ok", levelNow: "ok", status: r.status, why: calmRow[r.area] } : r,
  )
  return { ...v, rows, demands }
}

/** Mechanical Parts short (maintenance, on the demo cycle), diesel short (power and fuel, watch), tofu short (food), a cold going round. */
function demoVitals(): Vitals {
  // Chosen 2x, the game manages 1.8x (3x for 24 seconds of the demo cycle).
  const speed = demoSpeed().measured
  const maintenanceMonths = DEMO_MAINTENANCE_MONTHS[demoStep()]
  const runOut = (
    measure: string,
    unit: string,
    now: number,
    changePerMonth: number,
    gameMonthsLeft: number | null,
    state: VitalsRunOut["state"],
    text: string,
    maxLevel: VitalsLevel = "critical",
  ): VitalsRunOut => {
    const realMinutesLeft = gameMonthsLeft == null ? null : Math.round((gameMonthsLeft / speed) * 10) / 10
    const raw: VitalsLevel = realMinutesLeft == null ? "ok" : realMinutesLeft < 30 ? "critical" : realMinutesLeft < 60 ? "watch" : "ok"
    const level: VitalsLevel = raw === "critical" && maxLevel === "watch" ? "watch" : raw
    return {
      measure, unit, now, changePerMonth, slopePerMonth: 0, significant: state === "trend", line: unit === "units" ? "empty" : "0",
      gameMonthsLeft, realMinutesLeft, level, maxLevel, state, basedOnMonths: 24, text,
    }
  }
  const food = (
    product: string,
    name: string,
    category: string,
    eaten: number,
    average: number,
    stored: number,
    farm = true,
  ): Vitals["foods"][number] => {
    const short = eaten > average + 0.01
    const monthsLeft = short ? stored / (eaten - average) : null
    const realMinutesLeft = monthsLeft == null ? null : Math.round((monthsLeft / speed) * 10) / 10
    return {
      product,
      name,
      category,
      healthGroup: category !== "FoodCategory_Treats",
      eaten,
      farmAverage: farm ? average : 0,
      yearMade: farm ? 0 : average,
      lastMonthMade: 0,
      average,
      stored,
      onSale: stored > 0,
      peopleDaysPerUnit: 25,
      monthsLeft,
      realMinutesLeft,
      verdict: short
        ? `short ${(eaten - average).toFixed(2)}/month, stock lasts ~${realMinutesLeft!.toFixed(0)} min (${monthsLeft!.toFixed(0)} game months)`
        : "keeps up",
    }
  }
  // One product, two demands: vehicles (35/month) and the diesel generator (3/month at half load).
  const dieselRun = runOut("Diesel stock", "units", 1412, -14, 101, "trend", `Diesel stock: empty in ~${Math.round(101 / speed)} min (101 game months at ${speed}x), made − used -14 a game month`)
  const diesel: VitalsSupply = {
    product: "Product_Diesel", name: "Diesel", level: dieselRun.level, usedBy: "Diesel generator and vehicles",
    madePerMonth: 24, usedPerMonth: 38, stored: 1412, fedStraight: false, realMinutesLeft: dieselRun.realMinutesLeft,
    impact: [],
    cause: "Used faster than it is made",
    fix: {
      action: "finishBuilding", building: "DistillationTowerT2", buildingName: "Distillation (stage II)", count: 1, of: 2,
      entities: [{ id: 822, state: "Placed, not built" }],
    },
    from: [
      { id: "Product_CrudeOil", name: "Crude oil", kind: "product" },
      {
        id: "DistillationTowerT2", name: "Distillation (stage II)", kind: "building",
        entities: [{ id: 821, state: "Working" }, { id: 822, state: "Placed, not built" }],
      },
    ],
  }
  // Maintenance follows the demo cycle (DEMO_MAINTENANCE_MONTHS walks every alert): the depots get fewer Mechanical
  // Parts than they need, so they make less than the base uses and the Maintenance I stock falls with the parts.
  const maintenanceRun = runOut("Maintenance I stock", "units", 4004, -Math.round(4004 / maintenanceMonths), maintenanceMonths, "trend", `Maintenance I stock: empty in ~${Math.round(maintenanceMonths / speed)} min (${maintenanceMonths} game months at ${speed}x)`)
  const partsRun = runOut("Mechanical Parts stock", "units", 208, -Math.round((208 / maintenanceMonths) * 10) / 10, maintenanceMonths, "trend", `Mechanical Parts stock: empty in ~${Math.round(maintenanceMonths / speed)} min (${maintenanceMonths} game months at ${speed}x)`)
  const maintenanceMade = Math.round(329.76 - 4004 / maintenanceMonths)
  const mechanicalParts: VitalsSupply = {
    product: "Product_MechanicalParts", name: "Mechanical Parts", level: partsRun.level, usedBy: "Maintenance depots",
    madePerMonth: Math.round((18 - 208 / maintenanceMonths) * 10) / 10, usedPerMonth: 18, stored: 208, fedStraight: false,
    realMinutesLeft: partsRun.realMinutesLeft,
    impact: ["Maintenance depots slow down", "Maintenance I stock falls faster", "Machines and vehicles break down"],
    cause: "Assembly III starved on Steel",
    fix: {
      action: "feedInput", building: "AssemblyElectrifiedT2", buildingName: "Assembly III", count: 1, of: 1, input: "Product_Steel", inputName: "Steel",
      entities: [{ id: 811, state: "Starved on Steel, 65% of last month" }],
    },
    from: [
      { id: "Product_Steel", name: "Steel", kind: "product", entities: [{ id: 805, state: "Starved on Molten steel, 50% of last month" }] },
      { id: "AssemblyElectrifiedT2", name: "Assembly III", kind: "building", entities: [{ id: 811, state: "Starved on Steel, 65% of last month" }] },
    ],
  }
  const electronics: VitalsSupply = {
    product: "Product_Electronics", name: "Electronics", level: "ok", usedBy: "Maintenance depots",
    madePerMonth: 6, usedPerMonth: 5.5, stored: 221, fedStraight: false, impact: [],
  }
  const foods = [
    food("Product_Corn", "Corn", "FoodCategory_Carbs", 6.3, 4.42, 70),
    food("Product_Potato", "Potato", "FoodCategory_Carbs", 8.82, 9, 60),
    food("Product_Tofu", "Tofu", "FoodCategory_Protein", 7.56, 6.67, 10, false),
    food("Product_Vegetables", "Vegetables", "FoodCategory_Vitamins", 17.64, 28.75, 1540),
  ]
  // The food market's supplies are the food groups, not the foods: people spread over the groups on sale, and within
  // a group over the foods in stock (Settlement.feedPopsFromCategories). A food running out only moves its eaters to
  // the others in its group; a group running out loses its 4% health and sends its people to the other groups.
  const GROUPS: { id: string; name: string; impact: string[]; cause?: string; fix?: VitalsSupplyFix }[] = [
    {
      id: "FoodCategory_Protein", name: "Protein",
      impact: ["No Protein on sale", "−4% health a month", "Its people eat Carbs and Vitamins instead"],
      cause: "Food processor starved on Soybean",
      fix: { action: "feedInput", building: "FoodProcessor", buildingName: "Food processor", count: 1, of: 1, input: "Product_Soybean", inputName: "Soybean", product: "Product_Tofu", productName: "Tofu" },
    },
    {
      id: "FoodCategory_Carbs", name: "Carbs",
      impact: ["No Carbs on sale", "−4% health a month", "Its people eat Protein and Vitamins instead"],
      cause: "Farm (Potato) has no irrigation: crops die in dry weather",
      fix: { action: "restore", building: "FarmT1", buildingName: "Farm (Potato)", count: 1, of: 1, reason: "no irrigation, so build a new Irrigated farm and grow the same crop there", product: "Product_Potato", productName: "Potato" },
    },
    { id: "FoodCategory_Vitamins", name: "Vitamins", impact: ["No Vitamins on sale", "−4% health a month"] },
  ]
  const foodSupplies: VitalsSupply[] = GROUPS.map((g) => {
    const members = foods.filter((x) => x.category === g.id)
    const made = members.reduce((t, x) => t + x.average, 0)
    const eaten = members.reduce((t, x) => t + x.eaten, 0)
    const stored = members.reduce((t, x) => t + x.stored, 0)
    const monthsLeft = eaten > made + 0.01 ? stored / (eaten - made) : null
    const realMinutesLeft = monthsLeft == null ? null : Math.round((monthsLeft / speed) * 10) / 10
    const level: VitalsLevel = realMinutesLeft == null ? "ok" : realMinutesLeft < 30 ? "critical" : realMinutesLeft < 60 ? "watch" : "ok"
    return {
      product: g.id, name: g.name, level, usedBy: members.length === 1 ? `health, ${members[0].name} only` : "health",
      madePerMonth: Math.round(made * 100) / 100, usedPerMonth: Math.round(eaten * 100) / 100, stored, fedStraight: false, realMinutesLeft,
      impact: g.impact, cause: level === "ok" ? undefined : g.cause, fix: level === "ok" ? undefined : g.fix,
      members: members.map((x) => ({ product: x.product, name: x.name, madePerMonth: x.average, usedPerMonth: x.eaten, stored: x.stored })),
    }
  })
  return {
    note: "Rates per game month (1 month = 1 minute at 1x). Each row's run-out is in real minutes at the speed the game runs: watch under thresholds.yellowMinutes, critical under thresholds.redMinutes. Levels: critical = act now, watch = going the wrong way, ok.",
    verdict: "Look at FOOD, FUEL, POWER first.",
    rows: [
      withRunOut(
        { area: "POWER", level: "watch", levelNow: "ok", status: "using 1.6 of 2.2 MW", why: "Diesel for the diesel generator empties in ~56 min: without it, 1.4 MW for 1.6 MW of demand" },
        dieselRun,
      ),
      withRunOut(
        { area: "MAINTENANCE", level: "ok", levelNow: "ok", status: `Maintenance I 4004/4200, needs 329.76/month, makes ${maintenanceMade}`, why: "Maintenance I falling: the depots get less Mechanical parts than they need" },
        maintenanceRun,
      ),
      withRunOut(
        { area: "FUEL", level: "watch", levelNow: "ok", status: "vehicles burn 35/month of diesel, 21/month is left for them", why: "Diesel 1412, empty in ~56 min: the diesel generator takes 3/month of the 24 made" },
        dieselRun,
      ),
      { area: "WORKERS", level: "watch", levelNow: "ok", status: "1112 of 1112 assigned, 113 free", why: "enough spare for new buildings", runOut: runOut("spare workers", "people", 113, -2, 56.5, "trend", "spare workers: at 0 spare in ~31 min (56.5 game months at 1.8x), falling 2 people a game month", "watch") },
      { area: "FOOD", level: "critical", levelNow: "watch", status: "16 months of food; 3 of 3 health food groups on sale (Carbs, Protein, Vitamins)", why: "Tofu made 6.67/month on average, eaten 7.56/month: 10 stored lasts ~11 months (the only Protein food that is made: -4% health on the days it is out)", runOut: runOut("food", "months", 16, 0, 16, "estimate", "food: empty in ~9 min (16 game months at 1.8x), the game's own estimate") },
      { area: "HEALTH", level: "watch", levelNow: "watch", status: "19.24% last month; pollution costs 10.37% (water 5.83, air 3.76, vehicles 0.78); DISEASE Cold, 8 months left", why: "above 0%, so people keep moving in and health adds Unity", runOut: runOut("health", "%", 19.24, 0.4, null, "holds", "health: not heading for 0% at this rate") },
      { area: "UNITY", level: "ok", levelNow: "ok", status: "128 of 128, +0 last month", why: "at the cap: 5.19/month of income is lost; spend it (edicts, boosts) or raise the cap" },
      { area: "HOUSING", level: "watch", levelNow: "ok", status: "1260 people, housing 1260, 0 free", why: "full: the population cannot grow until you add housing", runOut: runOut("free housing", "people", 0, 0, 0, "now", "free housing: at 0 free now (no more than watch for this one)", "watch") },
      { area: "NEEDS", level: "ok", levelNow: "ok", status: "Electricity 100%, Water 100%", why: "all met last month" },
      { area: "WASTE", level: "ok", levelNow: "ok", status: "0.45 of 252 allowed in the settlement", why: "collected" },
    ],
    // Turbines run first; the diesel generator (lower priority in the game) covers the rest, so losing it leaves
    // 1.4 MW for 1.6 MW of demand.
    demands: [
      {
        area: "POWER", unit: "kW", used: 1600, available: 2200,
        providers: [
          {
            building: "DieselGenerator", name: "Diesel generator", count: 2, working: 1, output: 400, max: 800, level: "watch",
            // One paused by the player: the buildings themselves get a card, as a supply in trouble does.
            cause: "Diesel generator (1 of 2) paused",
            impact: ["Less power to spare", "A peak in demand can leave machines short"],
            fix: { action: "unpause", building: "DieselGenerator", buildingName: "Diesel generator", count: 1, of: 2, entities: [{ id: 824, state: "Paused" }] },
            entities: [{ id: 824, state: "Paused" }, { id: 825, state: "Working, 0.4 MW" }],
            supplies: [{ ...diesel, impact: ["Diesel generator stops", "Power 0.2 MW short", "Machines slow down"], impactNote: "Trucks and excavators run on it too: see Fuel" }],
          },
          {
            // Steam is not stored: it lasts as long as the Coal its boilers burn, so the Coal run-out shows on the steam.
            building: "PowerGeneratorT1", name: "Power generator", count: 1, working: 1, output: 1000, max: 1000, level: "watch",
            supplies: [{
              product: "Product_SteamHi", name: "Steam (high)", level: "watch", usedBy: "turbines", madePerMonth: 480, usedPerMonth: 480, stored: 24,
              fedStraight: true, realMinutesLeft: 44, impact: ["Power generator stops", "Power 1 MW short", "Machines slow down"],
              cause: "Coal for 2 Boilers: used faster than it is made, empty in ~44 min",
              fix: { action: "addBuildings", building: "ExcavatorT1", buildingName: "Excavator", count: 1, of: 2, product: "Product_Coal", productName: "Coal" },
              from: [
                { id: "Product_Coal", name: "Coal", kind: "product" },
                { id: "BoilerCoal", name: "Boiler", kind: "building" },
              ],
            }],
          },
          { building: "SolarPanel", name: "Solar panel", count: 4, working: 4, output: 200, max: 400, level: "ok", note: "daytime only", supplies: [] },
        ],
      },
      {
        area: "MAINTENANCE", unit: "perMonth", used: 329.76, available: 400, made: maintenanceMade,
        stock: { product: "Product_MaintenanceT1", name: "Maintenance I", now: 4004, capacity: 4200, level: maintenanceRun.level, realMinutesLeft: maintenanceRun.realMinutesLeft },
        providers: [
          {
            building: "MaintenanceDepotT1", name: "Maintenance depot", count: 2, working: 2, output: maintenanceMade, max: 400, level: partsRun.level,
            entities: [{ id: 826, state: "Working, short of Mechanical Parts" }, { id: 827, state: "Working, short of Mechanical Parts" }],
            supplies: [mechanicalParts, electronics],
          },
        ],
      },
      // Maintenance II stock is full, so its depot waits for room: makes 0, but that is not short.
      {
        area: "MAINTENANCE", unit: "perMonth", used: 100, available: 220, made: 0, waiting: true,
        stock: { product: "Product_MaintenanceT2", name: "Maintenance II", now: 1300, capacity: 1300, level: "ok", realMinutesLeft: null },
        providers: [
          {
            building: "MaintenanceDepotT2", name: "Maintenance depot II", count: 1, working: 1, output: 0, max: 220, level: "ok", note: "idle: Maintenance II stock full",
            supplies: [],
          },
        ],
      },
      // The settlement eats from its food market; the foods are its supplies, the farms and processors their chain.
      {
        area: "FOOD", unit: "perMonth", used: 40.32, available: 0, made: Math.round(foods.reduce((t, x) => t + x.average, 0) * 100) / 100,
        stock: { product: "Product_Potato", name: "Food", now: 3247, text: "16 months of food", level: "ok", realMinutesLeft: null },
        providers: [
          { building: "SettlementFoodModule", name: "Food market", count: 1, working: 1, output: 40.32, max: 0, level: "critical", note: "feeds 1260 people", supplies: foodSupplies },
        ],
      },
      // Vehicles take diesel from any fuel station or storage that offers it; the stations also send their trucks
      // out to refuel excavators.
      {
        area: "FUEL", unit: "perMonth", used: 35, available: 0, made: 21,
        stock: { product: "Product_Diesel", name: "Diesel", now: 1412, capacity: 1800, level: dieselRun.level, realMinutesLeft: dieselRun.realMinutesLeft },
        providers: [
          {
            building: "FuelStation", name: "Fuel station", count: 2, working: 2, output: 35, max: 0, level: dieselRun.level, note: "refuels 12 trucks and 4 excavators",
            supplies: [{ ...diesel, impact: ["Fuel stations run dry", "Trucks and excavators stop", "Nothing is delivered or mined"], impactNote: "The diesel generator runs on it too: see Power" }],
          },
        ],
      },
    ],
    foods,
    health: {
      lastMonth: 19.24,
      thisMonth: 0,
      disease: "Cold",
      diseaseMonthsLeft: 8,
      causes: [
        { category: "HealthPointsCat_WaterPollution", name: "Water pollution", change: -5.83, max: -5.83 },
        { category: "HealthPointsCat_AirPollution", name: "Air pollution", change: -3.76, max: -3.76 },
        { category: "HealthPointsCat_AirPollutionVehicles", name: "Vehicles pollution", change: -0.78, max: -0.78 },
        { category: "HealthPointsCat_Base", name: "Base", change: 10, max: 10 },
        { category: "HealthPointsCat_WaterNeed", name: "Water", change: 10, max: 10 },
        { category: "HealthPointsCat_Food", name: "Food", change: 9.6, max: 12 },
      ],
    },
    unity: unity(),
    thresholds: { yellowMinutes: mockVitalsSettings().yellowMinutes, redMinutes: mockVitalsSettings().redMinutes, healthWatch: 5 },
    settings: mockVitalsSettings(),
    speed: demoSpeed().chosen,
    measuredSpeed: speed,
    speedUsed: speed,
    paused: false,
  }
}

/**
 * /api/v1/mod/foreman/history: a base that grows. Power headroom shrinks until new turbines land, Maintenance I dips
 * below use for a while after an expansion, Unity runs a deficit while an edict is on, health losses rise at the end.
 */
function withForecast(series: HistorySeries, periods: number): HistorySeries {
  const forecast = forecastOf(series.values, periods).map((v) => Math.round(v * 10) / 10)
  return forecast.length > 0 ? { ...series, forecast } : series
}

function vitalsHistory(params: URLSearchParams): History {
  const range = (params.get("range") ?? "months") as HistoryRange
  const max = range === "years" ? 57 : 120 // the demo save is in year 58
  const count = Math.min(max, Math.max(1, Number(params.get("count") ?? max) || max))
  const scale = range === "days" ? 1 / 30 : range === "years" ? 12 : 1
  const forecast = range === "days" ? 0 : Math.min(MAX_FORECAST, Math.max(0, Number(params.get("forecast") ?? 0) || 0))
  const start = max - count
  const at = (f: (t: number) => number) => Array.from({ length: count }, (_, i) => Math.round(Math.max(0, f((start + i + 1) / max)) * 10) / 10)
  const wobble = (t: number, seed: number) => Math.sin(t * 40 + seed) * 0.04 + Math.sin(t * 97 + seed * 3) * 0.02
  const s = (group: HistorySeries["group"], subject: string, key: string, name: string, unit: string, values: number[]): HistorySeries => ({
    id: subject ? `${group}.${subject}.${key}` : `${group}.${key}`,
    group,
    subject,
    name,
    unit,
    values,
  })
  const flow = (v: number) => v * scale
  const step = (t: number) => (t > 0.85 ? 1.35 : t > 0.45 ? 1.15 : 1)
  const series: HistorySeries[] = [
    s("power", "", "generated", "Generated", "kW", at((t) => (2200 + 3200 * t) * (1 + wobble(t, 1)))),
    s("power", "", "consumed", "Used", "kW", at((t) => (2200 + 3200 * t) * (1 + wobble(t, 1)))),
    s("power", "", "capacity", "Capacity", "kW", at((t) => 3000 * step(t) * (1 + t * 0.4))),
    s("maintenance", "Product_Virtual_MaintenanceT1", "produced", "Maintenance I produced", "per month", at((t) => flow(60 + 90 * t - (t > 0.9 && t < 0.96 ? 30 : 0)) * (1 + wobble(t, 2)))),
    s("maintenance", "Product_Virtual_MaintenanceT1", "consumed", "Maintenance I used", "per month", at((t) => flow(55 + 92 * t) * (1 + wobble(t, 5)))),
    s("maintenance", "Product_Virtual_MaintenanceT1", "stock", "Maintenance I stock", "units", at((t) => 400 + 300 * t - (t > 0.9 ? 1800 * (Math.min(t, 0.96) - 0.9) : 0))),
    s("maintenance", "Product_Virtual_MaintenanceT1", "capacity", "Maintenance I capacity", "units", at((t) => 800 * step(t))),
    s("maintenance", "Product_Virtual_MaintenanceT2", "produced", "Maintenance II produced", "per month", at((t) => (t < 0.5 ? 0 : flow(60 * (t - 0.5) + 6)))),
    s("maintenance", "Product_Virtual_MaintenanceT2", "consumed", "Maintenance II used", "per month", at((t) => (t < 0.5 ? 0 : flow(48 * (t - 0.5) + 4)))),
    s("maintenance", "Product_Virtual_MaintenanceT2", "stock", "Maintenance II stock", "units", at((t) => (t < 0.5 ? 0 : 240 * (t - 0.5)))),
    s("maintenance", "Product_Virtual_MaintenanceT2", "capacity", "Maintenance II capacity", "units", at((t) => (t < 0.5 ? 0 : 200))),
    s("unity", "", "generated", "Generated", "per month", at((t) => flow(3 + 5 * t) * (1 + wobble(t, 3)))),
    s("unity", "", "consumed", "Spent", "per month", at((t) => flow(2 + 4 * t + (t > 0.93 ? 3 : 0)))),
    s("health", "", "generated", "Gained", "% per month", at((t) => flow(14 + 4 * t))),
    s("health", "", "consumed", "Lost", "% per month", at((t) => flow(10 + 6 * t + (t > 0.95 ? 6 : 0)))),
    s("people", "", "born", "Born", "per month", at((t) => flow(4 + 3 * t))),
    s("people", "", "lost", "Died or left", "per month", at((t) => flow(2 + 2 * t))),
    s("people", "", "population", "Population", "people", at((t) => 120 + 380 * t)),
    s("people", "", "housing", "Housing", "people", at((t) => 160 + 100 * Math.floor(t * 4.4))),
    s("people", "", "workersNeeded", "Workers needed", "people", at((t) => (100 + 390 * t) * (1 + wobble(t, 4)))),
    s("needs", "PopNeed_Food", "met", "Food met", "%", at((t) => Math.min(100, 98 - (t > 0.9 && t < 0.95 ? 30 : 0) + wobble(t, 6) * 30))),
    s("needs", "PopNeed_Water", "met", "Water met", "%", at(() => 100)),
    s("needs", "PopNeed_HouseholdGoods", "met", "Household goods met", "%", at((t) => (t < 0.3 ? 0 : Math.min(100, 60 + 50 * t)))),
    s("needs", "PopNeed_Healthcare", "met", "Healthcare met", "%", at((t) => (t < 0.5 ? 0 : 85))),
  ]
  return {
    note: "Each series is oldest first and ends with the last full period before 'now'.",
    range,
    now: { year: 58, month: 7, day: 12 },
    // Like the mod: each series' next N periods from its trend (the demo fits only the periods shown).
    series: forecast > 0 ? series.map((x) => withForecast(x, forecast)) : series,
  }
}

const MACHINE_MAKES: Record<string, string> = {
  AirSeparation: "Oxygen",
  LabEquipment1Assembly: "LabEquipment",
  VehicleParts1Assembly: "VehicleParts",
  CpAssemblySteel: "ConstructionParts",
  Cp2Assembly: "ConstructionParts2",
  Cp3Assembly: "ConstructionParts3",
  ElectronicsAssembly: "Electronics",
  MechPartsSteelAssembly: "MechanicalParts",
  SteamGenerationCoal: "SteamHi",
  SteamGenerationHeavyOil: "SteamHi",
  SteamGenerationLightOil: "SteamHi",
  SteelCastingCooled: "Steel",
  CopperCasting: "Copper",
  CopperElectrolysisWithWater: "Copper",
  CrudeOilRefiningT1: "HeavyOil",
  CrudeOilRefiningT2: "Diesel",
  LandWaterPumping: "Water",
  MaintenanceT0Recipe: "Maintenance1",
  AcidMixMixing: "Acid",
  SulfurNeutralization: "WasteWater",
  OilGroundPumping: "CrudeOil",
  SteelSmelting: "MoltenSteel",
  CopperSmeltingT1: "MoltenCopper",
  IronSmeltingT1Coal: "MoltenIron",
  SourWaterStripping: "Sulfur",
  RubberProductionDiesel: "Rubber",
  OceanWasteWaterPumping: "Virtual_PollutedWater",
}

/**
 * The demo machines' buildings in the game data: crew, power, maintenance and build cost, roughly as the game has them
 * (the assemblies' tiers too), so the machine panel has its running costs.
 */
function demoBuildings(): GameBuilding[] {
  const known: Record<string, Partial<GameBuilding>> = {
    AssemblyElectrified: { workers: 6, electricityConsumedKw: 160, maintenancePerMonth: 1.2, tier: 2, nextTier: "AssemblyElectrifiedT2" },
    AssemblyElectrifiedT2: { workers: 8, electricityConsumedKw: 400, maintenancePerMonth: 2.4, tier: 3 },
    CasterCooled: { workers: 4, electricityConsumedKw: 0, maintenancePerMonth: 1.5 },
    AirSeparator: { workers: 4, electricityConsumedKw: 1200, maintenancePerMonth: 3 },
  }
  const ids = [...new Set([...buildings().machines.map((g) => g.building), ...LAYOUT_BUILDINGS.filter((b) => b.kind === "machine").map((b) => b.building)])]
  return ids.map((id) => ({
    id,
    name: buildings().machines.find((g) => g.building === id)?.name ?? LAYOUT_BUILDINGS.find((b) => b.building === id)?.name ?? id,
    kind: "MachineProto",
    workers: 4,
    maintenanceProduct: "Product_Maintenance1",
    maintenancePerMonth: 1,
    electricityConsumedKw: 100,
    computingConsumed: 0,
    buildCosts: [
      { product: "Product_ConstructionParts", quantity: 40 },
      { product: "Product_Iron", quantity: 20 },
    ],
    ...known[id],
  }))
}

/** What the demo machines' recipes take in, for the machine panel's Uses. */
const MACHINE_USES: Record<string, string[]> = {
  LabEquipment1Assembly: ["MechanicalParts", "Electronics"],
  VehicleParts1Assembly: ["MechanicalParts", "Steel"],
  CpAssemblySteel: ["Steel"],
  Cp2Assembly: ["ConstructionParts", "Electronics"],
  Cp3Assembly: ["ConstructionParts2", "Steel"],
  ElectronicsAssembly: ["Copper", "Rubber"],
  MechPartsSteelAssembly: ["Steel"],
  SteelCastingCooled: ["MoltenSteel", "Water"],
  CopperCasting: ["MoltenCopper"],
  RubberProductionDiesel: ["Diesel"],
  CrudeOilRefiningT1: ["CrudeOil"],
  CrudeOilRefiningT2: ["CrudeOil"],
  SteelSmelting: ["MoltenIron", "Oxygen"],
}

/** /api/v1/mod/foreman/recipes: the foods, crops and tofu recipe the Food page reads, and the demo machines' products. */
function gameData(): GameData {
  const food = (product: string, category: string, per100PopsPerMonth: number, unityProvided: number) =>
    ({ product, category, categoryHasHealthBenefit: category !== "FoodCategory_Treats", per100PopsPerMonth, unityProvided })
  const crop = (farm: string, name: string, product: string, yieldPerHarvest: number, months: number, waterPerDay: number, fertilityPerDayPct: number) =>
    ({ farm, crop: `Crop_${name}`, product, yieldPerHarvest, daysToGrow: months * 30, yieldPerMonth: yieldPerHarvest / months, waterPerDay, fertilityPerDayPct })
  return {
    version: "mock",
    buildings: demoBuildings(),
    recipes: [
      {
        key: "FoodProcessor:TofuProduction",
        recipeId: "TofuProduction",
        building: "FoodProcessor",
        inputs: [{ product: "Product_Soybean", quantity: 6 }, { product: "Product_Water", quantity: 4 }],
        outputs: [{ product: "Product_Tofu", quantity: 8 }, { product: "Product_AnimalFeed", quantity: 3 }],
      },
      // The demo machines' main products, for the Machines page's Makes column.
      ...Object.entries(MACHINE_MAKES).map(([recipeId, product]) => ({
        key: `Machine:${recipeId}`,
        recipeId,
        building: "Machine",
        durationSec: 20,
        inputs: (MACHINE_USES[recipeId] ?? []).map((p) => ({ product: `Product_${p}`, quantity: 4 })),
        outputs: [{ product: `Product_${product}`, quantity: 4 }],
      })),
    ],
    farming: {
      farmCrops: [
        crop("FarmT1", "Potato", "Product_Potato", 58, 3, 1.2, 0.35),
        crop("FarmT1", "Corn", "Product_Corn", 66, 4, 1.33, 0.4),
        crop("FarmT1", "Vegetables", "Product_Vegetables", 60, 4, 1.07, 0.35),
        crop("FarmT1", "Soybeans", "Product_Soybean", 22, 4, 1.2, 0.5),
      ],
    },
    settlement: {
      foods: [
        food("Product_Potato", "FoodCategory_Carbs", 4.2, 0.15),
        food("Product_Corn", "FoodCategory_Carbs", 3, 0.15),
        food("Product_Bread", "FoodCategory_Carbs", 2, 0.3),
        food("Product_Tofu", "FoodCategory_Protein", 1.8, 0.3),
        food("Product_Vegetables", "FoodCategory_Vitamins", 4.2, 0.2),
        food("Product_Snack", "FoodCategory_Treats", 2.6, 0.25),
      ],
    },
  }
}

/** /api/v1/mod/foreman/recipes/state: an early save with the four field crops and the tofu plant. */
function gameState(): GameState {
  return {
    version: "mock",
    unlockedBuildings: ["FarmT1", "FoodProcessor"],
    unlockedRecipes: ["FoodProcessor:TofuProduction"],
    unlockedCrops: ["Crop_Potato", "Crop_Corn", "Crop_Vegetables", "Crop_Soybeans"],
    multipliers: { farmYieldPct: 100, foodConsumptionPct: 100 },
  }
}

// Response shapes of the game's web API (Mafi.Core.WebApi) and the Foreman mod routes.
// Game routes: /api/v1/game-info, /products, /products/stats, /products/history, /products/sources, /icons/{id}.
// Foreman: /api/v1/mod/foreman/buildings, /network, /ships, /maintenance, /unity, /alerts, /farms, /world.

export type GameInfo = {
  date: string // "Y-M-D", 1 game month = 30 days = 1 minute at normal speed
  tick: number
  isPaused: boolean
  speed: number
  gameId: string
  sessionId: string
}

export type CatalogProduct = { id: string; name: string; kind: string; isUnlocked: boolean }
export type ProductCatalog = { date: string; tick: number; products: CatalogProduct[] }

/** A flow is [thisMonth, lastMonth, thisYear, lastYear, lifetime] period totals; a level is one number. */
export type Flow = [number, number, number, number, number]
export const PERIODS = ["thisMonth", "lastMonth", "thisYear", "lastYear", "lifetime"] as const
export type Period = (typeof PERIODS)[number]

export type ProductStats = {
  date: string
  tick: number
  products: Record<string, { stored?: number; storageCapacity?: number; quantity?: number } & Record<string, number | Flow | undefined>>
}

export type ProductHistory = {
  date: string
  tick: number
  resolution: "day" | "month" | "year" | "quarterCentury"
  start: string
  /** Each series: finished periods oldest first, then the period in progress. */
  products: Record<string, Record<string, (number | null)[]>>
}

export type SourceRow = { type: string; quantity: number; recipe?: string; machine?: string; entity?: string }
export type SourcesSide = { total: number; rows: SourceRow[] }
export type ProductSources = {
  date: string
  period: Period
  products: Record<string, { produced: SourcesSide; consumed: SourcesSide }>
  names: Record<string, string>
}

/**
 * A machine's time in a period: the four states are % of the time not paused (as the game's bar, since 0.8.9 a paused
 * tick counts in none), `paused` is % of the whole period (100: paused throughout).
 */
export type Productivity = { working: number; missingInput: number; fullOutput: number; cannotWork: number; paused?: number }

export type MachineGroup = {
  building: string
  name: string
  recipes: string[]
  count: number
  constructed: number
  paused: number
  states: Record<string, number>
  lastMonth?: Productivity
  lastYear?: Productivity
}
export type OtherBuildingGroup = { building: string; name: string; count: number; constructed: number; paused: number }
export type Buildings = { note: string; machines: MachineGroup[]; others: OtherBuildingGroup[] }

/** built: false when every way to it passes a belt or pipe placed but not built yet (nothing moves). */
export type LinkEnd = { id: number; port: string; type: string; built?: boolean }
export type NodePort = { name: string; type: "input" | "output" | "any"; to: LinkEnd[]; from: LinkEnd[] }
export type NetworkNode = {
  id: number
  building: string
  name: string
  /** False while the building is placed but not built. */
  built?: boolean
  title?: string
  kind: "machine" | "storage" | "other"
  recipes?: string[]
  product?: string
  quantity?: number
  capacity?: number
  ports: NodePort[]
}
export type BalancerPort = { name: string; side: "in" | "out"; priority: boolean; ends: LinkEnd[] }
export type Balancer = {
  id: number
  name: string
  title?: string
  paused: boolean
  evenInputs: boolean
  evenOutputs: boolean
  ports: BalancerPort[]
}
export type Network = { nodes: NetworkNode[]; balancers: Balancer[] }

// Foreman /api/v1/mod/foreman/ships: cargo ships, cargo depots and world map mines / oil rigs.
// Times are in game months (1 month = 1 minute at 1x), rates per month.
export type ShipCargo = { product?: string; quantity: number; capacity: number }
export type ShipFuel = { product?: string; quantity: number; capacity: number; perJourney?: number }
export type CargoShip = {
  id: number
  name: string
  title?: string
  depotId?: number
  job: "worldCargo" | "contract" | "none"
  contract?: string
  status?: string
  paused: boolean
  atWorld: boolean
  docked: boolean
  worldMonthsLeft?: number
  roundTripMonths?: number
  fuelSaver: boolean
  fuel: ShipFuel
  cargo: ShipCargo[]
}
export type CargoDepot = {
  id: number
  name: string
  title?: string
  constructed: boolean
  shipId?: number
  contract?: string
  slots: number
  modules: number
  fuel: ShipFuel
}
export type WorldMine = {
  id: number
  name: string
  title?: string
  product: string
  repaired: boolean
  paused: boolean
  state: string
  level: number
  productionStep: number
  maxProductionSteps: number
  perMonth: number
  penaltyPercent: number
  stock: number
  stockCapacity: number
  reserveLeft?: number
  unityPerMonth?: number
}
export type Ships = { note: string; ships: CargoShip[]; depots: CargoDepot[]; mines: WorldMine[] }

// Foreman /api/v1/mod/foreman/maintenance, /unity, /alerts, /farms, /world. Rates per game month (= 1 minute at 1x).
export type MaintenanceConsumer = { building: string; name: string; count: number; demandPerMonth: number }
export type MaintenanceKind = {
  product: string
  name: string
  stored: number
  capacity: number
  neededPerMonth: number
  neededMaxPerMonth: number
  changeLastMonth: number
  producedLastMonth: number
  consumedLastMonth: number
  consumers: MaintenanceConsumer[]
}
export type MaintenanceDepotInfo = {
  id: number
  building: string
  name: string
  title?: string
  paused: boolean
  boosted: boolean
  state: string
  perMonthNow: number
}
export type Maintenance = { note: string; kinds: MaintenanceKind[]; depots: MaintenanceDepotInfo[] }

export type UnityCategory = { category: string; name: string; lastMonth: number }
export type Unity = {
  available: boolean
  stored: number
  cap: number
  changeLastMonth: number
  possibleChangeLastMonth: number
  generated: UnityCategory[]
  consumed: UnityCategory[]
}

export type Alert = {
  kind: string
  message: string
  style: "Critical" | "Warning" | "Success"
  suppressed: boolean
  about?: string
  entityId?: number
  building?: string
}
export type Alerts = { alerts: Alert[] }

export type ProductAmount = { product: string; quantity: number; capacity?: number }
export type FarmCrop = {
  crop: string
  name: string
  /** Missing for green manure, which grows no product. */
  product?: string
  started: boolean
  growth: number
  monthsToHarvest: number
  monthsToGrow: number
  harvestEstimate: number
  missingWater: boolean
  daysMissingWater: number
  willDrySoon: boolean
}
export type Farm = {
  id: number
  building: string
  name: string
  title?: string
  constructed: boolean
  paused: boolean
  state: string
  crop?: FarmCrop
  irrigating: boolean
  soilWater: number
  soilWaterCapacity: number
  waterNeedPerMonth: number
  fertility: number
  fertilityTarget: number
  fertilityNeededPerDay: number
  /** Water in the irrigation tank; missing when the game runs an older Foreman that does not send it. */
  irrigationWater?: number
  irrigationWaterCapacity?: number
  /** Fertilizer in the farm's own tank; missing when the game runs an older Foreman that does not send it. */
  fertilizer?: number
  fertilizerCapacity?: number
  rotation: (string | null)[]
  rotationIndex: number
  rotationMonths: number
  yieldPerYear: ProductAmount[]
  waiting: ProductAmount[]
}
export type Farms = { note: string; farms: Farm[] }

export type MainShip = {
  id: number
  title?: string
  status?: string
  locationId?: number
  /** Where the game's map draws the ship, also while it sails. */
  x?: number
  y?: number
  atHome: boolean
  atWorld: boolean
  docked: boolean
  inBattle: boolean
  exploring: boolean
  explorationProgress?: number
  hp: number
  maxHp: number
  minOperableHp: number
  fuel: number
  fuelCapacity: number
  fuelProduct?: string
  crewRequired: number
  hasCrew: boolean
  battleScore: number
  weapons: { part: string; name: string; damage: number; range: number; avgDamagePer10Rounds: number }[]
  parts: string[]
  cargo: ProductAmount[]
}
export type WorldSite = {
  id?: number
  kind: "mine" | "cargoShipWreck" | "settlement" | "other"
  name: string
  title?: string
  product?: string
  repaired?: boolean
  beingRepaired?: boolean
  repairProgress?: number
  repairCost?: ProductAmount[]
  level?: number
  perMonth?: number
  unityPerMonth?: number
}
export type WorldLocation = {
  id: number
  name?: string
  state: "Hidden" | "NotExplored" | "Explored"
  /** Where the game's world map draws it (x right, y up); left out while hidden. */
  x?: number
  y?: number
  site?: WorldSite
  enemy?: { known: boolean; battleScore?: number; hp?: number; ships?: number }
  hasLoot?: boolean
  roundTrip?: { distance: number; months: number; fuel: number }
}
export type World = {
  note: string
  homeId?: number
  /** The world map's size in its own units. */
  mapWidth?: number
  mapHeight?: number
  /** Routes between revealed locations. */
  routes?: { from: number; to: number }[]
  ship?: MainShip
  locations: WorldLocation[]
}

/** /api/v1/mod/foreman/wells: underground reserves under the well pumps (groundwater, crude oil) and the rain that refills them. */
export type WellPump = {
  id: number
  building: string
  name: string
  title?: string
  constructed: boolean
  paused: boolean
  /** Output per month at full speed. */
  maxPerMonth: number
  /** % of the time not paused. */
  workingLastMonth?: number
  /** Draw a month while it runs. */
  drawPerMonth?: number
  /** Time paused last month, % of the month. */
  pausedLastMonth?: number
}
export type WellReserve = {
  product: string
  name?: string
  quantity: number
  capacity: number
  percentFull: number
  emergency?: number
  /** Groundwater refills from rain; crude oil never does. */
  refillsFromRain: boolean
  refillPerMonthNow?: number
  refillThisYear?: number
  drawPerMonth: number
  pumps: WellPump[]
}
export type Wells = {
  weather?: { current: string; next: string; rainIntensity: number; rainThisYear: number }
  /** Pump speed (%) when a groundwater reserve is empty; 0 means the pumps stop. */
  depletedPumpSpeed?: number
  reserves: WellReserve[]
}

/** /api/v1/mod/foreman/population: workers, housing and jobs, and per settlement its food and needs. */
export type WorkersByBuilding = { building: string; name: string; count: number; needed: number; assigned: number }
export type HousingModule = { id: number; building: string; name: string; population: number; capacity: number }
export type SettlementFood = {
  product: string
  name: string
  category: string
  /** Eaten per game month (= per minute). */
  perMonth: number
  /** Stock in the settlement's food markets. */
  stored: number
  capacity: number
  satisfied: boolean
}
export type SettlementNeed = { need: string; name: string; metLastMonth: number }
export type Settlement = {
  /** Smallest housing module id, so the settlement can be told apart. */
  id: number
  population: number
  housingCapacity: number
  freeHousing: number
  starving: boolean
  starvedLastMonth: number
  monthsOfFood: number
  /** Waste lying in the settlement against what its housing tolerates; over the limit costs health. */
  landfill?: number
  landfillLimit?: number
  wastePenalty?: number
  housing: HousingModule[]
  foods: SettlementFood[]
  needs: SettlementNeed[]
}
export type HealthCause = { category: string; name: string; change: number; max: number }
export type Health = { lastMonth: number; thisMonth: number; disease?: string; diseaseMonthsLeft?: number; causes: HealthCause[] }
export type Population = {
  population: number
  homeless: number
  housingCapacity: number
  freeHousing: number
  populationChangeLastMonth: number
  starvedLastMonth: number
  starving: boolean
  monthsOfFood: number
  freeWorkers?: number
  /** Free workers, or negative when buildings are missing workers. */
  freeWorkersOrMissing?: number
  workersWithheld?: number
  workersNeeded?: number
  workersAssigned?: number
  workersByBuilding?: WorkersByBuilding[]
  health?: Health
  settlements?: Settlement[]
}

/** One machine from /api/v1/mod/foreman/buildings?detail=true. */
export type MachineDetail = {
  id: number
  building: string
  name: string
  recipes: string[]
  constructed: boolean
  paused: boolean
  state: string
  lastMonth?: Productivity
  lastYear?: Productivity
  /** Each of the last full months (up to 12), oldest first. */
  months?: Productivity[]
  /** Each of the last full years (up to 12), oldest first. */
  years?: Productivity[]
}
export type BuildingsDetail = Buildings & { detail?: MachineDetail[] }

/** /api/v1/mod/foreman/layout: tiles, x grows east, y grows north, z is height. Footprints are inclusive tile bounds. */
export type LayoutKind = "machine" | "storage" | "balancer" | "lift" | "other"
export type LayoutBuilding = {
  id: number
  building: string
  name: string
  kind: LayoutKind
  title?: string
  constructed: boolean
  x: number
  y: number
  z: number
  rotation: number
  reflected?: boolean
  minX: number
  minY: number
  maxX: number
  maxY: number
  recipes?: string[]
}
export type LayoutTransport = {
  id: number
  building: string
  name: string
  constructed: boolean
  length: number
  /** Pivot tiles [x, y, z] in flow order. */
  pivots: [number, number, number][]
}
export type Layout = { buildings: LayoutBuilding[]; transports: LayoutTransport[] }

/** /api/v1/mod/foreman/power: electricity grid, recent per-step samples, power plants (shafts) and steam boilers. Power in kW. */
export type PowerGrid = {
  capacityKw: number
  maxCapacityKw: number
  demandKw: number
  consumedKw: number
  generatedKw: number
  wastedKw: number
  surplusDemandKw: number
  generators: number
  consumers: number
  /** Averages of the daily readings over the last month. */
  lastMonth?: { generatedKw: number; consumedKw: number; capacityKw: number }
}
/** One game second (10 sim steps): averages, the lowest capacity, the highest demand and steps short of power. */
export type PowerSecond = {
  capacityKw: number
  capacityMinKw: number
  demandKw: number
  demandMaxKw: number
  consumedKw: number
  shortTicks: number
}
export type PowerRecent = {
  seconds: number
  ticksPerSecond: number
  ticks: number
  shortTicks: number
  shortPct: number
  /** Runs of consecutive seconds with a short step. */
  shortSpells: number
  longestSpellSeconds: number
  /** Game seconds since the last second with a short step (0 = the newest); absent when none was short. */
  lastShortSecondsAgo?: number | null
  missingMaxKw: number
  missingAvgKw: number
  capacityMinKw: number
  capacityAvgKw: number
  demandMaxKw: number
  demandAvgKw: number
  consumedAvgKw: number
  /** Lowest capacity − demand in any step; negative means demand was above what could be made. */
  marginMinKw: number
  series?: PowerSecond[]
}
export type PowerProducer = { building: string; name: string; count: number; producedKw: number; wastedKw: number; capacityKw: number; lastMonthKw: number }
export type PowerConsumer = { building: string; name: string; count: number; consumedKw: number; demandKw: number; maxKw: number; lastMonthKw: number }
type PowerBuilding = { id: number; building: string; name: string; title?: string; constructed: boolean }
export type Turbine = PowerBuilding & {
  paused: boolean
  state: string
  autoBalance: boolean
  offByAutoBalance: boolean
  /** 0–100: a turbine adds output gradually after it starts. */
  spinUpPct?: number
  powerKw: number
  maxPowerKw: number
  efficiencyPct: number
  input: string
  lastMonth?: Productivity
  recent?: {
    seconds: number
    runningPct: number
    autoBalanceOffPct: number
    starts: number
    powerAvgKw: number
    spinUpAvgPct?: number
    chargeMinPct?: number
    chargeMaxPct?: number
  }
}
export type PowerGenerator = PowerBuilding & {
  paused: boolean
  state: string
  usedMechKw: number
  mechInputKw: number
  generatedKw: number
  maxKw: number
  priority: number
  surplusGenerator: boolean
}
export type Shaft = {
  /** Smallest id of a building on the shaft. */
  id: number
  connected: boolean
  /** Shaft charge: auto-balance stops turbines at 80% and starts them at 35%; generators cut output below 25%. */
  chargePct: number
  inputScalePct: number
  outputScalePct: number
  utilizationPct: number
  inputAllowed: boolean
  outputAllowed: boolean
  storedKw: number
  storeCapacityKw: number
  buildings: number
  turbinesKw: number
  turbinesMaxKw: number
  generatorsMechKw: number
  generatorsMaxKw: number
  generatedKw: number
  turbines: Turbine[]
  generators: PowerGenerator[]
  flywheels: PowerBuilding[]
}
export type SteamBoiler = PowerBuilding & { recipes: string[]; paused: boolean; state: string; lastMonth?: Productivity }
export type Power = {
  spinUpKnown: boolean
  grid?: PowerGrid
  recent?: PowerRecent
  producers: PowerProducer[]
  consumers: PowerConsumer[]
  shafts: Shaft[]
  boilers: SteamBoiler[]
}

/** /api/v1/mod/foreman/research: research progress, queue, labs and every node. Steps are the game's research units. */
export type ResearchNode = {
  id: string
  name: string
  state: "NotResearched" | "InProgress" | "Researched"
  stepsDone: number
  cost: number
  progressPct: number
  timesResearched: number
  maxResearchCount: number
  parents: string[]
  lab?: string
  labTier?: number
  canBeEnqueued: boolean
  /** 0-based place in the queue. */
  inQueue?: number
  lockedByCondition: boolean
}
export type ResearchLabTime = { working: number; missingInput: number; idle: number; cannotWork: number; paused?: number }
export type ResearchLab = {
  id: number
  building: string
  name: string
  title?: string
  tier: number
  constructed: boolean
  paused: boolean
  state: string
  researching?: string
  /** Steps per game month (one minute at normal speed) while working. */
  stepsPerMonth: number
  efficiencyPct: number
  lastMonth?: ResearchLabTime
}
export type Research = {
  available: boolean
  hasActiveLab: boolean
  researchedCount: number
  nodeCount: number
  stepsPerMonthAtFullSpeed: number
  stepsPerMonthLastMonth: number
  current?: ResearchNode
  queue: ResearchNode[]
  labs: ResearchLab[]
  nodes?: ResearchNode[]
}

/** /api/v1/mod/foreman/terrain: the map summed over square cells. Heights in tiles, sea surface at 0. */
export type TerrainMaterial = {
  index: number
  id: string
  name: string
  product?: string
  productName?: string
  /** Product units a mine gets from one tile³. */
  perTileCubed: number
}
export type TerrainCell = {
  cx: number
  cy: number
  x0: number
  y0: number
  x1: number
  y1: number
  land: number
  sea: number
  offLimits: number
  heightMin?: number
  heightAvg?: number
  heightMax?: number
  seaDepthAvg?: number
  seaDepthMax?: number
  /** Material index → tiles whose top layer it is. */
  top?: Record<string, number>
  /** Material index → product units within the depth. */
  quantity?: Record<string, number>
}
export type MineTowerArea = { id: number; name: string; title?: string; x: number; y: number; minX: number; minY: number; maxX: number; maxY: number }
export type Terrain = {
  available: boolean
  width: number
  height: number
  cell: number
  depth: number
  materials: TerrainMaterial[]
  cells: TerrainCell[]
  mineTowers: MineTowerArea[]
}

/** /api/v1/mod/foreman/vitals: the death-spiral check, computed in the mod (same rows every read; levels from now and from the run-out in real minutes). */
export type VitalsLevel = "ok" | "watch" | "critical"

/** How a run-out was worked out (see VitalsRunOut.cs). */
export type VitalsRunOutState =
  | "trend"
  | "average"
  | "checking"
  | "shift"
  | "tooRecent"
  | "batches"
  | "holds"
  | "now"
  | "estimate"
  | "gap"
  | "chain"

/** When a row reaches its line at its trend: game months, and real minutes at the speed the game runs. */
export type VitalsRunOut = {
  measure: string
  unit: string
  now: number
  changePerMonth: number
  slopePerMonth: number
  significant: boolean
  line: string
  gameMonthsLeft?: number | null
  realMinutesLeft?: number | null
  level: VitalsLevel
  maxLevel: VitalsLevel
  state: VitalsRunOutState
  basedOnMonths: number
  changedMonthsAgo?: number | null
  text: string
}

export type VitalsRow = {
  area: string
  /** The worse of levelNow and the run-out's level. */
  level: VitalsLevel
  /** What is happening now, without the run-out. */
  levelNow: VitalsLevel
  status: string
  why: string
  runOut?: VitalsRunOut
}

export type VitalsFood = {
  product: string
  name: string
  category: string
  healthGroup: boolean
  /** Eaten per game month now. */
  eaten: number
  /** Crops: the farms' yearly estimate over their rotation, per month (0 for foods no farm grows). A note only: `average` is what counts. */
  farmAverage: number
  yearMade: number
  lastMonthMade: number
  /** What was actually made per month, averaged over the last 24 game months; 0 when all its makers are stopped. */
  average: number
  stored: number
  onSale: boolean
  peopleDaysPerUnit: number
  /** Game months the stock lasts at the shortfall. */
  monthsLeft?: number | null
  /** The same in real minutes at the speed the game runs. */
  realMinutesLeft?: number | null
  verdict: string
}

/**
 * What would fix a supply that runs short, worked out from the machines that make it:
 * feedInput (they are starved on `input`), unpause, restore (no power, workers or maintenance: `reason`),
 * addBuildings (they work flat out: `count` more close the gap), build (nothing makes it), finishBuilding (`count`
 * makers placed but not built, `of` with the built ones; `reason` says how many more to build when they do not close the gap).
 */
/** One building a card counts: its entity id (for Show on map) and its own state ("Starved on Steel", "Paused"). */
export type VitalsEntity = { id: number; state: string }

export type VitalsSupplyFix = {
  /** addStorage / raiseKeepFull / storageFull: made but stuck in its maker while it runs short where it is needed. */
  action: "feedInput" | "unpause" | "restore" | "addBuildings" | "build" | "finishBuilding" | "addStorage" | "raiseKeepFull" | "storageFull"
  building: string
  buildingName: string
  /** The machines it is about: starved, paused or stopped ones, or how many to add. */
  count: number
  /** All the machines making it. */
  of?: number
  input?: string
  inputName?: string
  reason?: string
  /** For the storage fixes: the storage (entity id and name) it is about. */
  storage?: number
  storageName?: string
  /** For raiseKeepFull: its keep-full slider now, in percent (trucks bring it up to this). */
  keepFullPercent?: number
  /** For the storage fixes: the buildings that need it ("Diesel generators"); missing for vehicles. */
  consumerName?: string
  /** For a group supply: the member to make more of ("Make more Tofu: ..."). */
  product?: string
  productName?: string
  /** The buildings it is about (the `count` of them), for Show on map. */
  entities?: VitalsEntity[]
}

/** One product a provider runs on (diesel for a generator, Mechanical Parts for a depot), per game month (= per minute at 1x). */
export type VitalsSupply = {
  product: string
  name: string
  level: VitalsLevel
  /** What uses it: "Maintenance depot", "Trucks and excavators", "Boilers". */
  usedBy: string
  madePerMonth: number
  usedPerMonth: number
  stored: number
  /** No stock: fed straight from its maker by pipe or belt. */
  fedStraight: boolean
  realMinutesLeft?: number | null
  /** Its run-out in words, and why its level is held, if it is. */
  runOutText?: string
  /** What stops, in order, if it runs out: ["Maintenance depot stops", "Maintenance I runs out", "Buildings break down"]. */
  impact: string[]
  /** Why it is not worse: "power still met by the other boilers". */
  impactNote?: string
  /** Why it is in trouble now ("Farm (Potato) out of water"): shown first, next to its level. */
  cause?: string
  fix?: VitalsSupplyFix
  /** Where it comes from, source first: [Crude oil, Distillation (stage II)] for diesel. */
  from?: VitalsChainStep[]
  /**
   * Set when the supply is a group of products that stand in for each other (a food group): its products. People
   * spread over the ones in stock, so one running out only matters when the whole group does.
   */
  members?: VitalsSupplyMember[]
}

/** One product in a group supply: Potato in Carbs. */
export type VitalsSupplyMember = {
  product: string
  name: string
  madePerMonth: number
  usedPerMonth: number
  stored: number
}

/** One step up a supply's chain: a product (opens its flyout) or a building. */
export type VitalsChainStep = {
  id: string
  name: string
  kind: "product" | "building"
  /** Its buildings (a product: the ones making it), for Show on map. */
  entities?: VitalsEntity[]
}

/** One kind of building that meets a demand: Diesel generator ×2, making 0.8 of 0.8 MW, burning diesel. */
export type VitalsProvider = {
  building: string
  name: string
  count: number
  working: number
  /** What it gives now and at most, in the demand's unit (kW for power). */
  output: number
  max: number
  level: VitalsLevel
  /** How it makes it, when that is not plain: "via 2 high-pressure turbines", "daytime only". */
  note?: string
  /** Why the buildings themselves are in trouble: "Diesel generator (3 of 3) paused". */
  cause?: string
  /** What happens while they stay that way, in order. */
  impact?: string[]
  /** The one thing to do about the buildings themselves. */
  fix?: VitalsSupplyFix
  /** What it burns; none for solar. */
  supplies: VitalsSupply[]
  /** Each of its buildings, for Show on map. */
  entities?: VitalsEntity[]
}

/** A vital as demand ← providers ← supplies ← chain. Power first. */
export type VitalsDemand = {
  area: string
  /** kW for power; per game month (= per minute at 1x) for what is made and kept, like maintenance. */
  unit: "kW" | "perMonth"
  /** Used (or needed) now, and what the providers can give together at most. */
  used: number
  available: number
  /** What the providers give now, when that can differ from the use (a stock takes up the gap). */
  made?: number
  /** Every running maker is idle because the stock is full: made is low because nothing is taken away, not short. */
  waiting?: boolean
  /** The stock that takes up the gap: Maintenance I 4004 of 4200, empty in ~44 min. */
  stock?: {
    product: string
    name: string
    now: number
    /** Missing when the stock has no one place with a size (food spread over markets and storages). */
    capacity?: number
    /** How the game puts it, shown instead of a meter when there is no capacity: "16 months of food". */
    text?: string
    level: VitalsLevel
    realMinutesLeft?: number | null
  }
  providers: VitalsProvider[]
}

export type Vitals = {
  note: string
  rows: VitalsRow[]
  verdict: string
  foods: VitalsFood[]
  /** Rows shown as demand ← providers ← supplies; missing from mods that do not send it yet. */
  demands?: VitalsDemand[]
  health?: Health
  unity?: Unity
  /** Run-out within these real minutes: watch (yellow) and critical (red). */
  thresholds: { yellowMinutes: number; redMinutes: number; healthWatch: number }
  /** The player's settings for this save (the mod's config.json); missing from mods before 0.9.3. */
  settings?: VitalsSettings
  /** Chosen speed (1-20; a pause keeps it). */
  speed: number
  /** Measured over the last minute of unpaused play; null until there is one. */
  measuredSpeed?: number | null
  /** The speed the real minutes use: measured, else chosen. */
  speedUsed: number
  paused: boolean
}

/** A date in the game's calendar: year, month 1-12, day 1-30. */
export type GameDay = { year: number; month: number; day: number }

export type HistoryRange = "days" | "months" | "years"

export type HistoryGroup = "power" | "maintenance" | "unity" | "health" | "people" | "needs"

/** One statistic the game records over time, oldest first; the last value is the newest full period. */
export type HistorySeries = {
  id: string
  group: HistoryGroup
  /** The maintenance product or the need id; empty for the rest. */
  subject: string
  name: string
  unit: string
  values: number[]
  /** With `forecast=N`: the next N periods if the trend keeps going; missing when too recent or a single delivery. */
  forecast?: number[]
}

/** /api/v1/mod/foreman/history: the game's own statistics over time. */
export type History = {
  note: string
  range: HistoryRange
  /** Today's date; the newest value is the day, month or year before it. */
  now: GameDay
  series: HistorySeries[]
}

/** /api/v1/mod/foreman/recipes: the game data read from the prototypes. Only the parts the dashboard reads. */
export type GameFood = {
  product: string
  category: string
  categoryHasHealthBenefit: boolean
  /** Eaten per 100 workers a month at the base rate; the save's multiplier is in GameState. */
  per100PopsPerMonth: number
  unityProvided: number
}
export type GameFarmCrop = {
  farm: string
  crop: string
  product: string
  yieldPerHarvest: number
  daysToGrow: number
  /** Base yield per month while the farm grows only this crop. */
  yieldPerMonth: number
  waterPerDay: number
  fertilityPerDayPct: number
}
export type GameRecipeIo = { product: string; quantity: number; perMinute?: number }
export type GameRecipe = {
  key: string
  recipeId: string
  building: string
  durationSec?: number
  electricityKw?: number
  inputs: GameRecipeIo[]
  outputs: GameRecipeIo[]
}
/** A building from the game data: what one costs to run and to build, at the base rate. */
export type GameBuilding = {
  id: string
  name: string
  kind: string
  workers: number
  maintenanceProduct?: string
  maintenancePerMonth: number
  electricityConsumedKw: number
  computingConsumed: number
  buildCosts: { product: string; quantity: number }[]
  tier?: number
  nextTier?: string
}
export type GameData = {
  version: string
  buildings?: GameBuilding[]
  recipes: GameRecipe[]
  farming: { farmCrops: GameFarmCrop[] }
  settlement: { foods: GameFood[] }
}

/** /api/v1/mod/foreman/recipes/state: what the save has unlocked, and its multipliers in percent. */
export type GameState = {
  version: string
  unlockedBuildings: string[]
  unlockedRecipes: string[]
  unlockedCrops?: string[]
  multipliers: { farmYieldPct: number; foodConsumptionPct: number } & Record<string, number>
}

/** The minutes and alerts switch the vitals are judged by: the mod's settings for this save. */
export type VitalsSettings = {
  yellowMinutes: number
  redMinutes: number
  /** Off: no pop-ups, sound or notifications in any browser; the levels stay. */
  alertsEnabled: boolean
  /** What was changed to make the values agree (red set at or above yellow). */
  note?: string
}

/** One of Foreman's settings: /api/v1/mod/foreman/settings. Each kind has its own value fields. */
export type ModSetting = {
  name: string
  kind: "number" | "integer" | "bool" | "string"
  description: string
  numberValue?: number
  numberDefault?: number
  min?: number
  max?: number
  boolValue?: boolean
  boolDefault?: boolean
  textValue?: string
  textDefault?: string
  /** Differs from the default. */
  changed: boolean
}

/** /api/v1/mod/foreman/settings */
export type SettingsResponse = {
  note: string
  settings: ModSetting[]
}

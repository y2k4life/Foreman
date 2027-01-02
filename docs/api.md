# Foreman API

Foreman adds routes to the game's own web API, all read-only except the one that changes Foreman's own settings.
Anything that can make an HTTP GET and read JSON can use them: a script, a spreadsheet, your own dashboard, an AI tool. The Foreman dashboard and the AI advisor use exactly
these routes, nothing else.

## Basics

- **Turn it on:** load a save with Foreman, open the console (`` ` ``) and type `web_api_start 3073 true`.
- **Base URL:** `http://localhost:3073/api/v1/mod/foreman/`. The game answers only on `localhost` / `127.0.0.1`, so
  only programs on the same PC can call it.
- **Read-only, except its own settings:** every route is `GET` and changes nothing in the game, except `POST
  settings`, which changes only Foreman's own settings (never the factory).
- **JSON:** names in camelCase, enums as camelCase strings, empty values left out. Dictionary keys (product and
  building ids such as `Product_IronOre`) stay as the game writes them.
- **Units:** rates are per game month (1 month = 1 minute at normal speed) unless a field says otherwise; power is in
  kW; percentages are 0-100.
- **Errors:** an unknown query parameter is rejected:
  `{"error":"invalidParameter","parameter":"bogus","message":"Unknown parameter 'bogus'. Allowed parameters: seconds, series."}`.
  A route that needs a loaded game answers `{"error": "..."}` without one.
- **The game's own routes** (products, stats, icons) are under `/api/v1/`. `http://localhost:3073/routes` lists every
  route, Foreman's included, with these descriptions.

## Routes

Paths below are relative to `/api/v1/mod/foreman/`.

### Health checks

| Route | Parameters | What it returns |
|---|---|---|
| `vitals` | | The death-spiral check: fixed rows (power, maintenance, fuel, workers, food, health, Unity, housing, needs, waste), each `critical`, `watch` or `ok` from what is happening now (`levelNow`) and when it runs out at its trend (`runOut`: game months, and real minutes at the measured speed; watch under 60, critical under 30 by default), with a status and why; the speeds used; the save's `settings` (yellow and red minutes, alerts on or off); an overall verdict; every food's demand against average production; health by cause; Unity by source; `demands`: power, maintenance (per tier), fuel and food as supply chains (demand, providers, supplies and where they come from, with what stops and one fix); each fix, provider and chain step lists its buildings (`entities`: entity id and state), for Show on map |
| `vitals/inputs` | | What the chain run-outs were given on this read: each stock's amount, monthly use and stock, its makers' states and inputs, and the level it got. `shared/vitals-cases/record.mjs` saves it once a game day so the scorecard can replay a game |
| `history` | `range` = `days` (up to 120), `months` (default, up to 120) or `years` (up to 100); `count` = values per series; `forecast` = N (months and years, up to 24); `products` = product ids, comma separated (up to 40) | The vitals numbers over time from the game's own statistics, back to the start of the save: electricity generated, used and capacity; maintenance produced, used, stock and capacity per tier; Unity generated and spent; health gained and lost; population, housing, workers needed, born and lost; each need's % met. Oldest first; every series ends with the last full period. With `forecast`, each series has `forecast`: its next N periods if the trend keeps going (fitted on up to 24 periods; left out when too recent or a single delivery). With `products`, each product adds `product.<id>.made`, `.used` (per period) and `.stored` (the most in the period) from the game's product statistics |
| `settings` | | Foreman's settings for this save (the mod's `config.json`, saved in each save): `yellowMinutes` (60), `redMinutes` (30), `alertsEnabled` (on) and the alert delivery settings the dashboard uses (pop-ups, sound, `volumePercent`, notifications, `repeatMinutes`, `recoverMinutes`, `mutedRows`), each with kind, description, value, default, min, max and whether it differs from the default. The game's Mods window sets them when a game starts or Foreman is added to a save; after that, `POST` this route |
| `settings` (`POST`) | body `{"redMinutes": 45}`, `Content-Type: application/json` | Changes Foreman's settings for this save; the game saves them with the save. All or nothing: each value is checked for type, min and max, and any problem answers 400 with every error and changes nothing. Answers like `GET`. Only the browser page the game serves (the dashboard at `localhost:3073/foreman`) and programs on this PC may call it; other web sites only if the game's web API was started with `allowOtherOriginsPost` |
| `alerts` | | The game's active notifications: message, kind, style (`critical`, `warning`, `success`) and the building or vehicle they are about |

### Production

| Route | Parameters | What it returns |
|---|---|---|
| `buildings` | `detail=true` lists every machine | Machines grouped by building and recipes: counts, states and last month's productivity (working, missing input, full output, cannot work, in % of the time not paused, as the game's own bar; `paused` in % of the whole month, 100 when paused throughout; a group's states average the machines that ran). Other buildings counted by type |
| `network` | | Every building with ports, and which buildings each port sends to (`to`) and receives from (`from`), following belts, pipes, lifts and balancers. A link that passes a belt, pipe or building placed but not built yet has `built: false` (nothing moves yet), and so does such a building. Machines with recipes; storages with product, quantity and capacity; custom names; balancer priorities. Transports themselves are left out |
| `maintenance` | | Per maintenance tier: stored, capacity, needed per month now and at most, produced and consumed last month, the biggest consumers by building type, every depot's output, and `monthsToWear`: game months until the first building of the tier falls under 75% of its own maintenance points (where breakdowns start) if nothing refills them, with `wearsFirst` |
| `power` | `seconds` = 1-600 (default 60); `series=true` | The grid now (capacity, demand, consumed, wasted), per producer and consumer type, monthly averages. From per-step samples over `seconds`: steps short of power, lowest margin, shortage spells, and per turbine running %, auto-balance off %, restarts and shaft charge. `series=true` adds one row per second. Shafts with turbines, generators and flywheels; steam boilers |
| `farms` | | Crop farms: state, crop with growth %, months to harvest and expected harvest, water (lacking, soil water, need per month), fertility and its target, crop rotation, average yield per year, crops waiting in the farm |
| `wells` | | Underground reserves under well pumps (groundwater, crude oil): amount, capacity, % full, the pumps on each and what they draw while running (`pausedLastMonth`: time paused last month), rain refill now and this year; the weather now and next |

### People and progress

| Route | Parameters | What it returns |
|---|---|---|
| `population` | | People, homeless, housing and free housing, free or missing workers, workers needed and assigned per building type; per settlement: months of food, starving, each food's consumption and stock, each need's % met |
| `unity` | | Unity balance and cap, last month's change, generated and consumed by category |
| `research` | `nodes=false` leaves the node list out | The node being researched, the queue, each lab (tier, state, steps per month, working % of the time not paused, paused %), the steps made last month with paused time counted, and every node: state (`NotResearched`, `InProgress`, `Researched`), steps done, cost, parents, lab needed, whether it can be queued |

### World and map

| Route | Parameters | What it returns |
|---|---|---|
| `ships` | | Cargo ships (depot, job, status, location, round trip, cargo, fuel), cargo depots, and world map mines and oil rigs (product, rate, stock, reserve left). A ship on a mine or rig leaves only with a full hold |
| `world` | | The main ship (status, location, HP, fuel, crew, battle score, weapons) and world map locations: explored state, what is there, repair cost and progress, a known enemy's battle score and HP, round trip from home (months, fuel). Only what the game's world map shows: nothing about a hidden location, the site of an unexplored one once scanned by radar. For a map like the game's: `mapWidth` / `mapHeight`, each revealed location's `x` / `y` and the ship's (x right, y up), and `routes` between revealed locations |
| `layout` | `minX`, `minY`, `maxX`, `maxY` (tiles, optional) | Buildings with center tile, rotation, reflection and footprint bounds (inclusive tiles), recipes and custom names; belts, pipes and molten channels as pivot points `[x, y, z]`. With an area, only what touches it |
| `terrain` | `cell` = 8-128 tiles (default 32); `depth` = 1-60 tiles (default 20); `minX`, `minY`, `maxX`, `maxY` (optional) | The map summed over square cells: land, sea and off-limits tiles, height (min, avg, max), sea depth, the top material, and the quantity of each mined product within `depth` tiles of the surface. Materials are listed once and referred to by index. Also each mine control tower's area. Cached for 60 seconds |

### Game data

| Route | Parameters | What it returns |
|---|---|---|
| `recipes` | | The data that doesn't change while a game runs: products, buildings (costs, workers, maintenance, power, tier, unlocking research), every recipe in every building (per cycle and per minute), crops and animal farms, settlement needs per 100 people, and the research tree with what each node unlocks. Base rates. `version` changes only when the data does, so a client can keep its copy |
| `recipes/state` | | What changes during a game: the buildings, recipes and crops unlocked now, and the multipliers in effect (maintenance, farm yield and water, rain, food and settlement consumption, housing, Unity, construction cost, research, solar, mining, fuel), in percent (100 = base), each already combining difficulty, edicts and research. Building costs in `recipes` are already scaled by the game |

## Examples

Real responses from a game in progress, shortened (`...` marks what was cut).

`GET /api/v1/mod/foreman/vitals`:

```json
{
  "note": "Rates per game month (1 month = 1 minute). Levels: critical = act now, watch = going the wrong way, ok.",
  "rows": [
    {
      "area": "POWER",
      "level": "watch",
      "status": "demand 3.34 MW (peak 5.46 MW in 60 s), generators can give 6 MW now (+8 MW not steady) of 16 MW on paper (16 MW from steam, if the boilers give enough)",
      "why": "peak demand 5.46 MW is over 80% of what the generators can give (6 MW)"
    },
    {
      "area": "MAINTENANCE",
      "level": "ok",
      "status": "Maintenance I 4052/4200, needs 369.95/month",
      "why": "Maintenance I near full: the depots wait for room, so made < used is normal"
    },
    ...
  ],
  ...
}
```

`GET /api/v1/mod/foreman/history?range=years&count=3`:

```json
{
  "note": "Each series is oldest first and ends with the last full period before 'now' ...",
  "range": "years",
  "now": { "year": 292, "month": 12, "day": 1 },
  "series": [
    { "id": "power.generated", "group": "power", "subject": "", "name": "Generated", "unit": "kW", "values": [6201.0, 6472.0, 5501.0] },
    { "id": "power.consumed", "group": "power", "subject": "", "name": "Used", "unit": "kW", "values": [6209.0, 6475.0, 5511.0] },
    ...
  ]
}
```

The response models are public C# classes in `Foreman/src/Foreman.Application/Domain`, one folder per route. They are the
reference for every field.

## Compatibility

- Within `v1`, fields are only **added**. Existing fields keep their name, type and meaning, so ignore fields you
  don't know.
- Renaming or removing a field, or changing what it means, comes with a new path (`/api/v2/mod/foreman/...`); `v1`
  stays for a while beside it.
- Fields left out of a response are empty, not removed: treat a missing field as no value.

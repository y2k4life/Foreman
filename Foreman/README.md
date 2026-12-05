# Foreman.Advisor

A local MCP server (stdio, .NET 10) that answers Captain of Industry production questions from the running game,
read through the Foreman mod: the game data (products, buildings, recipes, research, from
`/api/v1/mod/foreman/recipes`, read once and kept in memory) and the live base. Every tool needs the game running
with a save loaded and the web API started (`web_api_start`); nothing is read from or written to disk.

## Tools

| Tool | What it does |
|---|---|
| `search` | Find products, buildings and recipes by ID or name. |
| `get_product` | Product details, plus everything that produces or consumes it, with per-building rates. |
| `get_building` | Costs, workers, maintenance, power, tiers, unlocking research, and all of its recipes. |
| `get_recipe` | One recipe (`Building:RecipeId`), or every building that runs a recipe ID. |
| `plan_production` | Full chain for a target rate: buildings (exact and rounded up), raw inputs, left-over by-products, power, workers, maintenance and build costs. |
| `check_capacity` | Check a fixed set of buildings: each one's load (running vs needed), spare buildings, bottlenecks, shortages and left-overs, outside inputs, workers, power, maintenance (depots and mechanical parts) and housing. |
| `live_status` | Is the running game reachable (date, pause, speed), and is the Foreman route there. |
| `live_buildings` | Built machines from the running game, grouped by building and recipe, with states and measured productivity; flags starved, backed-up and broken groups. |
| `live_products` | Product stats from the running game: stored, produced, consumed, with the breakdown by source. |
| `live_sources` | Where one product comes from and goes to in the running game. |
| `live_storages` | Every storage: product, fill, what feeds it and what it feeds. |
| `live_flow` | One product's path from makers through storages and balancers to users. |
| `live_balancers` | Every balancer: what it takes in from, sends out to, which ports have priority, even-split settings. |
| `check_base` | Report on the running base. Starts with the VITALS table (see below), then what runs out (minutes left, why, who makes and uses it), what piles up, each building group diagnosed as overbuilt, logistics, starved or cannot work, and short lines for research, farms, wells and the main ship. |
| `check_settlement` | The VITALS table, then each food eaten against average production by food group, health by cause (pollution, disease, food, water) and Unity by source. |
| `check_imports` | Whether cargo ship deliveries keep up with what the base uses between loads. |
| `live_history` | The death-spiral numbers over time from the game's own statistics: power, maintenance per tier, Unity, health, people, needs met, with the periods where use was above supply. |
| `live_trend` | One product's per-minute made − used history: trend (Theil–Sen), change points, and when the stock empties. |
| `live_ships` | Cargo ships, cargo depots, world map mines and oil rigs. |
| `live_maintenance` | Maintenance needed against made, depots, biggest users. |
| `live_unity` | Unity stored, cap, income and spending by source. |
| `live_alerts` | The game's active notifications. |
| `live_farms` | Crop farms: crop, growth, water, fertility, fertilizer, rotation, yield per year. |
| `live_world` | Main ship, world map locations, enemies and battle score against the ship, repair costs, round trips. |
| `live_power` | Grid demand against capacity sampled every step (short dips the daily stats hide), each plant's shafts, turbines, generators and boilers, with a verdict. |
| `live_research` | Current research, queue, labs; with `target` the research still missing to a node, building or recipe, with the time at the labs' speed. |
| `live_terrain` | Islands, ore per island, cheapest sea crossing with depth and causeway fill; `product` ranks by one ore. |
| `settlement_needs` | Per-minute consumption of a settlement of N people. |
| `research_path` | Research needed to unlock a building or recipe. |
| `live_wells` | Underground reserves under the well pumps (groundwater, crude oil): fill, which pumps draw and how much, rain refill this year, years left if falling, weather. |
| `live_layout` | Map layout: each building's tile footprint, height, rotation and recipes, and each belt, pipe and molten channel with its length and pivot points. Filter by an area (`minX`, `minY`, `maxX`, `maxY`) or around a building id (`aroundId`, `radius`). |
| `live_population` | People, homeless, housing capacity, free or missing workers, workers needed and assigned by building type, and per settlement the food stock, consumption per food and each need's % met. |
| `reload_data` | Read the game data from the running game again (only needed after starting another game version or other mods). |

Rates are per minute. One game month is one minute (600 ticks at 10 ticks/s), so "per month" values are
also per minute. Electricity and mechanical power are in kW.

### plan_production options

- `choices`: pick recipes, e.g. `Product_MoltenIron=SmeltingFurnaceT1:IronSmeltingT1Coal; Product_Wheat=FarmT1:Crop_Wheat`.
  Farm crops use the key `Farm:Crop`. The plan output lists the alternatives at each step.
- `stopAt`: products to treat as external inputs, e.g. `Product_Steel, Product_Water`.
- `includePower`: also plans the generators for the buildings' electricity use, including the power plants'
  own chain.
- `anyRecipe`: plans with every recipe, as if all were unlocked, to plan ahead. By default the plan uses what the
  loaded save has unlocked. It uses a locked recipe only when nothing unlocked makes the product, and marks it
  `LOCKED` with the research it needs. The multipliers apply either way.

### check_capacity options

- `buildings`: `1 SmeltingFurnaceT1:IronSmeltingT1Coal; 2 Caster:IronCasting; AssemblyElectrifiedT2:CpAssembly x1`.
  A building with one recipe can be given without it.
- `supply`: outside supply caps, e.g. `Product_IronOre=30; Product_Steel=24`. Products with no supply and no
  producer in the list are unlimited and just reported.
- `demand`: what the base consumes beyond the listed buildings, e.g. `Product_MechanicalParts=6`.

Two loads are reported per building. **Running** is how busy its inputs let it be; a short input is shared
proportionally between its consumers. **Needed** is how much of that output is actually used: consumption by
the listed buildings plus `demand`. A building's main output that nothing uses counts as stored, so end
products like construction parts run at full speed. By-products never create need. The difference is spare
capacity.

### Live game data

The `live_*` tools and `check_base` read the running game through its built-in web API, at
`http://127.0.0.1:3073` (override with `COI_WEB_API_PORT`). Start the server in the game console
(`` ` `` key) with `web_api_start 3073 true`; `true` makes it start by itself in every game from then on,
and `web_api_stop` turns it off. The game serves product stats, sources and history itself. The Foreman mod adds the
`/api/v1/mod/foreman/*` routes (buildings, network, power, vitals and more; see its `readme.txt`), so the mod must be enabled for the save. Everything is
read-only; the game's `/command` route, which can change the game, is never called. `/routes` in a browser
lists every route.

`check_base` uses the game's measured numbers, not a simulation: the product balance for last month and for the last year (this year so far, during the first year), and each machine's working, missing input, full output and cannot-work time for the last full month. Ship deliveries, harvests and excavator trips come in batches, so one month alone can look short when the year is fine. A product is only listed as running out when it was short in both periods, with minutes left at the year's rate. Products short in only one period are listed as uneven, with no countdown. A shortfall whose makers sat with their output full is listed as a delivery or storage issue, since more can be made. One whose stock lasts 10+ hours is a slow drift. Neither gets a countdown. Imported products point to `check_imports` for the delivery cycle. Maintenance near its storage cap is not reported as falling, since the depots just wait for room.

### Vitals: the death-spiral check

`check_base` and `check_settlement` start with the same VITALS table. It is computed in the Foreman mod
(`/api/v1/mod/foreman/vitals`, `VitalsApi.cs`) and only formatted here (`VitalsCheck.cs`), so the dashboard's Vitals page
shows exactly the same rows. Always the same ten rows, in this order, each **CRITICAL** (act now), **WATCH** (going the
wrong way) or **OK**, from fixed thresholds, so two runs on the same game give the same verdicts:

| Row | CRITICAL | WATCH |
|---|---|---|
| Power | demand not met in any sim step of the last 60 s | a generator shaft under 25% charge; peak demand over 80% of what the generators can give |
| Maintenance | a maintenance kind is empty, or falling with < 120 months left | falling with < 600 months left; a depot short of input, workers or power |
| Supplies | what vehicles (diesel), boilers, maintenance depots and farms (fertilizer) run on: empty and made slower than used, or < 120 months left | < 600 months left; a boiler fuel that is out while power is still met; a fertilizer ingredient |
| Workers | workers withheld (starving) or missing | under 3% spare |
| Food | starving, or < 3 months of food | < 6 months; the only food of a health group made slower than eaten |
| Health | below 0% (population shrinks, Unity falls) | under 5%, or a disease going round |
| Unity | falling, and empty or < 120 months left | falling |
| Housing | | homeless |
| Needs | a need (other than food) under 80% met | under 100% |
| Waste | | over the limit (costs health) or above 80% of it |

"Months left" uses last year's made and used rates (1 month = 1 minute). Notes that are not a risk by themselves
(Unity at the cap, housing full, a shaft with turbines but no generators, one food short while others of its group
keep up) are shown on OK rows. A VERDICT line names the rows to look at first. The rows need the mod rebuilt with
the vitals route; without it the table says so and the rest of `check_base` still runs.

### How the defaults are picked

Each product gets an estimated cost: raw resources cost 1 per unit, and each building adds 1 per
building-minute plus its electricity. The costs are iterated until they stop changing, and the cheapest
producer is the default.
- Products that can only be made through recycling loops (for example scrap pressing and shredding) are
  never picked by default.
- Nuclear reactors are never a default; their fuel enrichment isn't exported.
- Thermal storage is ignored, because it only buffers heat.

When a chain loops back on itself (for example, a refinery needs steam from a boiler that burns the
refinery's oil), the looped demand is planned in later rounds until it settles. A loop that uses more than
it makes, such as an electric boiler feeding turbines, is reported as a warning instead.

By-products are used greedily: later demand for a product takes from any surplus first. What's left is
listed as by-products.

## Build and run

```
dotnet build src/Foreman.Advisor -c Release
src\Foreman.Advisor\bin\Release\net10.0\Foreman.Advisor.exe
```

Register it with your MCP client as `foreman` (for Claude Code in `.mcp.json`). The game's web API port is
`COI_WEB_API_PORT`, else 3073. Claude Code starts the exe itself; you never run it. While it runs, Windows locks the exe, so a rebuild fails. To rebuild:
disable `foreman` in `/mcp` (this ends the process), build, then enable it again.

## Limits

- `plan_production`, `check_capacity` and `settlement_needs` plan for the save that is loaded. They read
  `/api/v1/mod/foreman/recipes/state` on every call: what that save has unlocked, and its multipliers
  (difficulty, edicts, research). The multipliers they use are crop yield and water, maintenance use, depot
  output, and settlement and food consumption. Building costs come from the game already scaled. Solar,
  rain, mining and Unity multipliers are read but not used, because those aren't recipes. `search`,
  `get_product`, `get_recipe` and `get_building` show base rates.
- Mining isn't a recipe (it depends on excavators and trucks), so ores, rock and wood show up as raw inputs.
- Animal farm and food numbers are estimates (full capacity, 100 people).

## Example prompts

These are questions you can ask Claude that the tools above can answer. The tool each one uses is in brackets.

### Death spiral and overall health

- "Check my base." (`check_base`: report the VITALS rows first, in order)
- "Is anything about to cause a death spiral?" (`check_base`)
- "Check my settlement: food, health and Unity." (`check_settlement`)
- "Why did my health drop?" (`check_settlement`, `live_population`)
- "How much is pollution costing me in health?" (`check_settlement`)
- "Is my maintenance keeping up?" (`live_maintenance`)

### Food and farms

- "Can you check food demand against average production?" (`check_settlement`)
- "If I make a food but can't keep up with demand, do people complain?" (`check_settlement`: a food that runs out
  only costs its group's +4% health on those days; people eat the others)
- "How are my farms doing?" (`live_farms`)
- "Why are two of my farms not getting fertilizer?" (`live_farms`, `live_flow`)
- "Review my water use at the farms; is one more pump enough?" (`live_farms`, `live_wells`)
- "Why is my corn not going to market?" (`live_flow`, `live_population`)
- "I have a lot of food. Should I pause a farm or grow something else?" (`check_settlement`, `live_farms`)
- "I'm working on protein. What do I need for tofu?" (`plan_production`, `live_flow`)
- "What do I do with organic fertilizer?" (`get_product`, `live_farms`)

### What's going wrong right now

- "Why is my steel line starving?" (`live_flow`, `live_sources`)
- "What alerts and notifications do I have?" (`live_alerts`)
- "Which machines are idle or missing inputs?" (`live_buildings`)
- "Is anything backing up or full?" (`live_storages`)
- "Are my balancers set up right for the iron smelters?" (`live_balancers`)
- "Why can't I use a flat sorter on wheat?" (`get_product`: wheat is loose, it needs the U-shape sorter)

### Power

- "Is my power keeping up, including short dips?" (`live_power`)
- "Why are my oil boilers idle?" (`live_power`, `live_flow`)
- "Which shafts have turbines but no generators?" (`live_power`)

### Supply and demand

- "Am I making enough diesel for what I actually burn?" (`live_products`, `live_trend`)
- "When does my ammonia run out at this rate?" (`live_trend`)
- "Where does my copper come from and where does it go?" (`live_sources`, `live_flow`)
- "Is my Unity going up or down, and why?" (`live_unity`)
- "What do my settlements need that they're not getting?" (`settlement_needs`, `check_settlement`)
- "Do I have enough people and housing for what I'm about to build?" (`live_population`, `check_capacity`)

### Planning

- "What's the fewest buildings to make 20 construction parts per minute?" (`plan_production`)
- "Plan a glass line, but I already have sand." (`plan_production` with `stopAt`)
- "Can 2 blast furnaces and 1 caster keep up with my current iron ore?" (`check_capacity`)
- "What do I need to research to get plastic, and how long will it take?" (`research_path`, `live_research`)
- "What should I research next?" (`live_research`)
- "What makes electronics, and which recipe is cheapest?" (`get_product`, `get_recipe`)
- "What does a rotary kiln cost to build and run?" (`get_building`)

### Ships, world map and terrain

- "Are my cargo ships bringing in enough to keep up?" (`live_ships`, `check_imports`)
- "Can my main ship beat the next enemy?" (`live_world`)
- "What can I unlock or repair on the world map, and what does it cost?" (`live_world`)
- "How long do my groundwater and oil reserves last?" (`live_wells`)
- "Which island has the most copper, and what's the cheapest way to reach it?" (`live_terrain`)

### Layout and space

- "Map everything within 40 tiles of my steel plant." (`live_layout` with `aroundId`)
- "Which belts in this area are the longest or zigzag the most?" (`live_layout`)
- "Are any assemblies far from the storages that feed them?" (`live_layout`, `live_flow`)
- "Where is there open ground next to the steel plant for three rows of assemblies?" (`live_layout`)

### Broader questions

- "What's the biggest bottleneck holding back my next tier?"
- "I'm about to build X. What else will it need?"
- "What should I build next?"

The live prompts need the game running with `web_api_start`. The planning prompts only use the export, so
they work without the game.

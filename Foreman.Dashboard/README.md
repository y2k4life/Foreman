# Foreman Dashboard

A live dashboard for a Captain of Industry base, meant for a second monitor. It reads the game's built-in web API
and the routes the **Foreman** mod adds, and never writes anything to the game.

| Page | Shows | Source |
|---|---|---|
| Overview | The Vitals card (rows that are not OK show why), base resources (alerts, maintenance, Unity, wells), machine time, starved machines, full and empty storages, products running out or piling up, balancer priorities | everything below |
| Vitals | The death-spiral check: ten fixed rows (power, maintenance, supplies, workers, food, health, Unity, housing, needs, waste), each Critical / Watch / OK with why; each food eaten against average production by food group; health by cause; Unity by source | `/api/v1/mod/foreman/vitals` |
| Map | Buildings and belts on the map, colored by status | `/api/v1/mod/foreman/layout`, `/buildings` |
| Terrain | Land, sea depth and ore, to plan crossings to other islands | `/api/v1/mod/foreman/terrain` |
| Storages | Every storage: contents, fill, status, what feeds it and what it feeds | `/api/v1/mod/foreman/network` |
| Machines | Share of time each building group spent working, starved, backed up or unable to work | `/api/v1/mod/foreman/buildings` |
| Balancers | Each balancer's ports in the order it serves them, priority ports first | `/api/v1/mod/foreman/network` |
| Products | Stock and per-minute flow; select a product for 12 months of history and where it is made and used | `/api/v1/products/stats`, `/history`, `/sources` |
| Power | Grid demand against capacity per second, power drops, turbines and boilers | `/api/v1/mod/foreman/power` |
| Research | Progress, queue, labs and what is left to unlock | `/api/v1/mod/foreman/research` |
| People | Population, housing, workers and food | `/api/v1/mod/foreman/population` |
| Farms | Crops, harvests, water and fertility | `/api/v1/mod/foreman/farms` |
| Ships | Cargo ships, oil rigs and whether imports keep up | `/api/v1/mod/foreman/ships` |
| World | Main ship, locations, enemies and repairs | `/api/v1/mod/foreman/world` |

## Run it

The Foreman mod serves this dashboard from the game itself; nothing else to install:

1. In the game, load a save with the Foreman mod, open the console (`` ` ``) and run `web_api_start 3073 true` (once;
   the server then starts by itself in every game).
2. Open http://localhost:3073/foreman.

## Develop it

1. Start the game's web API as above.
2. Here: `npm install` once, then `npm run dev` (or `npm run build` and `npm start`), and open http://localhost:3000.
3. `npm run export` builds the plain files the mod ships, into `out/` (pages under `/foreman`, the game's routes read
   from the same origin, no proxy). Building the mod (`Foreman.csproj`) copies `out/` into the mod's `dashboard`
   folder and the release zip; the game serves them on its network thread (`DashboardApi.cs`).

Settings (copy `.env.example` to `.env.local`):

- `COI_WEB_API`: where the game's web API listens, default `http://127.0.0.1:3073`.
- `COI_MOCK=1`: serve built-in demo data instead of the game. The header then shows a "Demo data" badge.

## How it works

- `src/app/api/coi/[...path]/route.ts` (development only; the export leaves it out) proxies GET requests to the game, so the browser needs no CORS. Only the
  read routes are allowed; the game's `/api/v1/command` route is never reachable.
- `src/hooks/use-coi.ts` polls each route with SWR: the clock every 2 s, buildings, network and stats every 5 s,
  history and sources every 30 s.
- The Vitals verdicts are not computed here: the mod's `/api/v1/mod/foreman/vitals` route computes them, and the
  Foreman.Advisor MCP tools (`check_base`, `check_settlement`) read the same route, so both show the same rows.
- `src/lib/coi/derive.ts` holds the dashboard's own rules: what counts as full (95%), low (15%), starved or backed up
  (20% of machine time), and which buildings are disposal (flares, smoke stacks, dumps never count as starved).
- The UI uses shadcn components only (sidebar, cards, tables, charts).
  Machine states use fixed status colors, always with an icon and a label; produced/consumed chart colors are a
  palette validated for color-blind separation in light and dark mode.

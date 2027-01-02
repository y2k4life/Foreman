# Changelog

What changed in each version of Foreman: the mod, its dashboard and the AI advisor. Versions are `0.9.x` while
Foreman is in preview (early and middle game). Each version is a [release on GitHub](https://github.com/y2k4life/foreman/releases)
and the same mod zip on the Captain of Industry Mod Hub.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- **Map links from the Foreman Advisor**: in the VITALS table of `check_base` and `check_settlement`, each building
  or supply in trouble ends with a link to the dashboard's map with those buildings lit, the same as the Vitals card's
  Show on map.
- **World map**: the World page draws the game's world map in its own layout, so "Location 47" is easy to find in the
  game: every revealed location where the game draws it, the routes between them and your ship, each with the icon
  the game's pin shows and a colour for its state (repaired, to repair, an enemy by the battle verdict). Click a
  location for its card beside the map, as on the Map page (enemy and odds, site and repair cost, round trip), with names on the
  map, a ring where your ship is and a legend; a table row's Map link picks it on the map. Drag to pan, Ctrl + scroll to zoom. Nothing the game's map
  keeps hidden. `/world` gives the map size, positions and routes.
- **Settings, by the question you are asking**: pick **Calm**, **Normal** or **Strict** (Custom once you change a
  number), and see at once which Vitals rows would alert with those numbers, before Save, with the ones they take off
  the list greyed. The settings are grouped: when to warn, how Critical reaches you, what else pops up, how often.
  One short line under each; "How alerts work" is folded at the bottom.
- **Real minutes in game time**: under Watch and Critical, what those minutes are in the game's calendar at the
  speed it really runs ("30 real min = about 10 game months"), and a table of game time in real time (a day, a
  month, a year) at 1× and in your game now.

- **The map opens the panel, and the panel is in the address**: a building clicked on the map links to its panel, and
  what it makes or stores to the product's. The open panel is `?panel=<key>` on any page (e.g.
  `/storages?panel=storage:806`), so the browser's Back steps back through it like ←, and a link or a reload opens
  it. A Map link in the panel closes it, also on the map.

- **Storages grouped by what they hold**, like Machines: one row per product (7 Coal storages are one row) with the
  count, the total fill and how many are Full, Empty or Low. Click it for the group's panel: totals, the tier mix,
  their belts' combined port limit, and each storage with its fill, what feeds it, what it feeds and a map pin.
- **Storage panel**: click a storage in a group for how full it is, its tier's port limit a minute (400 to 3,600)
  and power, its share of the product's stock, what feeds it and what it feeds (each opens in the panel), the
  product's stock over the year and a map pin. A product's panel lists the storages it is **Stored in**, each with
  its fill, and lights them on the map.

- **Show on map** on the Vitals cards: one click opens the map with the buildings the card is about lit (the rest
  faded), what the card said kept in a banner, its supply chain to step along (each step lights its own buildings,
  "starts here" marks where the shortage begins) and a list with each building's own state. `/map?select=<id>` opens
  the map centred on one building. `/vitals` now lists those buildings: `entities` (entity id and state) on each
  fix, provider and chain step.
- **Machine panel, connected to products and the map**: click a machine group (Machines, Overview) for how its time
  went, what the group costs to run (power, workers, maintenance), its last 12 months or years split by cause (like the
  game's productivity window), the products it makes and uses with their rate, and each building with its state, a
  strip of its months and a map link; click a building to see its own months. Products open in the same
  panel, and so do a product's machines ("Made by / Used by"), with a trail at the top to go back. **Show N on map**
  lights the group on the map in their status colours (`/map?ids=<ids>&label=<name>`). `/buildings?detail=true` gives
  each machine its `months` and `years`.

### Changed

- **Game icons on the maps**: zoomed in, each box on the Map page shows the game's icon for what it is (a machine's
  building, a storage's product) on a small disc, with its name when closer; a corner mark (! cannot work, ↓ starved,
  ■ output full) says a problem without relying on colour. On the World map, an explored mine or oil rig shows the
  icon of what it gives.
- **Machines**: the Recipe column is gone (Makes and the machine panel say it); the time column is headed **Last month**
  or **Last 12 months**, its bar says it is the average of the group's buildings, and Makes sorts. The Overview's
  machine card shows what each group makes instead of its recipe.
- **Search in every table forgives how you type**: a typo (`coper`), initials (`cp`), 2 or II (`cp2`, `cp ii`), the
  start of each word (`cons parts 3`). Machines also searches what each group makes.
- **Terrain is now a layer of the Map** instead of its own page: land, sea depth or one ore under your buildings, with
  the mine tower areas, the ore totals and each ore's richest cells (click one to see it on the map). Off until you turn
  it on, and remembered in your browser; while off, the map does not ask the game for the terrain at all. The Terrain
  menu entry is gone; an old `/foreman/terrain` link opens the map with the terrain on.
- The dashboard is now inside the mod's `Foreman.dll`, not in a `dashboard` folder beside it: Foreman serves only
  what it was built with, never a file someone puts in its mod folder, and reads nothing from disk (the Mod Hub flagged
  "Accesses filesystem" for reading that folder). One file also means the dashboard and the mod are always the same
  version. A `dashboard` folder left from an earlier version is no longer read and can be deleted.
- **Map page easier to read**: a building's name shows only where it fits (zoom in for the rest), so names no longer
  run into each other; working buildings are faint so those in trouble stand out; storage full and low have their own
  colours (violet, pink) instead of sharing output full's and starved's; "Need a look" links to those buildings lit on
  the map; + / − / fit buttons in the map's corner, the same as the World map's (they replace the Fit button); the
  description says Ctrl + scroll to zoom.

### Fixed

- **Paused time since game 0.8.9**: the game no longer counts a paused machine's time in any state, so a machine
  paused all month read 0 % working everywhere. It now says **Paused** (Machines, the machine panel, Research, the
  Foreman Advisor), a partly paused month says how much ("of the time not paused, 40 % paused"), and a group's
  average leaves out machines paused all month. The time to a research target counts only the labs running now (a
  paused lab no longer speeds it up), and Research's "last month" steps count paused time. `/buildings`,
  `/power` and `/research` give `paused` per month, `/wells` `pausedLastMonth` per pump.
- **A belt or pipe placed but not built yet is no longer a working link**: the game joins the ports when it is
  placed, so `/network` walked through it as if goods moved. Links now carry `built: false` when they pass something
  not built yet (buildings too); the Foreman Advisor says "placed, not built yet: to …" instead of counting it as a
  link or saying "not connected", and a storage's panel lists it apart from Fed by / Feeds.
- **`check_imports` no longer blames a full oil rig**: a ship fills at once while the rig holds a load, so the trips
  follow what the base uses; the rig sets the pace only once its stock is under a load (it now says when that will
  be), and island storage is too small only when it does not last until the next ship. The fuel per minute follows
  the same trips.
- **`check_base` says why a product is running out**: RUNNING OUT's heading and the report's opening said "short
  last month and over the year", yet the list also holds products short in only one whose stock falls steadily (the
  trend). Both now name the two ways onto the list.
- **No more spoilers on World**: Foreman showed what the game keeps for exploring: the sites of hidden locations
  ("Still hidden: 1× Quartz mine"), the site and loot of unexplored ones, and enemies the game does not know yet.
  The `/world` route, World and the Foreman Advisor's `live_world` now show only what the game's own world map
  shows: a site once explored or scanned by radar, loot as the game's treasure icon, an enemy once known.
- **A damaged main ship no longer "should win"**: the game's battle score counts the ship at full HP. World and the
  Foreman Advisor's `live_world` now judge each enemy with the damage taken off (HP counts as HP ÷ 20 in the score),
  say "repair first" when a full hull would change the verdict, and "repair to sail" below the HP the ship needs to
  leave.
- **Terrain ore amounts include the mining multiplier**: the map's Terrain layer, the Terrain page and the
  Foreman Advisor's `live_terrain` now count ore as the game does, with the save's mining multiplier (difficulty,
  research), instead of the base amount.

- Going to the Overview (its menu link or the wrench) reloaded the whole dashboard, so a folded menu flashed open and
  shut: the game did not serve the Overview's page data (`/foreman.txt`). It now switches in place like every other page.

## [0.9.5] - 2026-12-28

Vitals you can trust. Each vital follows its whole chain (demand, the makers, their inputs and where those come from),
judges it once, names where a shortage starts and gives one fix; the false alarms found in recorded games are gone, and
the Vitals page says why each row has its level. For Captain of Industry v0.8.9 (Update 4).

### Added

- `/api/v1/mod/foreman/vitals/inputs`: what the vitals' chain run-out was given on this read (each maintenance tier,
  all food and each supply: stock, use, makers, every input up the chain, the level given and the level shown).
  `shared/vitals-cases/record.mjs <name>` saves it once a game day while you play, and the scorecard replays each
  recording with the same rule and with what the game showed, so a real game is scored, not only synthetic cases.
- Tests: the scorecard's replayed saves count food harm when nobody is fed, not only when the stock is empty: a
  month with nothing eaten while food is in storage (markets paused, deliveries stopped), for all food together or
  the only food. In the `late-paused` save, today's trend rule was scored as never missing; it now shows the miss.
- Dashboard Machines: a Makes column shows what each machine group is making.
- Tests: the vitals scorecard simulates supply chains: makers that work, wait for room, starve or stop, and the inputs
  they run on, two links deep. New cases: a backlog with Iron in stock and with Iron running out, makers starved
  with Iron in stock and with it gone, Electronics from Rubber and Copper, a rain-fed farm beside an irrigated one,
  and food in storage with the markets paused. A new candidate, "can make now", judges the supply by the makers'
  state now instead of what the history says was made; it is scored beside today's rule, each with and without
  hysteresis (worse shows at once, better only after it held for the lead time). Nothing in the game changes yet.
- Tests: the vitals scorecard also replays real saves. `shared/vitals-cases/capture.mjs` captures a running save's
  food, fuel and maintenance stocks (120 game months of made, used and stored, and the stock over the last 120 days;
  numbers only), and the scorecard scores each one once a month over the whole history and every day over the
  last 120 days. All food is also scored together in people-days.
- Routes: the history route takes `products` (product ids) and adds each one's made, used and stored per period from
  the game's product statistics. Vitals foods give `peopleDaysPerUnit`: how many people one unit feeds for a day.
- Tests: a vitals scorecard. A simulator runs synthetic stocks (harvests, refuel steps, depots on a full pool, a
  distiller that stops) day by day and records them as the game does; each way of judging a stock is scored on missed
  run-outs, false alarms, flicker and warning time at 1x and 3x, written to `artifacts/scorecard.md`. The vitals rule
  in use today is the baseline.
- Vitals: Power, Maintenance, Fuel and Food each show their whole chain in one place: what is needed against what is
  made, the buildings that provide it and how they are doing, what those buildings run on, where that comes from, what
  stops if it runs out, and one fix worked out from the state of the buildings that make it ("Assembly III is starved
  on Steel", "build 1 more Distillation"). Food goes by food group, as the game feeds people: a food running short
  only matters when its whole group does, and the fix names the food to make more of. Each supply in trouble says why
  first, under its name and in its colour ("Farm (Potato) out of water", "Assembly III starved on Steel", "Eaten
  faster than it is made"), and a farm or machine that is paused or stopped counts as making nothing. A machine
  full of a by-product (waste water, exhaust) shows as blocked; one full of the product itself is idle while that
  product holds, and while it runs short the fix is a storage by the buildings that need it with its keep-full slider
  raised, so trucks bring it. The Foreman Advisor's VITALS
  table lists the same supplies and fixes.
- Vitals: generators that are paused or off get the same card as a supply in trouble ("Diesel generator (3 of 3)
  paused", power short, "Unpause 3 Diesel generator"), so a red Power row always says why and what to do. The Power
  row takes that card's level too: one generator paused is Watch, not OK.

### Changed

- Dashboard: the Vitals page explains itself where you read it: "How to read this" (the Critical and Watch lines in real
  minutes at the speed now, why the speed moves them, the hold after a fix; fold it away once read), with the three
  levels shown as they look and a call to click one; a row's level opens why it has it ("Watch: Diesel stock runs out in ~56 min at 1.8x, under your Watch line of 60
  min"). One set of words everywhere: Critical (red), Watch (yellow), OK, also in Settings and the mod's settings text;
  Settings links to the Vitals page for how rows are judged.
- Dashboard: the menu folds to icons from its own foot ("Collapse menu", Ctrl+B), which never scrolls away: the toggle
  was in the page header and scrolled off with it (it stays there only on small screens, where the menu slides out).
  It remembers being folded (it opened again on every reload). The wrench only goes home.
- Vitals Food: a farm with no irrigation out of water was "out of water: irrigate it or wait for rain", but it cannot
  be irrigated. Now the cause is "Farm (Potato) has no irrigation: crops die in dry weather" and the fix "no
  irrigation, so build a new Irrigated farm and grow the same crop there" (only when one is unlocked; else "wait for
  rain, or research an irrigated farm"). An irrigated farm out of water keeps "irrigate it".
- Vitals Food: with every Food market paused (Critical: the food is in storage, nobody can get it), the market card
  now says why ("Food market (2 of 2) paused: people cannot get the food") and gives the fix "Unpause 2 Food market
  (2 of 2)". With only some paused, its note says how many; the level does not change.
- Vitals fix cards: when the makers work flat out and more of them are placed but not built, the fix is "Finish
  building 1 Distillation (stage II): placed, not built yet" (with "then build N more" when those do not close the
  gap), not "build 1 more". "Nothing makes it yet: build X" names only a building that is unlocked, never a locked
  one ("Assembly V" early on).
- Vitals: one judgment per chain. The Maintenance row said its pool "holds" while its Mechanical Parts card said
  "empty in ~74 min": the pool's run-out looked two links deep, the card three. The run-out now follows the chain up
  through inputs of inputs (up to 4 links: the pool, the depots, Mechanical Parts, Iron), with what other buildings
  take of each, and names where the shortage starts ("it starts at Iron, empty in N game months"). The Maintenance and
  Food rows take only that run-out; their supply cards explain it and show no worse. Scorecard: a three-link case from
  the save went from OK for 15 minutes then 202 false Criticals to a Watch 61 minutes before harm and no false ones.
- Vitals Power: judged by the total the plants can really give now against the peak, not by each shaft's charge or
  the capacity on paper. A shaft counts what its generators can give with the turbines that are not starved (idle
  turbines are on demand and count in full). A shaft whose turbines were short of input for 10% or more of last month
  (one that burns oil by-products) is not steady: Power is worked out without it. Not needed, it is a note; needed for
  headroom, Watch; needed to meet the peak, or the only one, Critical, with "stabilize it, or add a steady plant". The
  status says "can give 8 MW now (+8 MW not steady) of 16 MW on paper". A by-product shaft running dry no longer
  turns the row yellow while the main shaft covers demand. The same test for boilers: the fuel of boilers short of
  input 10%+ of last month (gas boilers on Light oil) no longer sets the steam level ("Light oil for 2 Boiler (gas)s:
  empty" made the row red); the coal boilers' fuel still does.
- Vitals Food: a rain-fed farm is no longer "Watch at most". When the food relies on it, the level is what it would
  be without it, and the text says to irrigate it or add an irrigated farm. The scorecard counts such a warning as
  right (harm would come without the rain), not as a false alarm. Known trade-off: with hysteresis, a stock that
  hovers at the red line stays Critical up to one lead time after it is past it.
- Vitals: the steam line now carries its fuel's run-out text (Coal for the boilers), so its level can be read.
- Vitals: Fuel, Maintenance, Food and every stored supply now run out by what their makers can make now, not by
  what the history says was made. A maker that is working, or idle because its output is full (a backlog), counts at
  full rate; a paused, stopped or broken one counts nothing; a starved one counts nothing while its input sits in
  stock (the input does not arrive), else what the input allows. Inputs are followed one link further, so Iron or
  Rubber running out shows on the parts made from them before the parts run low. A rain-fed farm counts as uncertain:
  Watch at most. A level now goes up at once but comes back down only after it held for the lead time (6 game months
  for food, 1 for the rest), so a harvest landing no longer flips the row. Nothing visible makes it (bought, shipped
  in): the trend rule as before.
- Vitals: food is judged like any other stock, in months of food: each food's made, eaten and stored a month, turned
  into the months one unit feeds (a unit of Potato does not feed as much as one of Meat) and summed. Made is what the
  history shows, so harvests count as they came in; a farm planted but not harvested yet is a note ("farms planted will
  add 5.3/month once they harvest"), not food. A food group running short is Watch at most (its people eat the other
  groups); only all food together can go Critical. It was the farms' expected yield, which said OK while the game's
  food was red.
- Dashboard: the product flyout (Products and Vitals) is wider and answers first: a level badge, and the same card as
  Vitals when the product is a supply there (else four tiles: stock, made, used, how long it lasts). Made vs used gets
  straight lines and a trend line per series that runs on into the next months; made − used colours each minute by
  which side wins; the trend sentence is now a few labelled facts; made by and used by sit side by side, with why
  nothing was made when the makers are stopped.
- Vitals: homeless people make the Housing row Critical (was Watch): they cost health every month. Free housing
  heading for 0 with nobody homeless yet stays Watch. With people homeless the free housing run-out line is left out,
  so a red row no longer says "no more than watch" under it.
- Vitals: when the makers are idle because their storage is full (a Maintenance tier or Diesel full), the chain says
  "storage full, it waits" in place of a "short" figure: making nothing then is not a shortage.
- Vitals: the Supplies row is gone; each supply now sits under the vital it feeds. A new Fuel row covers what the
  vehicles burn. The diesel generator's diesel now counts for power (it was only counted for vehicles), and a fuel the
  other generators can cover stops at yellow.
- Vitals: generators on turbine shafts now run on what their turbines take in (steam, or a fuel a turbine burns),
  and steam lasts as long as what its makers burn: Coal for the boilers running low shows on the steam ("Coal for 6
  Boilers: empty in ~40 min") with the Coal fix. Nuclear reactors count as steam makers, with their own states
  (meltdown, short of maintenance, out of fuel). By-product steam (chemical plant, cracking) no longer counts its
  inputs as power fuel. A supply with no stock that keeps up reads "fed by pipe", not "empty now".

### Fixed

- Vitals: the Power row went CRITICAL when one boiler fuel ran short even though other plants met the peak: every
  shaft is the same kind of generator, so "without it" left nothing. A fuel running out now takes the plants whose
  boilers burn only it, and the fuels that come from the same place (Crude oil takes Light and Heavy oil); when the
  steady plants left still meet the peak, its card stops at WATCH. Run-outs name where the shortage starts (`startsAt`).
- Vitals: a stock whose makers switch on and off (blocked, starved, working in turn) was judged by the few working at
  that second: 14 distillations, 2 working, read "Heavy oil empty in ~4 min" and turned Power CRITICAL while the stock
  rose for 14 months. While the stock has not fallen, such a maker now counts at the share of last month it worked
  (`/vitals/inputs` gives it as `workedShare`).
- Foreman Advisor: `check_base` called a building's input "running out" from the totals alone (Water with its tanks
  full, while RUNNING OUT said nothing); it now says "running out" only for what RUNNING OUT lists. Steam in the
  VITALS supply lines reads "fed by pipe, N in pipes", as on the dashboard, not a stock with a countdown.
- Vitals Workers: "withheld: people are starving" read the workers the Quarantine edict holds back, and starvation
  holding workers back (game 0.8.9, with the difficulty setting "withhold workers on starvation") was never shown. Now
  starvation is Critical, "N workers held back by starvation: fix Food first", and the Quarantine edict is Watch.
  `/population` adds `starvingWithheld`.
- `/history` and `live_history`: Unity, maintenance made and used, health gained and lost, and born and lost were
  labelled "per month" in every range, but they are each period's total (Unity too since game 0.8.9), so a year is
  the year's total. They now say per day, per month or per year by range.
- Vitals: a maintenance depot starved of an input nothing makes read "can make 220 a game month now"; a starved
  maker the chain cannot follow up now counts as making 0. A supply card read "Mechanical Parts stock: empty in
  ~14 min" months after its only user stopped; a stock nothing has used for 6 game months now holds. Scorecard: a new
  case for it (today's trend: 60 false Criticals at 3x; now none); every other case unchanged.
- Vitals: Coal mined by excavators read "empty in ~20 min" while the stock held at about 2400 for two years.
  Excavators are counted at what they dug lately, and on demand that is the use, not their limit. While the stock held
  (it did not fall by more than 5% over the months), such makers now keep up with the use; when it falls, what they
  dug is all they can, and the decline shows.
- Vitals Power: paused generators that are not needed (the others cover demand) are a note with their fix, not
  Watch; they are still Critical while demand is not met.
- Vitals: a maker full of its own product was given as the cause of a shortage ("Diesel made but not reaching
  storage: Distillation (stage II) is full of it") while its tanks and the fuel station were full too. A backlog is
  not a cause: it is now one only when something that needs the product is starved of it (a consumer short of it, a
  vehicle out of that fuel). Otherwise the cause is the use ("Used faster than it is made") and the fix more makers.
- Vitals: a supply whose use grew for a while was red while its makers stayed ahead (Electronics, 413 held, made 12
  a month, used 6 and growing 0.2 a month, at 3x). The run-out stretched 24 months of growth over the 180 game months
  it looks ahead at 3x; growth now counts for no longer than the 24 months it was seen over. New scorecard case:
  "Electronics: use grows slowly, makers ahead".
- Vitals: a machine stopped because its next batch does not fit counted as stopped, not as full: the game stops it
  before the buffer reaches its capacity. A backlog (Assembly II full of Electronics) now counts at full rate, and no
  longer brings a false "output full, take its output away" fix or a red Maintenance row. Maintenance depots waiting
  for room in a near-full pool (their output has no buffer to read) count the same way, not as stopped.
- Vitals: a maintenance pool over 90% full was always OK, even with every depot paused. The run-out now comes from
  the depots, so paused depots turn the row red; the 90% rule stays only when there is no depot to read.
- Vitals: each supply shows its run-out in words (`runOutText`), with why its level is held, if it is.
- Vitals Food: paused food markets count as paused (the Food market showed them all working), and the Food market
  count is the markets built, not the settlements. With every market paused, Food is Critical even with full storage.
- Vitals: the Workers row no longer turns red minutes into a new game. Spare workers fall fast while you build, and
  the run-out read that as running out ("0 spare in ~18 min"). Like housing, its run-out now goes no higher than
  yellow; workers missing or held back now still make the row red.
- Vitals: the Power row counted only steam plants, so a base on diesel generators read "generators up to 0 kW if the
  boilers give enough steam". It now adds the diesel generators ("generators up to 2.4 MW (3 Diesel generators, if
  they get Diesel)"), and the peak-over-80% warning counts them too. The Fuel row says "vehicles and diesel generators
  burn" when the generators share the vehicles' fuel, since the game counts both as fuel.
- Vitals: Maintenance was Critical from the first minute of every new game ("build a maintenance depot before they
  break down") while nothing had used any. Buildings live on their own maintenance points (a new one starts at its max
  plus a 180 to 260% boost) and can break down only under 75% of them, so with nothing in the pool the run-out is until
  the first building falls under 75%, at its full monthly cost: a new game's tree harvester at 280 of 96 points is
  52 game months away (Watch at 1x, Critical at 3x). `/maintenance` gives each tier's `monthsToWear` and `wearsFirst`.
- Vitals: steam (and anything else the game cannot store) is no longer judged as a stock: what sits in the pipes
  read "empty in ~8 min" whenever a boiler starved, and lifted the Power row, while the power was met. It is fed
  straight, so it is OK while its makers keep up (95% of the use) and its fuel run-out still shows; steam really
  running short shows at the turbines, which the Power rule judges, and the Steam card takes that level when power
  depends on them ("turbines short of Steam (high) 100% of last month", fix: unpause the boilers). The dashboard reads "fed by pipe" and "24 in
  pipes". In the recorded games steam had shown Critical on 277, 360 and 174 days, all false.
- Vitals: a supply or maintenance stock that held for its 24 game months with every maker making is no longer called
  short from a batch of use (a cargo ship's 210 Diesel refuel) or from growth stretched years ahead at 3x: the run-out
  takes the lower of the use now and its mean over those months, with no growth, and still follows the chain up (a
  shortage upstream still warns). In a recorded normal game this removed every false Critical on Diesel (145),
  Mechanical Parts (115) and Electronics (37); the recorded run-outs warn as before.

## [0.9.4] - 2026-12-25

For Captain of Industry v0.8.9 (Update 4). Needs v0.8.9 or later.

### Fixed

- The Vitals table, the history charts and `/vitals` and `/history` failed on game v0.8.9 ("Field not found:
  UpointsStats.GeneratedTotalStats"): the game changed how it keeps Unity made and spent. Foreman is now built for
  v0.8.9. On a save from before v0.8.9, the Unity history starts again from the update (the game starts the new
  series empty).

## [0.9.3] - 2026-12-12

Alerts: Foreman tells you when something will run out, in real minutes at the speed you play, with a pop-up, a sound
and a Windows notification, before the factory slows down. Its settings are kept in the save and changed on the
dashboard.

### Added

- Dashboard alerts: when a Vitals row turns red (runs out within 30 real minutes, or failing now), a pop-up that stays
  until closed, a sound and a browser notification. Yellow (within 60) shows on the Vitals badge, the tab title and the
  tab icon, with an optional pop-up. Each row has one pop-up at a time: its newest alert replaces it, and back to normal
  closes the red. A level that only the game speed changed says so. The bell in the header lists the alerts; rows can
  be muted or snoozed. Quiet while the game is paused; with several dashboard tabs open, one plays the sound. Alerts
  keep coming while the dashboard tab is in the background behind the game. Sound turns on with any click on the
  dashboard. `docs/dashboard.md` says how to let Windows show the notifications while a game is in front (Windows
  holds them back by default).
- Settings page: every alert setting in one form with one Save button, each explained, with a "How alerts work"
  summary: when a row turns yellow and red, alerts on or off, what a red row does (pop-up, sound, volume,
  notification), which other changes make a pop-up, how soon a row may alert again, and the muted rows. Alerts off
  closes the pop-ups still open; turning them on again says each row that is red at that moment once.
- Mod settings, kept in each save: the 15 settings above, among them `yellowMinutes` (60), `redMinutes` (30) and
  `alertsEnabled`. The same in every browser and for the Foreman Advisor; a new game starts from the defaults, and the
  game's Mods window shows them, each explained, when a new game starts. Red set at or above yellow is swapped and
  said. The vitals route returns the minutes in use as `settings`. New route `settings`: `GET` lists them with their
  defaults and limits, `POST` changes them in a running save (all or nothing, checked like the game's own settings).
  The first route that is not read-only, and it changes only Foreman's own settings, never the factory.
- Charts: a dotted forecast of the next months if the trend keeps going, after a "now" line, on the History charts
  (Vitals and Overview, with a Forecast switch), each food's stock on the Food page and a product's made and used on
  the Products page. History route: `forecast=N` gives each series its next N periods. Foreman Advisor: `live_history`
  says "at this rate" per series.

### Changed

- Vitals: each row says when it runs out, in real minutes at the speed the game really runs (measured over the last
  minute of play). Yellow under 60 minutes, red under 30 (or the save's settings), so red still leaves time to fix it.
  The times come from the trend of the last 24 game months, not last month's numbers. A row that got better in the
  last few months says "checking" instead of warning; one that got worse counts at once. A run-out more than 10 real
  hours away says the row holds. Housing and boiler-only fuels stop at yellow. A pause keeps the measured speed; only
  a speed change or a load measures again.
- Vitals route: rows have `levelNow` (what is happening now) and `runOut`; `level` is the worse of the two. The
  thresholds are `yellowMinutes` and `redMinutes` (were `criticalMinutes` and `watchMinutes`, which were game months).
  New `speed`, `measuredSpeed`, `speedUsed`, `paused` and `settings`. Foods have `monthsLeft` and `realMinutesLeft`
  instead of `minutesLeft`.
- Vitals: the power row is red only while power is short (the last 2 game seconds), then yellow "short N s ago" for the
  rest of the minute; it was red for a whole minute after any dip. The power route has `lastShortSecondsAgo`.
- Vitals: food counts down only by what is eaten beyond what is made: the stock over eaten − made, not the game's
  months of food, which assume nothing more is made (made 65 against 69 eaten with 23 months stored is about 6 hours
  at 1x, not 23 minutes). Made at least as fast as eaten, the row holds; nothing made, the game's months as they are.
- Vitals: a jump for the worse in made − used (maintenance, supplies) counts at once only when the stock fell too; a
  refill that used a lot for a month or two while the stock held no longer gives a short countdown.
- Vitals: in the supplies row, what is only made into another fertilizer is judged by that fertilizer. While
  Fertilizer I holds, organic fertilizer, compost and ammonia still show their stock and run-out ("made into Fertilizer
  I, which holds") but no longer turn the row yellow or red, nor alert. When Fertilizer I itself runs out, its inputs
  count again.
- Vitals: the supplies row is short: each product with its stock and when it runs out, the soonest first
  ("Mechanical Parts 40, empty in ~13 min · Diesel 400, holds").
- Vitals: the health row sums the pollution: "17.44% last month; pollution costs 14.54% (water 8.14, air 4.2,
  vehicles 2.2)".
- Dashboard: the Vitals rows show the run-out line in its colour; the Food page's "lasts" times are real minutes.
- Products: "running out" is in real minutes at the speed the game really runs, with the same yellow and red as
  Vitals (was game minutes with red under 10); hover for the game months.
- Foreman Advisor: the VITALS table shows each row's run-out and names any setting that differs from the default;
  `check_base` gives times left as game months and real minutes at the speed the game runs (before, "min" meant game
  months).
- "Read-only" is now "read-only, except its own settings" in the README, the mod's readme and its description.
- Dashboard: a wrench as the tab icon and the logo (was the framework's default icon and a radar).

### Fixed

- Vitals: food in the food markets was counted twice in each food's stock (the game already includes it in the stored
  total).
- Vitals: with no maintenance depot yet, the maintenance row said "EMPTY"; it now says "build a maintenance depot"
  (still critical).

## [0.9.2] - 2026-12-07

New dashboard pages for water, pollution and food, farm tanks, and faster routes: the mod writes its JSON without
Newtonsoft.Json.

### Changed

- The mod's links include its Mod Hub page.
- Shorter mod description (148 characters), so the Mod Hub and the mod browser show it whole.
- Dashboard: the Map page's header says "by status or type", matching its two color modes.
- Dashboard: the Balancers page and the balancers section on the Overview are gone. They listed each balancer's settings
  without saying whether anything was wrong. The mod's network route still has the balancers, for the Foreman Advisor
  and the Map.
- Dashboard: the Farms table shows each farm's irrigation tank as a bar instead of its soil water, because an empty
  tank is the cause and dry soil only follows; the crop's missing-water warnings stay under it.
- Dashboard: "People" is now "Workers" in the menu and on the population, food, vitals and pollution pages.
- Mod: every route answers faster. The mod writes its JSON with its own writer, whose code a source generator makes at
  build time, instead of Newtonsoft.Json: 6 to 11 times faster to write (the layout route 7.9 ms to 0.85 ms, terrain
  100 ms to 14 ms), straight to the bytes that are sent, so the game no longer converts each answer again. The answers
  are the same. `Newtonsoft.Json.dll` no longer ships with the mod; `THIRD-PARTY-NOTICES.md` credits the code the
  writer uses (Utf8Json, MIT, and Google's double-conversion, BSD-3-Clause).
- Mod: the `version` in `/recipes` and `/recipes/state` changes once with this version, with no change in the data.
- `THIRD-PARTY-NOTICES.md` also lists the packages the dashboard and the advisor are built from, with their licenses.
  It ships in the mod zip (now with Foreman's `LICENSE` too), in `foreman-advisor.mcpb`, and next to the advisor exe
  on each GitHub release.

### Added

- Mod: the farms route has each farm's irrigation tank (`irrigationWater`, `irrigationWaterCapacity`) and fertilizer tank
  (`fertilizer`, `fertilizerCapacity`).
- Dashboard: a Fertilizer column in the Farms table, a bar for the fertilizer in each farm's tank.
- Dashboard: a Water page. It shows the water stock and its flow, the settlement's water need, the groundwater reserves,
  where water comes from and goes, and the waste water the settlement makes, with the health that water pollution costs.
- Dashboard: a Pollution page. It shows the health lost to air, water, vehicle and ship pollution, air and water
  pollution per month over the last year, which buildings and recipes make it, and how much less exhaust pollutes
  through a scrubber than up a smoke stack.
- Dashboard: a Food page. It shows eaten against made for carbs, protein, vitamins and treats, how many people one farm
  feeds with each crop, each food's stock over the last year, each food on the market shelf and in storage, and which
  food counts as what (eaten per 100 people, Unity).
- Mod: every route sends a `Server-Timing` header with the time it took to collect its answer and to write it
  (`collect;dur=1.62, write;dur=0.03`, in milliseconds), shown by the browser's developer tools.

### Fixed

- Research: nodes the game no longer offers but keeps for old saves (Storage, Deconstruction efficiency I and II,
  Heavy oil cracking) are left out, as in the game's research window. They showed as ready to research and counted in
  the "done of total" figure.
- Advisor: the "ready to research" list is sorted by the steps still left, as it says, not by the full cost.

### For developers

- GitHub Actions: every pull request into `develop` or `main` checks the dashboard (lint, types, tests, build, static
  export) and the advisor (tests). A merge into `main` drafts the release with the advisor exe and the Claude Desktop
  bundle.
- `Foreman.Domain` is now `Foreman.Application` (netstandard2.0, no dependencies), the application layer the mod and
  the advisor share: the response models in `Domain/`, the shared logic beside it. A third CI check, Application,
  runs its tests, including one that it references nothing but netstandard.
- The JSON writer: `Foreman.Application/Json/` (`JsonByteWriter`, and `ForemanJson`, whose `[JsonWriterRoots]` list
  names every response type) and the source generator `Foreman.Application.JsonGenerator`. A type it cannot write
  is a build error. `shared/route-cases/` holds one recorded answer per route; the tests check the writer against
  Newtonsoft on each, that the advisor reads each back, and strings, numbers and the source generator's errors.

## [0.9.1] - 2026-12-04

First public preview (Beta). Needs Captain of Industry 0.8.8 (Update 4); verified on 0.8.8d.

### Added

- **Dashboard served by the game** at http://localhost:3073/foreman, after `web_api_start 3073 true` in the game
  console. Nothing else to install. Pages: overview, vital signs and their history, machines (working, starved,
  backed up), products with countdowns to empty, storages, balancers, power, maintenance, Unity, research, people and
  food, farms, ships and imports, wells, world, map and terrain.
- **Vital signs**: ten rows that warn of a death spiral before the game does (power, maintenance, supplies, workers,
  food, health, Unity, housing, needs, waste), each critical, watch or ok by fixed thresholds.
- **Read-only JSON routes** under `/api/v1/mod/foreman/` on the game's own web API, for your own tools: buildings,
  network, ships, maintenance, Unity, alerts, farms, world, wells, layout, population, power (sampled every step),
  research, terrain, vitals, recipes and history.
- **AI advisor (optional)**: an MCP server with 33 tools that answers questions about your running game and plans
  production for your save's research and difficulty. `foreman-advisor.mcpb` for Claude Desktop; `Foreman.Advisor.exe`
  for Claude Code, VS Code, Cursor, LM Studio and other apps (stdio, or `--http` for a local HTTP server).

[Unreleased]: https://github.com/y2k4life/foreman/compare/v0.9.5...develop
[0.9.5]: https://github.com/y2k4life/foreman/compare/v0.9.4...v0.9.5
[0.9.4]: https://github.com/y2k4life/foreman/compare/v0.9.3...v0.9.4
[0.9.3]: https://github.com/y2k4life/foreman/compare/v0.9.2...v0.9.3
[0.9.2]: https://github.com/y2k4life/foreman/compare/v0.9.1...v0.9.2
[0.9.1]: https://github.com/y2k4life/foreman/releases/tag/v0.9.1

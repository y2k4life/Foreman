# The Foreman dashboard

A live view of your factory in the browser, served by the game itself: nothing to install besides the mod.

## Open it

1. Load a save with Foreman.
2. Open the console with the `` ` `` key and type `web_api_start 3073 true` (once; the game remembers it).
3. Go to **http://localhost:3073/foreman** in your browser.

It works on the PC that runs the game only: the game's web server answers only on `localhost`. It reads, never
changes anything, and refreshes on its own every few seconds. If the game stops answering, the pages say so and pick
up again when it is back.

![Overview](images/overview.png)

## How it reads your base

- **Last month by default.** Rates are per game month (1 minute at normal speed). Pages with a period picker also show
  this month, this year, last year or the whole game.
- **Machine states**, as a share of machine time:
  - **Starved**: waiting for input 20% of the time or more.
  - **Backed up**: output full 20% of the time or more.
  - **Cannot work**: no power, workers or maintenance 10% of the time or more.

  Flares, smoke stacks and waste dumps wait for input by design, so they are never "starved".
- **Storages**: full at 95%, low under 15%.
- **Running out**: a product is short only when it falls both last month and over the year. Short in just one of the
  two is uneven (ship loads, harvests and mining come in batches), and a shortfall the stock covers for 10 real hours or
  more is a slow drift, not a countdown. The countdown is in real minutes at the speed the game really runs, as on
  Vitals: yellow under 60, red under 30. When a product's storage is full while its makers wait, the problem is
  delivery (move it), not too few machines.

## The pages

### Overview

What needs attention now: the vital signs, what runs out next with a countdown, machines that are starved or backed
up, and full or empty storages, with the history of the main numbers.

### Vitals

![Vitals history](images/vitals-history.png)

The ten numbers that start a death spiral: power, maintenance, fuel (what the vehicles burn), workers, food, health,
Unity, housing, needs and waste. Each is **Critical**, **Watch** or **OK** from what is happening now and from when it
runs out: a coloured line under the row says "runs out in ~35 min", in real minutes at the speed the game
really runs. Watch under 60 minutes, Critical under 30 (the save's settings, see Alerts), so Critical still leaves time
to fix it. Below them: each food eaten against what is made, health by cause, Unity by source, and charts going back
to the start of the save, to see whether something is getting worse and since when.

Power, maintenance, fuel and food are read as a supply chain, one link repeated upstream:

> **demand ← providers ← supplies**, and each supply is the next demand.

```
Power 880 kW (demand) ← Diesel generators (providers) ← Diesel (supply)
  Diesel (demand) ← Basic distiller (provider) ← Crude oil, Coal (supplies)
    Crude oil (demand) ← oil pump, ships (providers) ← ...
```

Each row shows the first link in full: what is needed against what is made, each provider with its own state ("working",
"0 of 2 working, 2 switched off", "idle: stock full"), and under **Runs on** what it runs on. A supply in trouble opens
a block that says, in this order: **why** ("Farm (Potato) out of water", "Assembly III starved on Steel", "Diesel made
but not reaching storage"), the numbers (make, use, short, stock), where it **comes from** (the next link), what stops
**if it runs out**, and the one **fix**. Food goes by food group, as the game feeds people: a food running short only
matters when its whole group does. A maker full of the very product it makes is idle while that product holds; while
it runs short it is a transport problem, and the fix is a storage by the buildings that need it with its keep-full
slider raised, so trucks bring it.

A run-out comes from what the makers can make now, not only from the trend. A stock that held for 6 months or more
with every maker making **holds**, so a ship's batch or a slow rise in use does not count against it. Steam and other
products the game cannot store are **fed by pipe**: the card shows what is in the pipes, and goes red only when the
turbines are short of it. With no maintenance in a pool (a new game before its first depot), buildings live on their
own maintenance points, so the run-out is until the first one falls under 75% of them, where breakdowns start.

### Alerts

When a Vitals row gets worse while the dashboard is open in your browser, you hear about it, even with the game in
front:

![Vitals with a red pop-up and the bell's list](images/vitals.png)

- **Red**: a pop-up that stays until you close it, two short tones and a browser notification. The same row sounds
  again at most every 5 play minutes.
- **Yellow**: the Vitals badge in the sidebar, the count in the tab title and a dot on the tab icon.
- **The speed**: when changing the game speed alone moves a row (the same stock lasts fewer real minutes at 3x), the
  pop-up says so, without sound.
- **Back to normal**: a quiet pop-up once a row has stayed better for 2 play minutes; it replaces the row's red one.

Each row has one pop-up at a time: its newest alert replaces the one still open, so they do not pile up while you
play.

The bell in the header lists these alerts, newest first; its number is the ones you have not seen. Each Vitals row
can be muted or snoozed for 10, 30 or 60 play minutes. Nothing alerts while the game is paused. On first opening, rows
that are already red show without sound: only changes after that alert.

Browsers play sound only after one click on the page each time it loads (any click on the dashboard does it), and
show notifications after one allow: **Settings → This browser → Turn on sound and notifications**, then **Test**.
With several dashboard tabs open, one of them plays the sound; all show the same pop-ups. The alert list (the bell)
is kept in your browser.

The **Settings** page starts with one choice, **How much do you want to hear?**: **Calm** (Watch 30 and Critical 15
minutes, fewer pop-ups, the same row again after 15 minutes), **Normal** (the defaults) or **Strict** (120 and 60,
a pop-up for every Watch, again after 3 minutes). Under it, **With these settings, now** shows which Vitals rows
would alert with those numbers before you save, and greys the ones they take off the list. Volume, muted rows and
the on/off switches are yours: a preset leaves them alone.

Watch and Critical are real minutes: a clock on your desk. Under each, the page says what that is in the game's
calendar at the speed the game really runs (at a true 1× one game day is 2 seconds and one game month one minute;
a big base can run slower than the speed button), with a table of a day, a month and a year in real time.

Every alert setting is kept in the save, in Foreman's mod settings, and explained on the **Settings** page: when a row
turns yellow (60 real minutes by default) and red (30), whether alerts come at all, what a red row does (pop-up,
sound, volume, notification), which other changes make a pop-up, how often a row may alert again, and the muted
rows. Change them there at any time and press **Save**: the same in every browser and for the Foreman Advisor. A new
game starts from the defaults; the game's own **Mods** window shows them when a new game starts. With alerts off, no
browser gives pop-ups, sound or notifications for that save; the Vitals rows still turn yellow and red.

![Settings](images/settings.png)

Windows turns on Do not disturb by itself while you play a game or use an app full screen: the notification then goes
quietly to the notification centre instead of popping up (the sound still plays). To see it over the game, open
Windows **Settings → System → Notifications → Turn on do not disturb automatically** and untick **When playing a
game** and **When using an app in full-screen mode**.

### Map

![Map](images/map.png)

Your buildings, belts and pipes from above. Color by **status** or by **type**. In status colours a working building
is faint and only the ones in trouble are bright (starved, output full, cannot work), and storages have their own
colours (violet full, pink low), so each colour means one thing. A corner mark says the same without colour (**!** cannot work, **↓** starved, **■**
output full). Zoom in and each box shows the game's icon for what it is (a machine's building, a storage's product);
closer still, its name.
Search by building id or name (including names you gave in game), zoom with Ctrl + wheel or the **+** / **−** buttons
in the map's corner (the third button fits the whole base, as on the World map), and click a building for its details. **Light them on the map** under **Need a look** lights the buildings in trouble.

**Show on map** on a Vitals card (next to why it is in trouble: "Diesel generator (1 of 2) paused") opens the map
with those buildings lit in the card's colour and the rest of the base faded. A banner keeps what the card said, so
there is no need to go back to remember why. Under it, the card's chain (Crude oil › Distillation (stage II) ›
Diesel › Diesel generator): click a step to light its buildings; **starts here** marks where the shortage begins.
The list beside the map gives each building's own state; point at one to find it, click to centre on it. **Exit**
returns to the usual colours, **Vitals** (or the browser's Back) to the card. A link to `/foreman/map?select=<id>`
centres the map on one building.

**Terrain** (off at first, remembered in your browser) draws the ground under the base: land (lighter is higher),
sea depth (light blue is shallow, the cheap place to cross) or one ore (stronger pink holds more), with the mine tower
areas outlined. Turning it on shows the whole map; **Whole map** and **Fit** switch between it and the base. Under the
map, the ore on the map, or with an ore picked its richest cells: click one to see it on the map. The game reads the
terrain once a minute at most, and the first read can pause the game for a moment, so it is read only while on. It is
off on a map opened from Vitals. The old Terrain page (`/foreman/terrain`) opens the map with the terrain on.

### Storages

Storages grouped by what they hold, one row per product as Machines has one per building and recipe: how many, their
total fill, and how many are Full, Empty or Low (an empty one among full ones still shows). Click the storage kind for
the group's panel: the totals, the tier mix, their belts' combined port limit, and each storage with its fill, what
feeds it and what it feeds (click one to open it), with a **Map** pin; storages that no belt or pipe reaches show as
trucks only.

Click a storage in the group for its own panel: fill, the most its belts or pipes can bring in a minute (400 for tier I up to
3,600 for tier IV, however many belts feed it), its power (only while moving goods; none for fluids), its share of
the product's stock, what feeds it and what it feeds (click one to open it), the product's whole stock over the last
12 months (the game keeps no history per storage) and **Show on map**. A product's panel lists where it is
**Stored in**, emptiest first.

### Machines

![Machines](images/machines.png)

Machine time per building and recipe: working, starved, backed up, cannot work. The total at the top weighs each
group by its number of running machines.

The search box finds a building or what it makes, and forgives how you type: `coper` finds Copper, `cp2` or
`cp ii` Construction Parts II (every table's search works this way).

Click a building's name for its panel: how its time went; what the group costs to run (power, workers and maintenance,
for the buildings running); a bar for each of the last 12 months (or years), split into worked, output full, missing
input and cannot work, like the game's productivity window; the products it makes and uses, each with the group's rate
as it ran and at full speed; and each building with its state, a strip of its months and a **Map** link. Click a
building to see its own months in the chart (✕ goes back to the average); **Show N on map** lights them all on the map. A product in the panel opens in the same
panel, and so does a machine in a product's "Made by / Used by". The trail at the top shows how you got there: ← goes
back one step, any name in it jumps back. The product flyout on Products and Vitals is the same panel.

The open panel is part of the page's address (`?panel=`, e.g. `/machines?panel=product:Product_Copper`), so the
browser's Back goes back one step like ←, and a bookmark, a reload or a link opens it again. On the map, a building's
details link to its panel, and what it makes or stores to the product; a **Map** link inside the panel closes it.

### Products

![Products](images/products.png)

Every product: stock, made, used and net, and how long the stock lasts when it falls, in real minutes at the speed the
game really runs (hover for the game months). The countdown follows the trend of the last game months when there is
one, so a dip that is already recovering doesn't raise an alarm. A product's chart shows the next 6 months dotted, if
its trend keeps going; so does the Food page's stock chart, and the History charts on Vitals and the Overview.

### Power

Grid capacity, demand and use, and the short drops the game's monthly numbers hide. Each power plant with its shafts,
turbines, generators, boilers and auto-balance, and a verdict per plant. A plant that burns by-products whenever they
arrive is judged by whether its turbines keep getting steam, not by its fuel gaps.

### Research

What is being researched, the queue, the labs and their speed, and what is left to unlock.

### People

Population, housing and the homeless, free and missing workers, workers by building, and food stock per settlement.

### Farms

Each farm's crop, time to harvest, water and fertility, and whether the stock lasts until the next harvest.

### Ships

Cargo ships, cargo depots, mines and oil rigs on the world map, and whether imports keep up: deliveries are limited by
the ships' round trips and by what the mines make, and the island's storage has to last between two deliveries. Also
what one more ship would change.

### World

The main ship, map locations, enemies (your battle score against theirs) and what repairs cost. The game's battle
score assumes a full hull, so World takes the damage off (about 1 point per 20 HP missing) and says **Repair first**
when a full hull would change the verdict. It shows only what the game's own world map shows, so nothing is given
away before you explore: a site once explored or scanned by radar, an enemy once the game knows it.

The **map** at the top is laid out like the game's world map, so a location is easy to find in both: each revealed
location where the game draws it, the routes between them and your ship. Its icon is what the game's pin shows
(home, oil rig, mine, wreck, settlement, enemy, treasure, or **?** while unexplored; an explored mine or oil rig shows
the game's icon of what it gives), its colour the state: green
repaired, orange to repair, an enemy by the battle verdict. Click a location and its card opens beside the map, as on
the Map page: the enemy and your odds first, then the site and what its repair costs, then the round trip and fuel. Each location carries its name when there is room for it (zoom in
for the rest), a dashed ring marks where your ship is, and the legend under the card says what the icons and colours
mean. A row's **Map** link in the table below brings the map up with that location picked. Drag to pan; Ctrl + scroll or the
buttons to zoom (a plain scroll moves the page).

![World map](images/world.png)

## Your own tools

Every number on these pages comes from read-only JSON routes under `http://localhost:3073/api/v1/mod/foreman/`.
Anything that can read JSON can use them.

Foreman: Know What Breaks Next
==============================

Your factory starts heading for a death spiral long before the game sounds the alarm. Foreman watches every
machine, stockpile and power plant, and tells you what runs out next, why, and what to build to fix it.

Get started
===========
1. Put this folder in your Captain of Industry Mods folder (default %APPDATA%/Captain of Industry/Mods), so you
   have Mods/Foreman/manifest.json. The folder name must stay "Foreman".
2. Start or load a game with the Foreman mod. It can be added to an existing save and removed again.
3. Open the console with the ` key and type:   web_api_start 3073 true
   Once is enough: the game then starts its web server by itself in every game.
4. Open the Foreman dashboard in your browser:   http://localhost:3073/foreman
   The game serves it while it runs, so there is nothing else to install or start. Keep it open on a second
   monitor; it updates by itself. It opens on the computer running the game only.

If something goes wrong, look in %APPDATA%/Captain of Industry/Logs (lines starting with "Foreman:").

What it tells you
=================
- Is my base healthy? Ten vital signs (power, maintenance, supplies, workers, food, health, Unity, housing, needs,
  waste), each OK, watch or critical.
- What runs out next? A countdown for every product that is shrinking.
- Which machines are wasting time? Starved, backed up or unable to work, worst first.
- Is it getting worse? History back to the start of the save.
- How many do I need? Plans that use your save's research and difficulty, with the fewest buildings.
- Plus power plants and their short dips, food and farms, cargo ships, wells, research and the map.

Ask questions in plain English (optional)
=========================================
If you use an AI app on your computer (Claude Desktop, Claude Code, VS Code, Cursor, LM Studio, ...), the Foreman
advisor lets it answer questions like "check my base" from your running game. Download and setup:
https://github.com/y2k4life/foreman

Safe to use
===========
Read-only, except its own settings: Foreman changes nothing in your factory; the only thing it writes is its own
settings, which the game keeps in the save. It only adds pages to the game's own web server, which
accepts connections from this computer only, and it opens no internet connections.

For tinkerers
=============
Every number comes from read-only JSON routes on the game's web server (port 3073); /routes lists them all:
  /api/v1/mod/foreman/buildings   machines grouped by building and recipe, states and productivity
  /api/v1/mod/foreman/network     buildings with what their belts and pipes connect to, storage contents, balancers
  /api/v1/mod/foreman/ships       cargo ships, cargo depots, world map mines and oil rigs
  /api/v1/mod/foreman/maintenance maintenance needed against produced, depots, biggest users
  /api/v1/mod/foreman/unity       Unity balance, income and spending
  /api/v1/mod/foreman/alerts      the game's active notifications
  /api/v1/mod/foreman/farms       crop farms: crops, growth, water, fertility, rotation, yield per year
  /api/v1/mod/foreman/world       main ship, world map locations, enemies, repair costs
  /api/v1/mod/foreman/wells       groundwater and crude oil reserves under the pumps, each pump's draw, rain refill, weather
  /api/v1/mod/foreman/layout      building footprints on the map (tiles, height, rotation, recipes) and belt, pipe and
                          molten channel paths; optional ?minX=&minY=&maxX=&maxY= keeps one area
  /api/v1/mod/foreman/population  people, homeless, housing, free or missing workers, workers by building type,
                          per settlement food stock, consumption per food and needs met
  /api/v1/mod/foreman/power       grid capacity, demand and use, producers and consumers, shafts with turbines and
                          generators, boilers; sampled every sim step, ?seconds=N (max 600) for short dips,
                          &series=true for one row per second
  /api/v1/mod/foreman/research    current research, queue, labs, every node with state, cost and parents (?nodes=false
                          leaves the nodes out)
  /api/v1/mod/foreman/terrain     the map summed over ?cell= tile cells: land/sea, height, sea depth, ore within ?depth=
                          tiles, mine tower areas (cached 60 s)
  /api/v1/mod/foreman/vitals      the death-spiral check: ten fixed rows (power, maintenance, supplies, workers, food,
                          health, Unity, housing, needs, waste), each critical / watch / ok from what happens
                          now and when it runs out in real minutes (yellow under 60, red under 30 by
                          default, see Settings below), a verdict, every food eaten against average production, health by
                          cause and Unity by source
  /api/v1/mod/foreman/recipes     the game data itself: products, buildings, every recipe per building (per cycle and
                          per minute), farm crops, animal farms, settlement needs per 100 people, the research
                          tree; built once per game, 'version' changes only when the data does
  /api/v1/mod/foreman/recipes/state  buildings, recipes and crops unlocked now, and the multipliers in effect (difficulty,
                          edicts, research) for maintenance, farms, food, housing, Unity, costs and more
  /api/v1/mod/foreman/history     the death-spiral numbers over time, from the statistics the game records (back to the
                          start of the save): electricity, maintenance per tier, Unity, health, people, needs
                          met; ?range=days|months|years, ?count= values per series
  /api/v1/mod/foreman/settings    Foreman's settings for this save (below)

Settings (saved in each save; set in the game's Mods window when a new game starts, changed later on the
dashboard's Settings page or with POST /api/v1/mod/foreman/settings):
  yellowMinutes   60   a Vitals row turns yellow when it runs out within this many real minutes
  redMinutes      30   ... and red within this many (keep it below yellowMinutes)
  alertsEnabled   on   dashboard pop-ups, sound and browser notifications
  and how alerts reach you: redPopup, redSound, volumePercent (60), redNotification, yellowPopup (off),
  speedPopup, recoveredPopup, gameAlertSound (off), quietWhenPaused, repeatMinutes (5), recoverMinutes (2),
  mutedRows; each explained in the game's Mods window and on the dashboard's Settings page

Any program on this computer can read them: a browser, a spreadsheet, scripts.

Source and license (MIT): https://github.com/y2k4life/foreman
Foreman is a fan-made mod, not affiliated with or endorsed by MaFi Games.

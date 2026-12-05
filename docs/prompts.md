# What to ask the Foreman advisor

Questions to try once the advisor is set up in your AI app (see
[Ask questions in plain English](../README.md#ask-questions-in-plain-english-optional)). Ask in your own words: these
are only examples. The game must be running with the mod and `web_api_start 3073 true`.

The names in brackets are the advisor tools that answer each question. You don't need to type them: the AI app picks
the tools itself. They help if you want to point it at one.

## Death spiral and overall health

- "Check my base." (`check_base`)
- "Is anything about to cause a death spiral?" (`check_base`)
- "Check my settlement: food, health and Unity." (`check_settlement`)
- "Why did my health drop?" (`check_settlement`, `live_population`)
- "How much is pollution costing me in health?" (`check_settlement`)
- "Is my maintenance keeping up?" (`live_maintenance`)
- "Is my base getting worse? Since when?" (`live_history`)
- "When did my health start falling, and what changed then?" (`live_history`, `check_settlement`)
- "Show my power made against used over the last 12 months." (`live_history`)
- "Has my maintenance ever kept up since I built the second depot?" (`live_history`)

## Food and farms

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

## What's going wrong right now

- "Why is my steel line starving?" (`live_flow`, `live_sources`)
- "What alerts and notifications do I have?" (`live_alerts`)
- "Which machines are idle or missing inputs?" (`live_buildings`)
- "Is anything backing up or full?" (`live_storages`)
- "Are my balancers set up right for the iron smelters?" (`live_balancers`)
- "Why can't I use a flat sorter on wheat?" (`get_product`: wheat is loose, it needs the U-shape sorter)

## Power

- "Is my power keeping up, including short dips?" (`live_power`)
- "Why are my oil boilers idle?" (`live_power`, `live_flow`)
- "Which shafts have turbines but no generators?" (`live_power`)
- "Watch my power for 5 minutes and tell me the worst dip." (`live_power` over 300 seconds)

## Supply and demand

- "Am I making enough diesel for what I actually burn?" (`live_products`, `live_trend`)
- "When does my ammonia run out at this rate?" (`live_trend`)
- "Where does my copper come from and where does it go?" (`live_sources`, `live_flow`)
- "Is my Unity going up or down, and why?" (`live_unity`)
- "What do my settlements need that they're not getting?" (`settlement_needs`, `check_settlement`)
- "Do I have enough people and housing for what I'm about to build?" (`live_population`, `check_capacity`)

## Planning

- "What's the fewest buildings to make 20 construction parts per minute?" (`plan_production`)
- "Plan a glass line, but I already have sand." (`plan_production` with `stopAt`)
- "Can 2 blast furnaces and 1 caster keep up with my current iron ore?" (`check_capacity`)
- "What do I need to research to get plastic, and how long will it take?" (`research_path`, `live_research`)
- "What should I research next?" (`live_research`)
- "What makes electronics, and which recipe is cheapest?" (`get_product`, `get_recipe`)
- "What does a rotary kiln cost to build and run?" (`get_building`)
- "Plan a plastic line for later, with recipes I haven't researched yet." (`plan_production` with `anyRecipe`)
- "Plan steel, but use the arc furnace instead of the blast furnace." (`plan_production` with `choices`)
- "Find everything with sulfur in it." (`search`)

## Ships, world map and terrain

- "Are my cargo ships bringing in enough to keep up?" (`live_ships`, `check_imports`)
- "Can my main ship beat the next enemy?" (`live_world`)
- "What can I unlock or repair on the world map, and what does it cost?" (`live_world`)
- "How long do my groundwater and oil reserves last?" (`live_wells`)
- "Which island has the most copper, and what's the cheapest way to reach it?" (`live_terrain`)

## Layout and space

- "Map everything within 40 tiles of my steel plant." (`live_layout` with `aroundId`)
- "Which belts in this area are the longest or zigzag the most?" (`live_layout`)
- "Are any assemblies far from the storages that feed them?" (`live_layout`, `live_flow`)
- "Where is there open ground next to the steel plant for three rows of assemblies?" (`live_layout`)

## When something seems off

- "Can you see my game?" (`live_status`: whether the game and its web server answer)
- "I added a mod. Read the game data again." (`reload_data`)

## Broader questions

- "What's the biggest bottleneck holding back my next tier?"
- "I'm about to build X. What else will it need?"
- "What should I build next?"

# Route cases

One answer per Foreman route, used by the tests of the Foreman JSON writer: each case is read into its response class
and written with both the Foreman writer and Newtonsoft, which must give the same values in the same order.

- Trimmed from real answers of a running game: every list keeps its first 3 items, plus later items that bring a
  property the kept ones lack. They test the writer, not the game, so ids and indexes do not line up.
- No player text: every `title` (a building's custom name) and alert `about` is replaced with `Building <n>`.
  one node in `network.json` has a made-up name with characters that need escaping (quote, backslash, tab, a control
  character, emoji, U+2028, accented and CJK letters).
- `alerts.json` is made up: no alert was showing when the answers were taken.
- `vitals_inputs.json` is made up from numbers seen in game (the Maintenance I chain up to Iron, a rain-fed food, Coal
  dug by excavators): the route was added after the answers were taken.
- `buildings_detail_true.json`: the first machine's `months` and `years` are made up (added with the route change).
- `network.json`: the first node and the first link end it sends to are marked `built: false` by hand (added with the
  route change: placed, not built yet).
- `world.json`: locations 22 (unexplored, enemy known), 23 (unexplored, not scanned: no site, no loot) and 24 (hidden: id and
  state only) are made up for the rule that the route shows only what the game's world map shows.
- `settings.json` is made up from `config.json` (all 15 settings, `redMinutes` and `mutedRows` changed) plus a decimal setting (`zScale`) Foreman does
  not have, so every kind is covered.

File names follow the route and its query: `power_seconds_120_series_true.json` is
`/api/v1/mod/foreman/power?seconds=120&series=true`.

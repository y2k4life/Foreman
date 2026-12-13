# Foreman

![Foreman](docs/images/foreman.jpg)

**Your factory starts heading for a death spiral long before the game sounds the alarm. Foreman watches every
machine, stockpile and power plant, and tells you what runs out next, why, and what to build to fix it.**

Foreman is a mod for [Captain of Industry](https://www.captain-of-industry.com/). It adds a live page you open in
your browser, next to the game, and, if you use an AI assistant, lets you ask about your factory in plain English.

**[Get it on the Captain of Industry Mod Hub](https://coigame.com/Mod/1322)**

> **Early version (0.9).** Foreman grows with the game: it covers the early and middle game today; nuclear power,
> rockets and space come later. Ideas and bug reports are welcome in [Issues](https://github.com/y2k4life/foreman/issues).

## What it tells you

- **Is my base healthy?** Ten vital signs (power, maintenance, supplies, workers, food, health, Unity, housing,
  needs, waste), each OK, watch or critical, with when it runs out in real minutes at the speed you play.
- **Will I see trouble coming?** A pop-up, a sound and a Windows notification when a vital sign turns red, while you play in
  full screen. You choose when (30 real minutes left by default) and how, on the dashboard's Settings page.
- **What runs out next?** A countdown for every product that is shrinking.
- **Which machines are wasting time?** Starved, backed up or unable to work, worst first.
- **Is it getting worse?** History back to the start of the save: power, maintenance, Unity, workers.
- **How many do I need?** Plans that use your save's research and difficulty, with the fewest buildings that keep up.
- Plus power plants and their short dips, food and farms, cargo ships, wells, research and the map.

## Get started

1. Install the Foreman mod: from the [Mod Hub](https://coigame.com/Mod/1322) (or the in-game mod browser), or download `Foreman_<version>.zip` from
   [Releases](https://github.com/y2k4life/foreman/releases) and extract it into
   `%APPDATA%\Captain of Industry\Mods`, so you have `Mods\Foreman\manifest.json`.
2. Load a game with the mod, open the console with the `` ` `` key and type:
   ```
   web_api_start 3073 true
   ```
   You only do this once: the game then starts its web server by itself in every game.
3. Open **http://localhost:3073/foreman** in your browser.

That's it: nothing else to install. Keep it on a second monitor; it updates by itself. It opens on the computer that runs the game only (the game's web server accepts no other computers).

## Ask questions in plain English (optional)

Foreman also comes as an **advisor** that your AI app can use: ask "check my base", "why is my steel line slow?" or
"how many farms do I need for 300 more people?" and it answers from your running game.

It works with AI apps that run on your computer: Claude Desktop, Claude Code, VS Code, Cursor, LM Studio and others
that support local MCP servers. AI chat in a web browser cannot reach your computer, so it does not work there.

The game must be running with the mod and the web server on (steps 1 and 2 above).

Not sure what to ask? See [what to ask the advisor](docs/prompts.md): examples for the vital signs, food and farms,
power, production plans, ships and the map.

### Claude Desktop

1. Download `foreman-advisor.mcpb` from [Releases](https://github.com/y2k4life/foreman/releases).
2. Open it with Claude Desktop to show the install dialog. Or, in Claude Desktop: **Settings** > **Desktop app** >
   **Manage** next to **Extensions** > **Advanced settings** > **Extension Developer** > **Install Extension...**,
   and pick the file.
3. Leave **Game web API port** at 3073 (unless you gave `web_api_start` another port) and enable the extension.

### Other apps

Download `Foreman.Advisor.exe` from [Releases](https://github.com/y2k4life/foreman/releases) and put it in a
folder of your choice. The steps below use `C:\Games\Foreman\Foreman.Advisor.exe`; use your own path. It needs no
installation and nothing else (.NET is inside).

**Claude Code**: in a terminal:
```
claude mcp add --scope user foreman -- "C:\Games\Foreman\Foreman.Advisor.exe"
```
`--scope user` makes it available in every folder. Check it with `/mcp` inside Claude Code or `claude mcp list`.

**VS Code (GitHub Copilot)**: run **MCP: Add Server** from the Command Palette, choose **Command (stdio)**, enter the
path to the exe, use `foreman` as the server ID, then choose **Global** > **Copilot Global**. Or add it to
`%USERPROFILE%\.copilot\mcp-config.json` yourself:
```json
{
  "mcpServers": {
    "foreman": {
      "type": "stdio",
      "command": "C:\\Games\\Foreman\\Foreman.Advisor.exe",
      "tools": ["*"]
    }
  }
}
```
Accept the trust request when VS Code starts the server.

**Cursor**: add it to `%USERPROFILE%\.cursor\mcp.json` (create the file if it does not exist):
```json
{
  "mcpServers": {
    "foreman": {
      "type": "stdio",
      "command": "C:\\Games\\Foreman\\Foreman.Advisor.exe"
    }
  }
}
```

**LM Studio** (0.3.17 or later): in the **Program** tab on the right, choose **Install** > **Edit mcp.json** and add
the same `foreman` entry as for Cursor inside `mcpServers`. Use a model that supports tool use.

**Any other app**: most use the same `mcpServers` entry as Cursor. If a file already has other servers, add
`"foreman": {...}` next to them inside `mcpServers` rather than replacing the file. In JSON, every `\` in the path is
written `\\`.

### Run it yourself (HTTP)

Some apps connect to a server by URL instead of starting it. Run:
```
C:\Games\Foreman\Foreman.Advisor.exe --http
```
It listens on `http://localhost:3074/mcp` (only this computer can connect) and shows a line for every question it
answers. Add that URL to your app as an HTTP MCP server, for example in Claude Code:
```
claude mcp add --scope user --transport http foreman http://localhost:3074/mcp
```
`--http 4000` uses another port. If the game's web server is not on 3073, set `COI_WEB_API_PORT` before starting it.

## Safe to use

- **Read-only, except its own settings.** Foreman changes nothing in your factory. The only thing it writes is its
  own settings (when a Vitals row turns yellow or red, and how alerts reach you), which the game keeps in the save. Add it to
  or remove it from any save.
- **Stays on your computer.** The mod only adds pages to the game's own web server (read-only, except its settings), which accepts
  connections from this computer only. Foreman opens no internet connections. The advisor talks only to the game
  and to the AI app that started it; what your AI app does with the answers is up to that app.
- **Light.** The pages are plain files served on the game's network thread, and the numbers are read between
  simulation steps.

## For tinkerers

Every number Foreman shows comes from read-only JSON routes under
`http://localhost:3073/api/v1/mod/foreman/` (the game's `/routes` lists them all), so you can build your own tools,
spreadsheets or overlays on top.

## License

MIT, see [LICENSE](LICENSE). Foreman is a fan-made mod, not affiliated with or endorsed by MaFi Games.

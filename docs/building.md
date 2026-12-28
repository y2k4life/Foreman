# Building Foreman

How to build the mod, the dashboard and the AI advisor from source. Players don't need this: they install the mod zip
from the Mod Hub or the [releases](https://github.com/y2k4life/foreman/releases).

## What you need

| For | Needs |
|---|---|
| The mod | Windows, Captain of Industry installed (the build references the game's own DLLs), and Visual Studio 2026 or its Build Tools with the .NET desktop workload, for MSBuild and .NET Framework 4.8 |
| The dashboard | Node.js 22 or newer |
| The advisor | The .NET 10 SDK |

The repository:

| Folder | What it is |
|---|---|
| `Foreman/` | `Foreman.sln`: the mod (`src/Foreman`), the application layer the two share (`src/Foreman.Application`: the response models in `Domain/` and shared logic), the advisor (`src/Foreman.Advisor`), and the tests of each (`test/`) |
| `Foreman.Dashboard/` | The dashboard (Next.js) |
| `shared/` | Test cases both the advisor and the dashboard run |
| `artifacts/` | Build output for releases (not in git) |

## Build order

The mod zip contains the dashboard, so build the dashboard first:

1. Dashboard: `npm run export` writes `Foreman.Dashboard/out/`.
2. Mod: the build embeds `out/` in `Foreman.dll`, one resource per file, and the mod serves it from there (nothing is
   read from disk). Without it a Release build fails; a Debug build warns and the mod runs without the dashboard.
3. Advisor: on its own, any time.

## The dashboard

In `Foreman.Dashboard`:

```
npm ci
npm run export
```

`out/` is a static site (no server) with paths under `/foreman`. In game the mod serves it at
http://localhost:3073/foreman.

To work on the dashboard, run the development server instead:

```
npm run dev
```

It opens at http://localhost:3000 and reaches the game through its own proxy (game running, `web_api_start 3073 true`
in the game console). Without the game, `COI_MOCK=1` serves demo data:

```
set COI_MOCK=1
npm run dev
```

(PowerShell: `$env:COI_MOCK = "1"`.)

Checks, the same ones CI runs: `npm run lint`, `npx next typegen`, `npx tsc --noEmit`, `npm test`, `npm run build`.

## The mod

Build with Visual Studio's MSBuild, not `dotnet build`: the mod targets .NET Framework 4.8 against the game's
DLLs. In `Foreman`, from a Developer Command Prompt (or give MSBuild's full path):

```
msbuild Foreman.sln -restore -p:Configuration=Release
```

Or open `Foreman.sln` in Visual Studio and build Release.

Each build:

- copies the mod into the game's mods folder, `%APPDATA%\Captain of Industry\Mods\Foreman`, ready to play;
- in Release, also writes the release zip `artifacts/Foreman_<version>.zip` (version from
  `src/Foreman/manifest.json`).

### Paths

Two MSBuild properties, read from an environment variable of the same name or `-p:NAME=...`:

| Property | Default | What it is |
|---|---|---|
| `COI_ROOT` | `C:\Program Files (x86)\Steam\steamapps\common\Captain of Industry` | The game folder, for its DLLs |
| `COI_MODS` | `%APPDATA%\Captain of Industry\Mods` | Where the build puts the mod |

If the game is installed elsewhere:

```
msbuild Foreman.sln -restore -p:Configuration=Release -p:COI_ROOT="D:\Games\Captain of Industry"
```

### Testing in game: restart the game

The game loads each mod once and keeps it until it exits, even after a save is closed. **After every build, quit the
game and start it again**, or you are still testing the old build. Then load a save with Foreman,
`web_api_start 3073 true` in the console, and check http://localhost:3073/foreman or a route such as
http://localhost:3073/api/v1/mod/foreman/vitals.

## The advisor

In `Foreman`:

```
dotnet build src/Foreman.Advisor -c Release
dotnet test test/Foreman.Advisor.Tests
dotnet test test/Foreman.Application.Tests
```

An AI app that runs the advisor locks its exe: turn the server off in the app before building, and on again after.

The single-file exe for players (no .NET install needed), in `src/Foreman.Advisor`:

```
dotnet publish -c Release -r win-x64 -o ../../../artifacts/advisor
```

Then the Claude Desktop bundle, in `Foreman`:

```
node mcpb/pack.mjs
```

writes `artifacts/foreman-advisor.mcpb` (it reads the tool list from the exe, so publish first).

## Releasing

Branches: `main` holds released code, `develop` collects finished work, each change is a `feature/...` branch with a
pull request into `develop`. Pull requests need the Dashboard, Advisor and Application checks to pass.

1. Set the same version in `Foreman/src/Foreman/manifest.json`, `Foreman/mcpb/manifest.json` and `<Version>` in
   `Foreman/src/Foreman.Advisor/Foreman.Advisor.csproj` (the release workflow stops if they differ). Versions are
   `0.9.x`; the game compares each part as a number, so 0.9.10 is newer than 0.9.9.
2. In `CHANGELOG.md`, turn `[Unreleased]` into the version and date. That section becomes the release notes (the
   release workflow stops if it is missing; `pwsh .github/scripts/changelog-section.ps1 <version>` shows them). The
   Mod Hub has its own changelog box: paste the player-facing points there when you upload.
3. Merge `develop` into `main` with a pull request. GitHub Actions builds the exe and the `.mcpb` and drafts the
   release (a pre-release while 0.x): the files table, the version's changelog section, then the merged pull requests.
4. Build the dashboard and the mod locally (above), test in game, and attach `artifacts/Foreman_<version>.zip` to the
   draft. CI cannot build the mod: the game's DLLs are not in the repository.
5. Publish the draft, and upload the same zip to the Mod Hub.

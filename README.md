# Cogas

![Cogas](Assets/banner.png)

**Cogas** (*common gaming software*) is one library for every store. It collects the games already installed on this PC across **Steam, Epic, GOG, Ubisoft Connect, Battle.net, EA and the Microsoft Store** — plus anything you point it at yourself — into a single library, and launches every one of them through its own platform. It also searches every storefront at once, compares prices, tracks a wishlist, and shows critic scores on the cover art.

Built with **Avalonia UI** and **C#**.

![The unified library: 928 games, 84 installed, critic scores on the cover art](Assets/library.png)

## Features

- **Unified library** — scans every launcher's local installs (registry, Valve KeyValues manifests, Epic `.item` files, Game Pass folders, MSIX packages) and shows one cover grid. A game owned on several stores merges into a single entry carrying each platform's mark.
- **Big Picture** — a full-screen, console-style home screen for the couch (**F11**, the Big Picture button, or launch with `--big-picture`), in three looks chosen in Settings: the PlayStation 5 home screen, the Xbox 360's 2005 Blades, or the PlayStation 3's XMB with its drifting wave. Steam hero art and logos, Xbox key art for Store games, and each game's own exe icon where no store has art. Browse by store, collection, genre or what is not yet installed; type to search; open a game's details; sort by recent, A to Z or most played. Works with keyboard, mouse or an Xbox-style controller, and shows what is playing with a live timer.
- **One-click launch** — each game starts through its native platform (`steam://`, `com.epicgames.launcher://`, `uplay://`, GOG Galaxy, Battle.net, `origin2://`, `shell:AppsFolder` for Store games).
- **Microsoft Store & Xbox Game Pass** — Game Pass installs are read from their `MicrosoftGame.config`, and every other MSIX package is classified against Microsoft's own storefront catalog, which is the only reliable way to tell a Store *game* from a Store *app*.
- **Critic scores** — Metacritic aggregates on the cover art and in the detail pane, from Steam where it has them and Wikidata where it does not. No key required; an optional [RAWG](https://rawg.io) key widens coverage further.
- **Guides** — write down how you got past the part you were stuck on, with pictures, and read it back like a small reference book: an outline, an index built from your tags and marked terms, search, links between entries and a list of what refers to each. Guides are plain folders of Markdown and 720p pictures in a vault you place yourself (see [docs/guide-format.md](docs/guide-format.md)); the game that is running is offered first.
- **Storage** — how much room installed games take, drive by drive (games against everything else and free space), store by store, and game by game, grouped by disk. Sizes the stores report are used as they are; other games' folders are measured in the background and remembered.
- **Non-store games** — add any executable (emulators, itch builds, DRM-free games) with optional cover art and arguments.
- **Owned-library sync** — connect Steam, GOG and Epic to also see games you own but have not installed. Ubisoft, Battle.net and EA publish no library API, so their games appear once installed.
- **Store, deals and wishlist** — search every store at once with historical lows, browse the current discount feed, and set target prices, all powered by [IsThereAnyDeal](https://isthereanydeal.com).
- **Themes** — five editorial palettes and seven typefaces, switchable live.
- **Private by design** — everything stays local. API keys and refresh tokens are encrypted with Windows DPAPI.

## Setup

The library itself needs no accounts — launch Cogas and everything installed locally appears.

| To enable | Do this |
|---|---|
| Store, Deals, Wishlist | Get a free [IsThereAnyDeal key](https://isthereanydeal.com/apps/), paste it into **Settings**, hit *Test Key* |
| Extra critic scores | Get a free [RAWG key](https://rawg.io/apidocs) and paste it into **Settings** (optional — Steam and Wikidata work without it) |
| Steam owned games | Get a [Web API key](https://steamcommunity.com/dev/apikey), enter it with your SteamID64 or vanity name, then *Sync owned games*. Your Steam game details must be public. |
| GOG / Epic owned games | In **Settings**, open the login page, sign in, paste back the URL (GOG) or the JSON the page shows (Epic), *Connect*, then *Sync owned games* |

Settings, the library index, cached art and encrypted keys all live in `%APPDATA%\fezcode\cogas`. **Settings → Local Data** shows the exact path and opens the folder.

## Command line

```powershell
Cogas.exe --big-picture   # open straight into Big Picture once the library is ready
Cogas.exe --help          # -h: print usage and exit
Cogas.exe --version       # -v: print the version and exit
```

Two more flags exist for development and are not saved anywhere:

```powershell
Cogas.exe --theme harbor-night   # wear a theme for this run only
Cogas.exe --page settings        # open on a page instead of Library
Cogas.exe --guides-vault D:\Vault # read guides from this vault for this run only
Cogas.exe --guides-site http://127.0.0.1:8799  # publish guides to this site for this run only
```

`tools\shell-shots.ps1` uses them to capture the window in every theme and compare the result against an earlier capture, which is how a change to the shell is shown to have moved nothing.

`--big-picture` is meant for launchers, shortcuts and couch setups: the library window starts minimised, and as soon as the first scan finishes Big Picture opens over it exactly as **F11** would. Closing Big Picture leaves the normal Cogas window behind. If the scan fails, the library window is shown instead so its error is visible. Cogas has no single-instance handling, so running `Cogas.exe --big-picture` while Cogas is already open starts a second copy rather than switching the running one into Big Picture.

The installer records the install folder in `HKCU\Software\Fezcode\Cogas` (`InstallDir`), so a launcher can find `Cogas.exe` there; the default is `%LOCALAPPDATA%\Programs\Cogas`.

## Build requirements

- **.NET 8.0 SDK**
- Windows — registry scanning and DPAPI are Windows-only
- [Forge](https://github.com/fezcode/Forge) checked out beside this repo, only to build the installer

## Building & running

```powershell
git clone https://github.com/fezcode/Cogas.git
cd Cogas
dotnet run
```

Run the tests — parsers, matching and merge logic, no window is shown:

```powershell
dotnet test Tests/Cogas.Tests
```

## Releasing

The version lives in two files (`Cogas.csproj` and `forge.toml`, six places between them). `version.ps1` keeps them in lockstep so a build can never advertise one version and install another. Passing `-RequireBuild` also checks the published binary under `dist/` — the version the About panel actually reports. The installer uses it, so a release cannot ship a stale build under a new number.

```powershell
.\version.ps1                 # report every location and whether they agree
.\version.ps1 -RequireBuild   # also check the published dist/ binary
.\version.ps1 -Bump patch     # 0.4.0 -> 0.4.1 everywhere, then verify
.\version.ps1 -Set 1.0.0      # set explicitly
.\version.ps1 -Bump minor -DryRun

.\build.ps1                   # run tests, then publish a self-contained single-file exe to dist/win-x64
.\installer.ps1               # build.ps1 + version check + Forge -> dist/installer/Cogas-Setup-<version>.exe
.\installer.ps1 -SkipBuild    # repackage the existing publish output
```

`installer.ps1` refuses to package a mismatched version, and checks the finished Setup.exe is a GUI-subsystem binary so it never flashes a console window at users. Both `dist/` and build output are gitignored.

A full release is: bump, commit, build the installer, tag, then attach `dist/installer/Cogas-Setup-<version>.exe` to the GitHub release.

## Credits

Cogas leans on [IsThereAnyDeal](https://isthereanydeal.com), the [Steam Web API](https://steamcommunity.com/dev), [Wikidata](https://www.wikidata.org), Microsoft's storefront catalog, [RAWG](https://rawg.io), [Simple Icons](https://simpleicons.org) (CC0, for the platform marks) and [Avalonia UI](https://avaloniaui.net). The About panel in the app credits them too, with links.

## License

MIT

## Application icon

The approved transparent artwork is `Assets/icon-master.png`. Run `python tools/make-icon.py` with Python and Pillow to regenerate the PNG sizes, Windows ICO and raster-backed SVG wrapper. Generated assets are committed; normal builds do not require Python.

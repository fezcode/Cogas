# Cogas

![Cogas](Assets/banner.png)

**Cogas** (*common gaming software*) is one library for every store: it merges your Steam, Epic, GOG, Ubisoft Connect, Battle.net and EA games — plus any non-store game you add by hand — into a single dark, minimal desktop app built with **Avalonia UI** and **C#**. It also searches every store at once, compares prices, shows the current deals feed, and watches your wishlist for target prices.

## Features

- **Unified library**: scans all six launchers' local installs (registry + manifests) and shows one cover grid. The same game owned on several stores merges into one entry with platform badges.
- **One-click launch**: every installed game launches through its native platform (`steam://`, `com.epicgames.launcher://`, `uplay://`, GOG Galaxy, Battle.net, `origin2://`).
- **Non-store games**: add any executable — emulators, itch builds, DRM-free exes — with optional cover art and arguments.
- **Owned-library sync**: sign in to Steam (Web API key), GOG and Epic (paste-code flows) to also see games you own but haven't installed. Ubisoft/Battle.net/EA have no public library APIs, so their games appear when installed.
- **Store search + price compare**: search any game, see the price in every store, the discount, and the historical low — powered by the [IsThereAnyDeal](https://isthereanydeal.com) API.
- **Deals feed**: browse current discounts across all stores.
- **Wishlist**: star games, set a target price, and refresh to see which ones hit the target or their historical low.
- **Private by design**: everything is local; API keys and tokens are encrypted with Windows DPAPI.

## Setup

1. **IsThereAnyDeal** (Store/Deals/Wishlist): get a free API key at [isthereanydeal.com/apps](https://isthereanydeal.com/apps/) and paste it in **Settings**.
2. **Steam owned games**: get a [Web API key](https://steamcommunity.com/dev/apikey), enter it plus your SteamID64 (or vanity name), hit *Sync owned games*. Your Steam game details must be public.
3. **GOG / Epic owned games**: in **Settings**, open the login page, sign in, paste back the URL (GOG) or the JSON blob (Epic), *Connect*, then *Sync owned games*.

The library itself needs no accounts — hit **Rescan** and everything installed locally appears.

## Build Requirements

- **.NET 8.0 SDK**
- Windows (registry scanning and DPAPI are Windows-only)

## Building & Running

```bash
git clone https://github.com/fezcode/Cogas.git
cd Cogas
dotnet run
```

Run the tests (pure parser/logic tests, no window is shown):

```bash
dotnet test Tests/Cogas.Tests
```

The version lives in `<Version>` in `Cogas.csproj`.

## License

MIT

# Steam feature set — design

Date: 2026-08-25
Status: approved to build (all seven sub-projects)

## Goal

Use more of what Steam already gives us, without lying about the platforms it
does not cover.

Cogas already talks to Steam two ways, and both stay as they are:

- **Official Web API** (`api.steampowered.com`), user-supplied key, used by
  `SteamWebApi.ResolveVanityAsync` and `GetOwnedGamesAsync`.
- **Storefront endpoints** (`store.steampowered.com/api/...`), no key,
  undocumented, throttled hard. Used by `ReviewService` for critic scores and
  user-review summaries, behind a SQLite cache and a 3-at-a-time gate.

Every new storefront call follows the `ReviewService` discipline: cache in
SQLite, cap concurrency, retry misses no more than weekly.

## The honesty constraint

`PlayHistoryService` records only launches Cogas itself performed, on purpose:

> starting a game from Steam, the Xbox app or a desktop shortcut is invisible to
> it, and inventing numbers from elsewhere would make "recently played" quietly
> wrong.

Steam playtime covers Steam only. If it were merged into the existing
last-played, every GOG, Epic, EA, Ubisoft, Battle.net and Xbox game would look
untouched next to Steam titles, which is the exact failure that comment guards
against.

**Decision: Steam playtime is a separate, nullable field, surfaced only on games
Steam knows about.** The existing Cogas-observed last-played stays as the
cross-platform signal. Where both exist, both are shown, each labelled for what
it is.

## Sub-projects

Ordered by dependency. A is the keystone: it adds the columns C, D and E land in.

### A. Steam playtime and last-played

`GetOwnedGames` is already called with `include_appinfo=1`, so Steam already
returns `playtime_forever`, `playtime_2weeks` and `rtime_last_played` on every
row. `ParseOwnedGames` discards all three.

- `SteamWebApi`: return a record carrying the three fields instead of a tuple.
- `Db`: three nullable columns on `owned_cache` via the existing `EnsureColumn`
  helper — `playtime_minutes`, `playtime_2weeks_minutes`, `store_last_played_utc`.
  Generic, not Steam-named: other stores may fill them later.
- `LibraryService.SyncSteamOwnedAsync`: persist them.
- `GameItemViewModel`: `SteamMinutes`, `SteamLastPlayedUtc`, and a `HoursText`
  ("47 h", "12 min", "never").
- `LibraryView`: hours on the details panel, a "Hours played" sort option.

### B. Install and uninstall

`steam://install/<appid>` opens Steam's install dialog; `steam://uninstall/<appid>`
the reverse. `Launcher.Launch` already shells any URI containing `://`.

- Context-menu items on game tiles: **Install** when a Steam game is owned but
  not installed, **Uninstall** when it is installed.
- No new service. Commands on `LibraryViewModel` calling `Launcher.OpenUrl`.
- Steam decides what actually happens; Cogas only asks. A rescan afterwards
  picks up the result.

### C. Store metadata

`ReviewService` already fetches `appdetails` per title for the critic score. The
same payload carries price, discount, genres, categories and release date.

- Capture `price_overview` (final, discount_percent, currency), `genres`,
  `release_date` from the response already in hand.
- New `store_meta` table keyed by `title_norm`, same cache/retry rules as
  `review_scores`.
- Surfaces as a price line and genre chips on the details panel.

### D. Backlog value

Needs A (playtime) and C (price). A single derived figure plus a list: total
price of owned games with zero recorded playtime. Presented as a panel, not a
new data source.

### E. Achievements

- Fetch **on demand**, when a game's details panel opens — never a bulk sync.
- `GetGlobalAchievementPercentagesForApp` needs no key and gives rarity.
- Requires the profile's game details to be public; degrade to a quiet notice.

**Revised during implementation.** The plan was two calls per game, the expensive
one being `GetSchemaForGame` for display names. Asking `GetPlayerAchievements`
with `l=english` returns `name` and `description` inline, so the schema call is
not needed at all: a game costs one keyed request plus one unkeyed one for
rarity, and there is only one cache table rather than two.

### F. Player card

`ISteamUser/GetPlayerSummaries` (avatar, persona name) and
`IPlayerService/GetSteamLevel`. Small, self-contained, sidebar block above
COLLECTIONS. Cached a day.

### G. Import Steam categories

Steam's legacy categories live in `userdata/<id>/7/remote/sharedconfig.vdf` as
per-app tags, and `Providers/Vdf.cs` already parses that format.

- Read-only import into Cogas collections, matched by appid then title.
- **No write-back.** Modern Steam Collections live in a cloud-synced Chromium
  LevelDB; anything written there is overwritten on next sync.
- Re-running the import is additive and idempotent, never destructive.

## Not possible

State plainly rather than approximating:

- **Buying games.** No purchase API exists. The ceiling is the store deep link
  Cogas already has (`StoreLinks.cs`), plus showing price from C.
- Friends' activity, Steam Cloud saves, inventory/market, family sharing,
  per-session play logs. No public endpoint.
- Writing categories back to Steam (see G).

## Found while building

**The store-meta row is a "we have looked" marker.** C hangs off the appdetails
request the review lookup already makes, but `GetReviewAsync` returns early when
a review is cached — so on any install with a warm review cache the fetch never
ran and price and genres stayed permanently empty. Caught by running the app
against a real library rather than by a test. The cached-review fast path now
also requires a store-meta row, and a row is written even when the lookup found
nothing, so each game re-fetches exactly once and then settles.

## Degradation

The Web API key is optional today and stays optional. Without a key, A, D, E and
F have no data: those surfaces hide rather than showing zeros. C and G need no
key at all — C is storefront-only, G reads local files.

## Testing

Service-level, matching the existing suite: parsing and cache logic tested
against captured JSON and VDF fixtures, no network in tests. UI wiring verified
by driving the running app.

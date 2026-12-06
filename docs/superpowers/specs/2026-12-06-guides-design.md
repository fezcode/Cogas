# Guides — design

Date: 2026-12-06
Status: awaiting approval

The on-disk format is specified separately in [`docs/guide-format.md`](../../guide-format.md).
This document covers the Cogas app. What the website has to do is in
[`2026-12-06-guides-web-requirements.md`](2026-12-06-guides-web-requirements.md).

Lines marked **(call)** were decided by the designer, not the owner, and are
open to correction.

## Intent

When you are stuck in a game you eventually get unstuck, and then the knowledge
is gone. Guides lets you write it down per game, in Cogas, with pictures: where
you got stuck and how you handled it. Over time that becomes a guidance
database for your own games. Later, `cogas.fezcode.studio` lets registered
users publish theirs, review and correct each other's, and Cogas shows those
beside your own.

It is store-neutral by construction: a guide belongs to a game, not to a Steam
app or an Xbox listing.

## Goals

- A Guides tab where you see, write and edit your guides, per game.
- Guides stored as plain folders in a vault the user places wherever they want.
- One global id per game, the same across every store.
- Each guide records which store and edition it was written against.
- Cogas knows which game is running and puts it first.
- A format that already describes video and 4K, so adding them later is a
  limits change.

## Non-goals (this release)

- Taking screenshots or recording. Images come from the clipboard or a file.
- Video, GIF or any media other than still images.
- Publishing, accounts, other people's guides, reviews, corrections.
- Looking guides up on the web (wikis, Steam Community, PCGamingWiki). **(call)**
  It was discussed and dropped in favour of own guides; easy to add later.
- Local edit history.

## Anti-goals

- A guide that cannot be read without Cogas.
- Guide content living in `cogas.db`. The database may cache; the vault is the truth.
- Losing something a newer version or a hand edit put in a file.
- An upload format that differs from what is on disk.

## Approaches

**How a guide is stored**

1. *Folder of plain files: `guide.piml`, Markdown entries, images beside them.*
   **Chosen.** Readable and editable without Cogas, and the folder is the
   upload. Uses PIML, which already has .NET and JS libraries.
2. *One `guide.json` plus images.* Every stack reads it, but prose inside JSON
   is unpleasant to edit by hand.
3. *Rows in `cogas.db`.* Fastest to build, but not a format anyone else can
   read; the site would need a second, export format.

**What identifies a game**

1. *Wikidata item id.* **Chosen.** Public, neutral, no key, and Cogas already
   queries Wikidata. Wikidata lists each game's store ids, so matching can go
   by store id instead of guessing from the title. Small games are sometimes
   missing; those get a temporary local id.
2. *IGDB id.* Best coverage, but needs a Twitch secret that cannot ship in a
   desktop app.
3. *An id issued by the site.* Full control, but the site does not exist yet.

## Design

### The vault

- The first time the Guides tab is opened with no vault configured, it shows a
  setup panel instead of content: **Create a vault** (folder picker; Cogas
  creates `CogasGuidesVault` inside the chosen folder) or **Use an existing
  vault** (pick a folder that contains `vault.piml`). It also asks for the
  display name written into guides, prefilled from the Steam persona name when
  there is one. **(call)**
- The path is stored in settings as `guides_vault`. Settings gets a Guides
  section showing the path, with Open folder and Change.
- If the configured vault is missing at startup (drive unplugged, folder
  moved), the tab shows that plainly with Locate and Create new. Nothing is
  recreated silently.
- The vault is read from disk when the tab opens and re-read on window
  activation, so edits made outside Cogas show up. No file watcher. **(call)**
- A file that fails to parse does not hide the rest of the vault. That guide is
  listed as damaged, with the file and line from the PIML error.

### Game identity

`GameIdService` turns a `LibraryItem` into a game id.

1. Look in a new `game_ids` table (key: `Source:SourceId`; value: id, when
   resolved). A hit costs nothing.
2. Otherwise ask Wikidata by store id, for Steam and GOG entries only: Steam
   application ID (P1733). GOG is matched by title: P2725 holds store slugs, not product numbers. One search request with
   `haswbstatement:<P>=<id>`. The builder verifies both property numbers
   against Wikidata before relying on them. Cogas's ids for Epic (the
   launcher's AppName) and the Microsoft Store (a package family name) are not
   what Wikidata records, so those games go straight to step 3.
3. Otherwise search by title, exactly as `WikidataScores.FindGameEntityAsync`
   does now, with the same `ReviewService.IsSameGame` guard, and additionally
   require the item to be an instance of a video game.
4. Otherwise issue `local:<uuid>` and store it, so the same game keeps the same
   local id.

All requests go through the throttle `WikidataScores` already has; that gate
moves into a small shared Wikidata client both use.

Resolution happens when a guide is first created for a game, never for the
whole library. A `local:` game is retried when its folder is opened, at most
once a week. When it resolves, `game.piml` is rewritten and the folder renamed.
The user can also set or clear the match by hand from the game header
("Wrong game?"), by pasting a Wikidata id or URL. **(call)**

If a game resolves to an id that already has a folder in the vault, the two
are merged: the guide folders move into the existing game folder (a clashing
folder name gets a numeric suffix; guide ids are unique so nothing is
overwritten), the `stores` lists are joined, and the emptied folder goes to
the Recycle Bin. Two folders never share one game id. **(call)**

`game.piml` lists every store entry the `LibraryItem` has, so nothing is lost
if ids are ever re-mapped.

### Store and edition

When a guide is created, `played on` is filled from the game's entries:

- the entry of the running session, when Cogas knows one is running;
- else the entry last launched through Cogas (`launch_log`);
- else `LibraryItem.Launchable`, else the first entry.

`edition` defaults to that entry's own title as the store reports it, and
`store id` to its `SourceId`; together they are what tells editions apart
(Cogas has no edition field). In the guide header the user picks the store
listing from the game's known entries, which sets store, store id and edition
at once, and can then overwrite the edition text and add a game version.

Today `launch_log` and `SessionTracker` know a launch only by title. Both are
extended to carry the entry key (`Source:SourceId`): a nullable column on
`launch_log`, and the key passed through `SessionTracker.Watch` and its
events. Old rows without a key fall through to the next rule.

### The running game

- A game launched from Cogas is already tracked by `SessionTracker`; its
  `SessionStarted` and `SessionEnded` events drive a "Now playing" state.
- **(call)** For Steam games started outside Cogas, read
  `HKCU\Software\Valve\Steam\RunningAppID` (non-zero while a game runs) on a
  15-second poll while the Guides tab is visible. Other stores started outside
  Cogas are not detected in this release.
- When a game is running, it is pinned at the top of the Guides game list as
  **Now playing**, whether or not it has guides, with a New guide button.

### The Guides tab

A new nav item, **Guides**, after Library. Three panes:

```
+-----------------+------------------------+--------------------------------------+
| GAMES           | HADES                  |  Getting through Elysium       [Edit]|
|                 | wd:Q59756366  Steam    |  Steam - Hades - v1.38290 - rev 1    |
| > Now playing   |                        |                                      |
|   Hades         | [+ New guide]          |  1. The twin bosses                  |
|                 |                        |     Stay in the lower-left corner... |
|   Hades      3  | Getting through Elys.  |     [ image ]                        |
|   Hollow K.  1  | Fishing spots          |                                      |
|   Outer W.   2  | Keepsake notes         |  2. Build that worked   (spoiler)    |
|                 |                        |     [ show ]                         |
| [search games]  |                        |                                      |
+-----------------+------------------------+--------------------------------------+
```

- **Games** lists games that have guides, with a count, most recently edited
  first, plus the running game. A search box filters it. New guide for a game
  with none starts from the library: the game detail pane in Library gets a
  **Write a guide** action that jumps here.
- **Guides** lists the selected game's guides. A later release adds a
  Community section under it.
- **Reader** shows the guide: header (title, played on, revision, updated),
  then entries in order with rendered Markdown and images. Spoiler entries are
  collapsed until clicked.

### Reading like an encyclopedia

The owner wants the viewer to be more than a scrolling page: an outline, an
index, and the cross-referencing that makes a pile of notes navigable. The
format document (3.5) defines what these are; nothing extra is stored.

```
+----------------------+-------------------------------------------+------------------+
| Getting through Ely. |  1.1 The safe corner                      | ON THIS PAGE     |
| [Outline] [Index]    |                                           |  Positioning     |
|                      |  Stay in the lower-left corner. See       |  When it fails   |
| 1 The twin bosses    |  [Build that worked] for the boons.       |                  |
|   1.1 The safe corner|  [ image ]                                | REFERRED TO BY   |
|   1.2 Phase two      |                                           |  Build that work.|
| 2 Build that worked  |  < 1 The twin bosses    1.2 Phase two >   |  Fishing spots   |
+----------------------+-------------------------------------------+------------------+
```

- **Outline** (left, replaces the guide list while a guide is open; a back
  arrow returns to it): the entry tree with numbering, collapsible. Selecting
  an entry shows that entry, not the whole guide, with previous and next at the
  foot. A "Whole guide" toggle shows everything on one page. **(call)**
- **On this page** (right): the headings inside the current entry.
- **Referred to by** (right): entries, in any guide in the vault, that link
  here.
- **Index** (the other tab on the left): A to Z of tags, entry titles, guide
  titles and marked terms. A scope switch chooses this guide, this game, or the whole
  vault. Each term lists the places it occurs.
- **Internal links** (`guide:` targets) navigate inside the tab, with Back and
  Forward (Alt+Left, Alt+Right). A broken link is shown struck through with a
  tooltip, and the editor lists broken links for the guide.
- **Search** (Ctrl+F in the tab): full text across entry titles and bodies,
  scoped like the index. Built in memory when the vault loads; no search
  engine, no database. **(call)**

### Look and feel

The owner asked for a cool, modern interface, and this tab is where Cogas is
read rather than browsed, so it gets real typographic care: a comfortable
reading column (about 70 characters), generous line height, images that open
in a lightbox, smooth collapse and expand in the outline, and quiet chrome that
gets out of the way of the text. It is built entirely from the active theme's
tokens, so it follows every palette and the two new chrome styles (Atelier
glass, Binder) without special cases. The `frontend-design` skill is used when
the views are built.

In the editor, entries can be indented and outdented to nest them, and the
link button offers a picker of entries and headings so nobody types a
`guide:` target by hand. Tags are edited as chips on the entry.

### Editing

Edit turns the reader into the editor in place.

- Header fields: title, summary, played on (store, edition, game version).
- Entries: add, delete, drag to reorder, rename, spoiler toggle.
- An entry body is a plain Markdown text box with a small toolbar (bold,
  italic, heading, list, link, image) and a rendered preview beside it.
- Images are added by paste (Ctrl+V with an image or image file on the
  clipboard), by dragging files onto the entry, or with the image button. Each
  one is processed (below), stored under `media/`, recorded in `guide.piml`,
  and its Markdown reference is inserted at the caret.
- Saving is automatic, a short moment after typing stops and on leaving the
  entry. Each file is written to a temporary name and renamed into place. **(call)**
- Deleting a guide or an entry asks first, and sends files to the Recycle Bin.
- Nothing is deleted automatically. Removing an image reference from the text
  leaves the file and its `media` item in place; the editor shows an "Unused
  images" list for the guide, where each can be removed (to the Recycle Bin)
  or put back. Files under `media/` that `guide.piml` does not list, and media
  items of a kind this version cannot show, are never touched. **(call)**

### Image processing

Under profile `v1` (see the format document):

- Accepted input: PNG, JPEG, WebP, BMP, and a still GIF's first frame.
- Decoded with SkiaSharp, which Avalonia already ships. Scaled down to fit
  1280 x 720 keeping aspect ratio; never scaled up.
- Always re-encoded, so no metadata from the source survives. Output is WebP
  at quality 85 by default, or JPEG when the user picks it in Settings. **(call)**
- If the result is over the per-file limit, quality steps down until it fits.
- Limits come from one `GuideProfile` object, not from constants scattered
  through the code, so a later profile is a single change.

### Revisions

`revision` is written as 1 and never changes in this release, since nothing
publishes. The rule for later is in the format document. A free-text
`game version` is kept in `played on`. There is no local history.

### Code layout

- `Models/Guides/` — records for vault, game, guide, entry, media item;
  `GuideProfile`; slug and folder-name rules. No I/O.
- `Services/Guides/GuideVault.cs` — reads and writes the vault. Uses the `Piml`
  NuGet package (netstandard2.0, no dependencies); edits go through
  `PimlDocument` so unknown keys, comments and ordering survive.
- `Services/Guides/GameIdService.cs`, `Services/WikidataClient.cs`.
- `Services/Guides/GuideImages.cs` — decode, scale, encode, hash.
- `Models/Guides/GuideOutline.cs`, `GuideLinks.cs`, `GuideIndex.cs` — the
  derived outline, link resolution with backlinks, and index. Pure functions
  over loaded guides, so they are tested without a UI.
- `Services/RunningGame.cs` — the Now playing state from `SessionTracker` and
  the Steam registry value.
- `ViewModels/GuidesViewModel.cs` and `Views/GuidesView.axaml`, following the
  other tabs. Wired in `AppServices` and `MainWindowViewModel.NavItems`.
- `Db`: one new table, `game_ids`, and the entry-key column on `launch_log`.
  No guide content.

### Testing

Unit tests in `Tests/Cogas.Tests`, in the style already there:

- Round trip: write a guide, read it back, equal. A file with unknown keys and
  comments survives an edit unchanged apart from the edited key.
- Slugs and folder names, including long, non-Latin and colliding titles.
- Vault scan with a damaged `guide.piml` still lists the others.
- Wikidata response parsing for store-id search and title search, from
  recorded JSON. Local id fallback and later upgrade.
- Scaling maths (landscape, portrait, already small), the quality step-down,
  and that file names are content hashes.
- `played on` selection order.
- Outline building from nested entries and headings, anchor de-duplication,
  `guide:` link resolution (same guide, other guide, heading, broken),
  backlinks, and index building at each scope.

## Left to the builder

- Markdown rendering. `Markdown.Avalonia` is the first thing to try against
  Avalonia 11.1; if it does not fit, a small renderer for the subset the format
  allows (headings, emphasis, lists, links, code, images) is acceptable.
- Exact visual treatment of the three panes, within the active theme's tokens.
- Debounce timings, the auto-save indicator, empty states and their wording.
- Whether the Wikidata store-id lookup uses the search API or SPARQL, as long
  as it stays keyless and inside the existing throttle.

## Notes for the site client (from the site's build, 2026-12-07)

Not built in this release; recorded so the later publishing work starts from
them. The full contract is in
`D:\Workhammer\fezcode.studio\cogas\docs\superpowers\specs\2026-12-06-cogas-site-design.md`
(sections 7, 10, 14, 17).

- Per-revision packages and media never change: cache them on disk for good.
- To check for an update, read `GET /api/v1/guides/{uuid}` and compare
  `revision`. Do not revalidate the package URL; that spends the download budget.
- Treat a guide's `url` as opaque. Never rebuild it from the title.
- Lists sorted by rating are not a snapshot: de-duplicate by guide id across pages.
- Uploads: one at a time per account (a second gets 429, `Retry-After: 5`), 30 a
  day, and a refused upload still counts. At most 230,000,000 bytes, finished
  within 30 minutes. A 401 means sign in again.
- Uploading a new revision of an unpublished guide publishes it again.

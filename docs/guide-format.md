# Cogas Guide Format

Format version: **1**
Status: draft, written with the Guides design of 2026-12-06

This is the contract between the Cogas desktop app and anything else that reads
or writes guides, including the future `cogas.fezcode.studio`. A guide is a
folder of plain files. What is on disk is what gets published: there is no
separate export format.

Two things are kept apart on purpose:

- **The format** can describe any media: images, animations, video, at any size.
- **A profile** is the set of limits one release actually accepts. Raising a
  limit is a new profile, never a new format version.

## 1. The vault

The user picks where the vault lives. Its folder is named `CogasGuidesVault` by
default, but the name is not significant; `vault.piml` is what marks it.

```
CogasGuidesVault/
  vault.piml
  games/
    <game-folder>/
      game.piml
      guides/
        <guide-folder>/
          guide.piml
          entries/
            <entry-file>.md
          media/
            <media-file>
```

All text files are UTF-8. PIML files follow PIML spec v1.2.0. Paths inside any
file use `/` and are relative to the folder that file is in.

**Unknown keys must be preserved.** A reader that meets a key it does not know
keeps it when it writes the file back. This is what lets an older Cogas open a
vault a newer one wrote.

**List-item labels carry no meaning.** The examples write `> (entry)` and
`> (store)` for readability. As PIML itself says, a label is ignored on read,
and a writer may emit any label, including a generic `> (item)`.

**Text that looks like a number is quoted.** PIML reads an unquoted `1.38290` as
the number 1.3829, which is wrong for a version string. A writer quotes any free
text that PIML would otherwise read as a decimal, `true`, `false` or `nil`. A
reader that finds such a value unquoted should recover its spelling from the
line rather than print the number.

**Slugs.** Wherever this document says a text is slugged: lowercase it, keep
Unicode letters and digits, turn every other run of characters into a single
`-`, trim `-` from both ends, and cut to 48 characters. Non-Latin text
therefore survives. If nothing is left, the slug is `untitled`.

### 1.1. vault.piml

```piml
(format) 1
(created) 2026-12-06T18:20:00Z
(author)
  (name) fezcode
```

| Key | Required | Meaning |
|---|---|---|
| `format` | yes | Format version, a whole number. A reader refuses a number higher than the one it knows and says so; it never guesses. |
| `created` | yes | RFC 3339, UTC. |
| `author.name` | yes | Display name written into new guides. |
| `author.id` | no | Account id on the site, once the user has one. Absent before that. |

## 2. Games

### 2.1. Game id

Every game has one id that is the same whatever store it came from.

- **`wd:Q<number>`** is a Wikidata item id, for example `wd:Q59756366`. This is
  the normal case.
- **`local:<uuid>`** is a temporary id for a game Wikidata does not have, or
  that could not be matched yet. It is replaced by a `wd:` id when a match is
  found. A local id never leaves the machine as a game identity: a publisher
  must resolve it first (see 6).

The prefix leaves room for other authorities later without changing the format.

### 2.2. Game folder name

`<slug>-<id-tail>`, where the slug is the title slugged (see 1), and the id tail is
`Q59756366` for a Wikidata id or `local-<first 8 hex of the uuid>` otherwise.

Examples: `hades-Q59756366`, `my-itch-game-local-3fa91c20`.

The folder name is for people. **`game.piml` is the authority**; a reader finds
games by reading it, not by parsing folder names.

### 2.3. game.piml

```piml
(format) 1
(id) wd:Q59756366
(title) Hades
(stores)
  > (store)
    (store) steam
    (id) 1145360
    (title) Hades
  > (store)
    (store) epic
    (id) min
    (title) Hades
```

| Key | Required | Meaning |
|---|---|---|
| `id` | yes | Game id, as in 2.1. |
| `title` | yes | Canonical display title. |
| `stores` | no | Every store listing known for this game. Lets a later authority re-map ids without losing anything. |
| `stores[].store` | yes | One of the store keys in 2.4. |
| `stores[].id` | yes | That store's own id, as a string. |
| `stores[].title` | no | The title exactly as that store shows it. |

### 2.4. Store keys

`steam`, `epic`, `gog`, `ubisoft`, `battlenet`, `ea`, `msstore`, `custom`.
A reader keeps a key it does not know and shows it as written.

A store `id` is the id the Cogas library uses for that store, which is not
always the id in the store's web address:

| Store | What `id` holds |
|---|---|
| `steam` | app id, e.g. `1145360` |
| `gog` | product id |
| `epic` | the launcher's AppName, e.g. `min` |
| `msstore` | package family name |
| `ubisoft`, `battlenet`, `ea` | that launcher's install id |
| `custom` | not meaningful outside the machine; omitted from packages |

Only the Steam and GOG ids are reliable for matching a game to Wikidata. The
others are kept as context.

## 3. Guides

### 3.1. Guide folder name

`<slug>-<first 8 hex of the guide id>`, slug as in 2.2. Again for people only.

### 3.2. guide.piml

```piml
(format) 1
(id) 7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11
(title) Getting through Elysium
(summary) Where I kept dying and what finally worked.
(language) en
(author)
  (name) fezcode
(created) 2026-12-06T18:25:00Z
(updated) 2026-12-07T09:02:00Z
(revision) 1
(played on)
  (store) steam
  (store id) 1145360
  (edition) Hades
  (game version) "1.38290"
(entries)
  > (entry)
    (id) e1
    (title) The twin bosses
    (file) entries/01-the-twin-bosses.md
    (tags)
      > boss
      > Elysium
    (entries)
      > (entry)
        (id) e3
        (title) The safe corner
        (file) entries/03-the-safe-corner.md
  > (entry)
    (id) e2
    (title) Build that worked
    (file) entries/02-build-that-worked.md
    (spoiler) true
(media)
  > (item)
    (id) m1
    (kind) image
    (file) media/3f9c2a71d0b4.webp
    (mime) image/webp
    (width) 1280
    (height) 720
    (bytes) 84211
    (sha256) 3f9c2a71d0b4e8a1c5f26b7d9e0a4c3812f6d5b7a9c0e1f2a3b4c5d6e7f80912
    (alt) Arena layout with the safe corner marked
```

| Key | Required | Meaning |
|---|---|---|
| `id` | yes | UUID. Never changes, including across publishing. |
| `title` | yes | |
| `summary` | no | One or two lines for lists. |
| `language` | no | BCP 47 tag of the prose. Defaults to `en`. |
| `author` | yes | Copied from the vault when the guide is created. |
| `created`, `updated` | yes | RFC 3339, UTC. `updated` changes on every save. |
| `revision` | yes | Integer, starts at 1. See 5. |
| `played on` | no | Where the author was playing. See 3.3. |
| `entries` | yes | Ordered. The order here is the reading order; file names do not decide it. |
| `media` | yes | The media this guide uses (3.6). May be empty (`nil`). |
| `origin` | no | Reserved. See 6. |

### 3.3. played on

| Key | Meaning |
|---|---|
| `store` | Store key (2.4). |
| `store id` | That store's id for what was played. Editions usually differ here. |
| `edition` | Free text. Defaults to the store's own title for that listing, e.g. `Hades II - Deluxe Edition`. |
| `game version` | Free text, optional. The build or patch, when known. |

All four are optional and editable. They describe context for a reader; they do
not change which game the guide belongs to.

### 3.4. Entries

An entry is one stuck point and how it was handled: a title and a Markdown file.

| Key | Required | Meaning |
|---|---|---|
| `id` | yes | Unique within the guide, matching `[a-z0-9][a-z0-9-]{0,31}`. Stable, so a correction or a link can point at it. |
| `title` | yes | |
| `file` | no | Path of a `.md` file under `entries/`. An entry with no file is a pure section heading. A reader treats any other path, and a file already named by an earlier entry, as no file. |
| `spoiler` | no | `true` hides the body until the reader asks for it. |
| `tags` | no | List of short strings. These feed the index (3.5). |
| `entries` | no | Child entries, same shape. This is how a guide gets chapters and sections. |

Entry files are **CommonMark** with these rules:

- No raw HTML. A reader renders it as text or drops it.
- Images and other media are referenced by path relative to the guide folder:
  `![safe corner](media/3f9c2a71d0b4.webp)`. Remote image URLs are not rendered.
- Web links are allowed and open outside the app.
- The entry title lives in `guide.piml`, not as a heading in the file. Headings
  inside the file (`##` and deeper) are sub-headings of that entry and appear
  in the outline under it.

### 3.5. Outline, links and index

A guide is meant to be read like a small encyclopedia, so three things are
derived from what is already in the files. None of them is stored; a reader
builds them.

**Outline.** The tree of entries in `guide.piml`, with each entry's own
headings beneath it. A heading's anchor is its text slugged (see 1); a
repeated anchor within one entry gets `-2`, `-3` and so on.

**Internal links.** A Markdown link whose target uses the `guide:` scheme
points inside the vault instead of at the web. The grammar is:

```
guide:[<guide-id>/][<entry-id>][#<anchor>]
guide:@index
```

- `<guide-id>` is a guide's UUID. Left out, the link stays in this guide.
- `<entry-id>` matches `[a-z0-9][a-z0-9-]{0,31}`. `/` separates guide from
  entry, so the two can never be confused, and `@` cannot start an entry id.
- `<anchor>` is a heading inside that entry, and is only valid after an entry id.

| Target | Points at |
|---|---|
| `guide:e2` | entry `e2` in this guide |
| `guide:e2#the-safe-corner` | a heading inside that entry |
| `guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/` | another guide |
| `guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/e2` | an entry in another guide |
| `guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/e2#phase-two` | a heading in an entry in another guide |

Example: `see [the twin bosses](guide:e1)`. A link whose target does not exist
is shown as broken, not removed. From these a reader can also show, for any
entry, which other entries refer to it.

**Index.** An alphabetical list built from four sources: entry tags, entry
titles, guide titles, and marked terms. Each term points at every place it
occurs. It can be drawn for one guide, for all guides of a game, or for the
whole vault. A marked term is a link with the reserved target `guide:@index`:
`[Styx](guide:@index)` puts that spot under "Styx" in the index and renders as
plain text.

### 3.6. Media items

`media` in `guide.piml` lists the media the guide uses. A file under `media/`
that is not listed is ignored by readers and left alone by writers.

| Key | Required | Meaning |
|---|---|---|
| `id` | yes | Unique within the guide. |
| `kind` | yes | `image`, `animation` or `video`. A reader shows a placeholder for a kind it cannot display. |
| `file` | yes | Path under `media/`; subfolders are allowed. A reader ignores any other path. |
| `mime` | yes | e.g. `image/webp`, `image/jpeg`, `video/mp4`. |
| `width`, `height` | yes | Pixels. |
| `bytes` | yes | File size. |
| `sha256` | yes | SHA-256 of the file's bytes, always the full 64 lowercase hex characters. |
| `alt` | no | Text for readers who cannot see it. |
| `duration` | for animation, video | Seconds, decimal. |
| `poster` | no | Id of an `image` item to show before a video plays. |
| `source` | no | Free text on where it came from, e.g. `clipboard`, `OBS`. |

Media file names are the first 12 hex characters of the sha256 plus the
extension, so the same picture added twice is stored once.

## 4. Profiles

A profile says what one release accepts. The app enforces it when media is
added; a server enforces it again on upload.

### Profile `v1`

| | |
|---|---|
| Kinds | `image` only |
| Types | `image/webp`, `image/jpeg` |
| Size | fits inside 1280 x 720; larger input is scaled down, never up |
| Per file | 1 MB |
| Per guide | 200 media items, 300 entries, nested at most 4 deep |
| Per package | 220 MB uncompressed, 600 zip entries, compression ratio at most 100:1 |

Sizes are binary: 1 MB is 1,048,576 bytes. Further limits the site checks
(agreed with the site's build, 2026-12-07):

- `guide.piml` and `game.piml` are each at most 1 MB; all entry files of one
  guide together are at most 8 MB.
- Guide UUIDs are lower-case.
- An upload body is at most 230,000,000 bytes.
- **Images carry no metadata, by allowlist.** Anything outside these lists is
  refused, so the app's encoder must write nothing else:
  - JPEG: only the marker segments APP0 starting `JFIF` or `JFXX`, APP2
    starting `ICC_PROFILE`, APP14 starting `Adobe`, an empty COM, and the
    coding segments (SOF, DHT, DQT, DRI, SOS, RST). No other APPn, no
    non-empty COM, no bytes after the EOI marker.
  - WebP: only the chunks `VP8 `, `VP8L`, `VP8X`, `ALPH` and `ICCP`. No other
    chunk, no bytes after the RIFF payload.

A later profile might allow `video` at 3840 x 2160. Guides written under `v1`
stay valid under it.

## 5. Revisions

- `revision` is a whole number. A guide that has never been published is at 1
  and stays there however often it is edited.
- Publishing freezes the current revision. The first edit after a publish moves
  the local copy to the next number.
- A published revision is never changed. A correction becomes a new revision.
- The format keeps no local edit history. Someone who wants one can keep the
  vault in a synced or versioned folder; it is only text and images.

## 6. Publishing

Cogas publishes a guide to a guides site when its author asks it to. These
rules are what the app and the site agree on.

- **The package** is a zip with extension `.cogasguide`. Its root holds
  `guide.piml`, `game.piml`, `entries/` and `media/` directly, with no
  enclosing folder. Entry names are UTF-8 with `/` separators. A package has
  no absolute paths, no `..`, no symbolic links and nothing outside those two
  files and two folders. Compression is deflate or store. A profile caps the
  total uncompressed size, the number of zip entries and the compression
  ratio.
- A package's game id must be a `wd:` id (or a later authority's). A `local:`
  id is resolved on the author's machine before upload; a site never resolves
  one.
- **The guide's own `id` is its identity everywhere.** A site does not issue a
  second id.
- **A site checks; it does not rewrite.** The files in an accepted package are
  stored and served byte for byte: images are verified (type, full decode,
  dimensions, size, hash, no embedded metadata) but not re-encoded, and PIML
  files are not edited.
- **Revision numbers are written by the author's client.** A first publish
  says `revision` 1. A later one says the last published revision plus one. A
  site refuses any other number.
- **The revision number is the base check.** A site accepts a package only
  when its `revision` is the site's latest plus one. A number at or below the
  latest is refused as behind, for example because the author accepted a
  correction on the site; the client then offers to download the latest
  revision and replace the local files before publishing again.
- **`origin` is the client's own bookkeeping.** A site stores it like any
  other key but neither requires nor reads it. The client writes it after
  every publish and every download, from the site's answer, never from the
  copy inside a package: that copy is always one step stale.
- `author.id` in `guide.piml` must be the account that publishes it.
  `author.name` is for display only.
- After publishing, the client records it in `guide.piml`:

```piml
(origin)
  (site) https://cogas.fezcode.studio
  (url) https://cogas.fezcode.studio/g/7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11
  (published revision) 1
  (published) 2026-12-20T10:00:00Z
```

- While the author has the guide taken down, Cogas adds `(unpublished) true`
  to `origin` and removes it when the guide is shown again.
- A guide downloaded from the site carries the same `origin` block and its
  original `author`. It lives beside local guides, under
  `games/<game-folder>/community/<guide-folder>/`, and is read-only in the app.

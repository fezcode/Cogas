# Guides on cogas.fezcode.studio — requirements

Date: 2026-12-06
Status: draft for the fezcode.studio builder
From: the Cogas desktop app's Guides design

This says what the site has to do so that Cogas can publish and show guides.
It deliberately does not choose the site's stack, hosting, data model or page
design; those belong to whoever builds it with fezcode.studio's conventions.

Read first: [`docs/guide-format.md`](../../guide-format.md). It is the contract.
The desktop side is described in
[`2026-12-06-guides-design.md`](2026-12-06-guides-design.md).

## What Cogas is

Cogas is a Windows desktop app (Avalonia, C#) that unifies a player's games
across Steam, Epic, GOG, Ubisoft, Battle.net, EA and the Microsoft Store. Its
new Guides tab lets a player write short per-game guides: where they got stuck
and how they got through, as Markdown entries with images. Guides are stored
locally as folders in a vault the user owns.

The first desktop release is local only. The site is the second half:
registered users publish their guides, and others review and correct them.

## The shape of the thing

- A **game** is identified by a Wikidata id, written `wd:Q59756366`. The site
  keys every game by it. Store ids (Steam app id and so on) arrive alongside in
  `game.piml` and should be kept, so ids can be re-mapped later if needed.
- A **guide** belongs to one game and one author. It has ordered **entries**
  (title plus CommonMark body) and **media**.
- A guide has numbered **revisions**. A published revision never changes.
- A guide records what it was **played on**: store, edition, game version.

## Required

### Accounts

- People register and sign in. Reading is open to everyone; publishing,
  reviewing and correcting need an account.
- The desktop app signs in without ever seeing a password: it opens the browser
  and receives a token back (device-code or loopback redirect flow). Tokens are
  revocable per device from the site.

### Publishing

- Accept a **`.cogasguide` package**: a zip of one guide folder plus
  `game.piml`, exactly as the format document describes. No other upload shape.
- Validate on the server, never trusting the client:
  - the format version is one the site knows;
  - the game id is a `wd:` id that resolves to a video game; reject `local:`;
  - every media file is listed, its hash, type and dimensions match, and it is
    within the current **profile** (today `v1`: WebP or JPEG stills inside
    1280 x 720, 1 MB each, 200 per guide, 300 entries);
  - nothing in the zip sits outside the expected layout (format document, 6).
- Verify images server-side without re-encoding them, so packages stay byte
  identical: the bytes match the declared type, the image decodes fully, its
  real dimensions and size match `guide.piml` and the profile, and it carries
  no embedded metadata. Cogas strips metadata before upload, so a valid
  package passes.
- The site checks revision numbers and the publish base rather than rewriting
  them, and uses the guide's own id as its identity (format document, 6).
- Render Markdown as CommonMark with raw HTML disabled and remote images not
  loaded. Links are marked as external.
- Publishing a guide whose `id` already exists, by the same author, creates the
  next revision. By anyone else it is refused.
- Return the remote id, revision and URL so the app can write the `origin`
  block.
- An author can unpublish a guide. Unknown keys in the PIML files are stored
  and returned untouched.

### Reading, for the app

A versioned HTTP API the desktop app can call without an account:

- list guides for a game id, with title, summary, author, played on, revision,
  updated, rating summary; sortable and pageable;
- fetch one guide revision as a `.cogasguide` package, byte-identical in
  content to what was accepted;
- given a list of game ids, say which have guides and how many (so the app can
  mark games without one request per game);
- cacheable responses (ETag or equivalent) and published rate limits.

### Reading, for people

- A page per game listing its guides, and a page per guide, readable without
  the app and linkable. Spoiler entries stay collapsed until asked for.
- Search by game title.
- A guide reads like a small encyclopedia, the same way it does in the app
  (format document, 3.5): a collapsible outline of nested entries and their
  headings, an A to Z index of tags and terms at guide and game scope,
  "referred to by" lists, and `guide:` links resolved to site URLs. A `guide:`
  link to a guide that is not published is shown as unavailable, not dropped.

### Reviews

- A signed-in user can rate a guide and leave a written review; one per user
  per guide, editable.
- A review is tied to the revision it was written against, and the site shows
  when a guide has moved on since.

### Corrections

- A signed-in user can propose a correction to a specific entry (entries have
  stable ids): changed text, optionally new images.
- The author accepts or declines. Accepting produces a new revision on the
  site and credits the corrector. That revision must be a valid package the
  app can download, because the author's local copy is now behind: the app
  pulls it before the author can publish again (format document, 6).
- A correction's history stays visible on the guide.

### Moderation and safety

- Report a guide, review or correction. A moderator role can hide and remove.
- Basic abuse limits on publishing and reviewing.
- A stated content licence that contributors agree to when publishing.

### Forward compatibility

- The site must accept a later **profile** (animations, video, up to 4K)
  without a format change. Limits are configuration.
- The API is versioned in its path or headers from the first day.

## Not required now

- Comment threads beyond reviews and corrections.
- Following authors, notifications, feeds.
- Editing guides in the browser. Authoring happens in Cogas.
- Game catalogue features beyond what guides need (title, cover, store links).

## Open questions for the owner

1. Which content licence do contributions fall under?
2. Should guides be readable by search engines, or only through the app and
   direct links?
3. Is there a single fezcode.studio account shared with other fezcode apps, or
   one specific to Cogas?
4. Who moderates at the start?

## What the builder sends back to Cogas

So the desktop side can build publishing and the Community list against a real
target: the API base URL and version, the sign-in flow chosen, the exact
endpoints with request and response shapes, error shapes, and rate limits.

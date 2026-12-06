# Publishing guides from Cogas: design

7 December 2026. Decided with the owner: design and build now, against the
site as built locally (`D:\Workhammer\fezcode.studio\cogas`), before it is
deployed. The site's contract is its design document, sections 7, 10, 14, 17
and 23; section 23 wins where they differ.

## Intent

Someone who wrote a guide in Cogas can put it on cogas.fezcode.studio, keep it
up to date, and take it down again, without leaving the Guides page.

## In this round

- Sign in to the site from Settings, and sign out.
- Publish a guide; publish a new revision after editing it.
- Unpublish a guide and publish it again.
- Notice that the site has a newer revision (an accepted correction) and
  replace the local copy with it.
- Open the guide's page on the site.

## Not in this round

- Browsing, downloading and reading other people's guides (`community/`).
- Guide counts in the library, reviews, corrections (those happen on the site).
- Registering an account: the site is invitation-only.

## Anti-goals

- Nothing is uploaded without the author pressing Publish and seeing what will
  be sent and under which licence.
- A refused upload never changes the local guide.
- The token never reaches a log, a file in the vault or an error message.

## Approaches

1. **A client inside Cogas that builds the package and talks to the API**
   (chosen). One step for the author; the checks the site makes are made
   first on the author's machine, where the message can point at the entry.
2. *Export a `.cogasguide` file and upload it in the browser.* The site has no
   upload page, and the author id and revision number would have to be right
   before export.
3. *Sync the whole vault.* Publishing is a deliberate act per guide; a sync
   would publish drafts.

## How it works

**Site address.** `https://cogas.fezcode.studio`. The flag
`--guides-site <address>` replaces it for one run (never saved), so the app
can be tried against a local site. Only `https://` addresses and
`http://127.0.0.1`/`http://localhost` are accepted.

**Sign-in.** OAuth authorization code with PKCE (S256). Cogas listens on
`127.0.0.1` at a random port, opens the browser at `/oauth/authorize` with
`client_id=cogas-desktop`, the loopback `redirect_uri`, the challenge, a
random `state` and the PC's name as `device_name`. The site returns to
`/callback` (by a meta-refresh page); Cogas checks `state` exactly, answers
with a small "you can close this tab" page, and trades the code at
`/oauth/token`. It then reads `/api/v1/me`. The token is kept with the other
secrets (DPAPI, in the settings database); the account id and name beside it.
The wait ends after 5 minutes or when cancelled. Sign-out calls
`/oauth/revoke` and forgets the token even when the call fails. A 401 from any
call forgets the token and asks to sign in again.

**What a guide records.** `origin` in `guide.piml`, as the format says, plus
one key of Cogas's own: `(unpublished) true` while the author has it taken
down. `origin` is written only from the site's answers.

**Revisions.** The first saved edit after a publish moves `revision` to the
published revision plus one. A guide whose revision equals its published
revision has nothing new to publish.

**Before uploading** Cogas checks what the site will check and stops with a
plain list when something fails: the game has a Wikidata id (a guide for a game still on a `local:` id cannot be published; the message points at "Wrong game?"); the
guide's `author.id` is empty or the signed-in account (empty is filled in);
entry and media counts, nesting, file sizes and picture formats are inside
profile `v1`; every picture in the text is a listed media item whose file
exists and still matches its hash; entry files are at most 256 KB and 8 MB
together; the package is at most 600 files and 220 MB.

**The package** is a plain zip (never zip64): `guide.piml`, `game.piml`, the
entry files the outline names and the media the guide lists, text deflated and
pictures stored. It is built in memory and sent as one
`POST /api/v1/guides` (`Content-Type: application/zip`).

**After a 201** Cogas writes `origin` (site, url, published revision,
published) and shows the address.

**Refusals** are shown in the site's own words with the file it names. Two
get more: `behind` offers to fetch the site's revision; `rate_limited` says
when to try again.

**Fetching the site's revision** downloads
`/guides/{uuid}/revisions/{n}/package`, checks it the way a package is
checked (names, sizes, no paths out of the folder), unpacks it beside the
guide, sends the old folder to the Recycle Bin, moves the new one into its
place and writes `origin`. Local edits made since the last publish are in the
Recycle Bin, and the confirmation says so.

**Looking for a newer revision.** When a published guide is opened (once per
guide per run) Cogas reads `GET /guides/{uuid}` and compares `revision`. It
never revalidates package addresses.

## Where it shows

- Settings, Guides card: "Sign in to cogas.fezcode.studio" / "Signed in as …
  · Sign out".
- Reader, beside Edit: "Publish" for a guide never published or with changes;
  otherwise "On the site" which opens a small panel: the address (opens the
  browser), "Unpublish" or "Publish again".
- The publish panel: what will be sent (entries, pictures, size), the licence
  line (CC BY-SA 4.0), problems if any, and the Publish button. Progress and
  the result appear in the same panel.
- A line above the text when the site has a newer revision, with "Get it".

## Calls made by the builder

- The `(unpublished)` key under `origin`.
- The package is built in memory: at most 220 MB, in practice a few MB.
- The package's limits are the constants of profile `v1`; `GET /profile` is
  not read yet.
- A guide whose `author.id` is another account cannot be published from this
  account; there is no "take over" action.

## Testing

Unit tests for the package (contents, refusals per rule, plain zip), the
revision rule, `origin` round trip, the client against a fake HTTP handler
(every error code, 401, 429 with Retry-After), PKCE and the callback listener
(state mismatch, timeout, cancel), and the view model flows. Then a pass
against the site running locally with a faked Wikidata answer.

## After the review (7 December 2026)

- The vault is not re-read and a guide cannot be opened for editing while it is being sent.
- A copy with no record of being published that the site refuses as behind is offered the
  site's revision, like any other copy that fell behind.
- The site's revision is unpacked beside the game's `guides` folder. If it cannot be moved
  into place after the old copy went to the Recycle Bin, it is left where it is and named.
- Nothing the site sends is read without a size limit; a cut-off answer is "unreachable".
- Not handled: the site refusing a revision number as too high (`revision`), which needs a
  site that lost revisions. The site's words are shown and nothing else is offered.

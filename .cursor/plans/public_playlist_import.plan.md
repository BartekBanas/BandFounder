---
name: Public playlist import map
overview: Write a GitHub-issue-ready feature description for linking public Spotify playlists to an Account's music profile, plus three glossary terms. Base is main; spotify-utils is testing-only and is not a source of helpers. All decisions were settled by grilling and a live Spotify API check; no wayfinder map is needed.
todos:
  - id: glossary
    content: "Create CONTEXT.md on main if missing; add Music profile, Linked playlist, Artist source"
    status: pending
  - id: feature
    content: "Write docs/features/link-public-playlist.md (GitHub-issue-ready)"
    status: pending
isProject: false
---

# Feature description: link a public Spotify playlist

All questions are answered, so this plan writes the destination directly. There is no map. Implementation is five slices in section 3.

**Base:** `main`. Do not branch from `spotify-utils` and do not copy playlist helpers from it (`parsePlaylistId`, `SpotifyPlaylistId`, playlist DTOs, Spotify utils page). Those exist only on the testing branch.

## 1. Glossary: [CONTEXT.md](CONTEXT.md)

`CONTEXT.md` is not on `main`. Create it there if missing, then add these terms (no implementation detail):

- **Music profile**: the artists and genre weights that represent an Account's music. _Avoid_: taste.
- **Linked playlist**: a public Spotify playlist an Account has imported. Its artists feed the music profile.
- **Artist source**: why an Artist is on an Account: Spotify sign-in, manual add, or a Linked playlist.

## 2. Feature description: `docs/features/link-public-playlist.md`

Sections:

- **Problem**: Spotify development mode allows only 5 allowlisted users to sign in, so most Accounts can't build a music profile from Spotify.
- **Solution**: paste a public playlist link. The backend reads the playlist with an app-only token (Client Credentials), and its artists join the music profile. This sits alongside Spotify sign-in.
- **Decisions**:
  - Input is an `open.spotify.com` URL (with or without `?si=`), a `spotify:playlist:` URI, a bare ID, or a `spotify.link` short URL.
    - Short links are resolved by following one redirect.
    - Only `spotify.link` to `open.spotify.com` redirects are followed.
    - Playlist-ID parsing is new on `main`. [Frontend/BandFounder/src/api/spotify.ts](Frontend/BandFounder/src/api/spotify.ts) has no `parsePlaylistId`; the backend has no `SpotifyPlaylistId`. Add parsing in this feature. Do not import it from `spotify-utils`.
    - The frontend can extract an ID from a URL, URI, or bare ID. `spotify.link` short URLs are resolved on the backend.
  - Any public playlist is accepted, not only ones the user owns.
  - Import happens once and is never re-synced.
  - Every artist counts equally, whatever its track count. Artists without genres are still added.
  - Caps: 10 Linked playlists per Account, and the first 1,000 tracks of each. Partial reads are noted in the summary.
  - Artist sources:
    - Every link from an Artist to an Account records its source(s).
    - An artist stays while at least one source still holds it.
    - Artists already linked today count as manual.
  - Removing a Linked playlist removes the artists that only it held.
  - "Clear music profile" also unlinks every Linked playlist.
  - Account backup and restore carry Linked playlists.
- **UI**:
  - A "Link playlist" entry in `UtilityDrawer` opens a modal.
  - The same modal lists Linked playlists, each with a remove button.
  - Success shows "Linked X: N new artists added".
  - Linking an already-linked playlist is rejected.
  - A private or not-found playlist is rejected with "Can't read this playlist. Make sure it's public."
  - An empty playlist links with 0 artists and counts toward the cap.
- **Evidence (Oct 17, 2026 live check)**: with the app-only token, a stranger's public playlist was readable through `/items` and `/tracks`. Batch `GET /artists?ids=` worked, and 15 of 20 artists had genres. This contradicts Spotify's Feb 2026 docs, which suggests the app is grandfathered.
- **Risks and fallback**:
  - Grandfathered access can end once Spotify sets its postponed cutoff date.
  - A server config switch changes the token for playlist reads to the app owner's stored sign-in token. There is no automatic failover.
  - Policy risk: Spotify's Developer Policy section III.13 forbids building user profiles from Spotify data. This is accepted, and it already applies to today's sign-in import.
  - Rate limits count over a rolling 30-second window and return 429 with `Retry-After`.
- **Out of scope**:
  - Other platforms.
  - Re-sync.
  - Track-count weighting.
  - Showing playlists on the profile.
  - Removing a single artist.
  - Finding genres from a source other than Spotify.

## 3. Tasks (from `main`)

Ship in this order. Each slice is one PR. Do not take helpers from `spotify-utils`.

1. **Artist source + Linked playlist model**
   Persist source(s) on each Artist–Account link. Existing links count as manual. Store Linked playlists on the Account. Backup and restore carry them.

2. **Read a public playlist (app-only token)**
   Parse URL / URI / bare ID on the frontend. Resolve `spotify.link` on the backend (one redirect, only to `open.spotify.com`). Fetch with Client Credentials. Cap at 1,000 tracks. Handle 429 (`Retry-After`), private/not-found, and empty playlists. Add the config switch that can use the app owner's stored sign-in token instead (no automatic failover).

3. **Link into the music profile**
   One-shot import, never re-synced. Every artist counts equally; artists without genres still add. Duplicate playlist rejected. Cap 10 per Account. Return "Linked X: N new artists added" (note partial reads). Empty playlist links with 0 artists and counts toward the cap.

4. **Unlink and clear**
   Removing a Linked playlist drops artists that only it held. "Clear music profile" also unlinks every Linked playlist.

5. **UtilityDrawer UI**
   "Link playlist" opens a modal. The modal lists Linked playlists with remove. Wire the success, duplicate, and "Can't read this playlist. Make sure it's public." copy.

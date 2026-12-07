# Played From Plex (Jellyfin)

A Jellyfin plugin that performs a one-way sync of played status, play
counts, and resume positions for Movies and TV Shows from a Plex Media
Server into Jellyfin.

If you enjoy Played From Plex, you can support its development:

<a href="https://buymeacoffee.com/jhuebel"><img src="https://img.shields.io/badge/Buy_Me_A_Coffee-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black" alt="Buy Me A Coffee"></a>

## Features

- Manual Plex connection (server URL + `X-Plex-Token`), with a "Test
  Connection" check in the settings page.
- Configurable mapping between Plex users (server owner, Home/managed
  users, and friends you've shared libraries with) and Jellyfin users, so
  multi-person households and shared servers sync correctly.
- Imports played/unplayed status, play count, last-played date, and
  in-progress resume position.
- Matches Plex items to Jellyfin items by external provider id
  (IMDb/TMDb/TVDb) first, falling back to normalized title + year matching
  when no provider id match exists.
- Additive by default: existing Jellyfin watched history is never cleared
  just because Plex lacks watched data for an item. This can be changed in
  settings ("Allow Plex to mark items unwatched in Jellyfin").
- Runs on a schedule (every 6 hours by default, editable from Jellyfin's
  Scheduled Tasks dashboard) or on demand via the "Sync Now" button in
  settings.

## Installing

1. Download the latest release zip (`PlayedFromPlexJellyfin-<version>.zip`)
   from [GitHub Releases](https://github.com/jhuebel/PlayedFromPlex-Jellyfin/releases/latest).
2. Extract it into your Jellyfin Server's `plugins/` directory as its own
   versioned subfolder, e.g. `plugins/PlayedFromPlexJellyfin_1.0.0.0/`,
   containing `PlayedFromPlexJellyfin.dll`, `meta.json`, and `thumb.png`
   side by side. This matches Jellyfin's plugin install convention: each
   plugin lives in its own versioned subfolder, not a loose DLL dropped
   directly in `plugins/`.
3. Restart Jellyfin Server. The plugin should appear under
   **Dashboard → Plugins** as "Played From Plex (Jellyfin)", with a
   settings page reachable from there.

To update, repeat the same steps with a newer release's zip (in a new
`PlayedFromPlexJellyfin_<version>/` folder), then restart Jellyfin Server
again. You can remove the old version's folder once the new one is
confirmed working.

## Configuring

1. Open the plugin's settings page and enter your Plex server's URL (e.g.
   `http://192.168.1.10:32400`) and an `X-Plex-Token` for the server owner
   account.
2. Click **Test Connection** to confirm the URL/token work, and to load the
   list of Plex users (owner + Home/managed users + friends).
3. Under **User Mappings**, click **Add Mapping** for each Plex user whose
   watched status you want imported, and pick the corresponding Jellyfin
   user.
4. Adjust **Sync Options** as needed, then **Save**.
5. Use **Sync Now** to run an immediate sync, or wait for the scheduled
   task (Dashboard → Scheduled Tasks → "Sync played status from Plex",
   default every 6 hours).

### A note on multi-user households and shared servers

Plex's `viewCount`/`viewOffset`/`lastViewedAt` fields are scoped to
whichever account token makes the request, so the plugin needs a
per-user token to see each mapped user's own watched data — it derives
this itself, from just the owner's token, no separate login needed from
anyone else:

- **Home/managed users**: exchanged for a per-user account token via
  Plex's Home-user switch, then exchanged again for a server-scoped
  access token (neither is persisted).
- **Friends** (separate Plex accounts you've shared a library with, not
  part of your Plex Home): their server-scoped access token is read
  directly from Plex's sharing records for this server — one step,
  since the owner already administers those grants.

## Building from source

Only needed if you want to build the plugin yourself instead of using a
release zip. Requires the .NET SDK (net9.0-capable, e.g. .NET 9 SDK).

```sh
dotnet build -c Release
```

This produces `src/PlayedFromPlexJellyfin/bin/Release/PlayedFromPlexJellyfin.dll`.
The plugin has no third-party runtime dependencies beyond the .NET BCL and
the Jellyfin server SDK, so `dotnet build` is sufficient — no `dotnet
publish` step is needed. Use a clean rebuild (delete
`src/PlayedFromPlexJellyfin/obj` and `bin` first) when verifying a version
bump.

To package it the same way the GitHub releases are built:

```sh
mkdir -p dist/PlayedFromPlexJellyfin_1.0.0.0
cp src/PlayedFromPlexJellyfin/bin/Release/PlayedFromPlexJellyfin.dll dist/PlayedFromPlexJellyfin_1.0.0.0/
cp src/PlayedFromPlexJellyfin/bin/Release/thumb.png dist/PlayedFromPlexJellyfin_1.0.0.0/
cp meta.json dist/PlayedFromPlexJellyfin_1.0.0.0/
```

The repo keeps two manifest files that must be bumped together with a
release: [build.yaml](build.yaml), which uses the schema Jellyfin's
plugin-repository tooling (`jprm`) expects if this is ever submitted to a
repository, and [meta.json](meta.json), which uses Jellyfin server's actual
`PluginManifest` schema (`assemblies` instead of `artifacts`, `version` as a
plain `"1.0.0.0"` string) — it's meta.json, not build.yaml, that ships
inside each versioned `plugins/` subfolder so Jellyfin can identify the
plugin by its fixed `guid` across upgrades instead of synthesizing one from
the folder name.

Bump `version`/`changelog`/`timestamp` in both [build.yaml](build.yaml) and
[meta.json](meta.json), and the
`AssemblyVersion`/`FileVersion`/`Version` properties in
[src/PlayedFromPlexJellyfin/PlayedFromPlexJellyfin.csproj](src/PlayedFromPlexJellyfin/PlayedFromPlexJellyfin.csproj)
together before packaging a new release, and make sure the
`Jellyfin.Controller`/`Jellyfin.Data` package versions (and `build.yaml`'s
`targetAbi`) still match a currently-supported Jellyfin server version —
an ABI mismatch shows up as "NotSupported" in the Dashboard rather than a
load failure. Install a self-built copy the same way as a downloaded
release: copy `dist/PlayedFromPlexJellyfin_1.0.0.0/` into Jellyfin's
`plugins/` directory and restart Jellyfin Server.

## Project layout

```
src/PlayedFromPlexJellyfin/
  Plugin.cs                           Plugin bootstrap (BasePlugin, IHasWebPages)
  Configuration/                      PluginConfiguration, user mapping model, settings page
  PlexClient/                         HTTP client for Plex Media Server + plex.tv account API
  Sync/                               Matching (provider id + title/year fallback) and the sync engine
  ScheduledTasks/                     Periodic sync task (IScheduledTask)
  Api/                                REST endpoints backing the settings page (test connection,
                                       list Plex users, sync now, status)
```

## Verification checklist

- [x] `dotnet build` / `dotnet build -c Release` succeed with no errors.
- [x] Plugin loads on a real Jellyfin Server (Dashboard → Plugins shows
      "Played From Plex (Jellyfin)" with status "Active" and a working
      icon/settings page).
- [x] Test Connection succeeds against a real Plex server/token, and the
      Plex user list correctly distinguishes the owner, Home/managed
      users, and friends.
- [x] Sync Now against a library with watched, in-progress, and unwatched
      items updates Jellyfin's played status/play count/last-played
      date/resume position to match Plex for the mapped (owner) user.
- [x] Re-running sync with no Plex-side changes is a no-op (no redundant
      writes).
- [x] The scheduled task appears in Dashboard → Scheduled Tasks with a
      6-hour default trigger.

All items above have been verified live against a real Plex Media Server
and a real Jellyfin Server (10.11.11), for the server owner's account
mapping: played status, play count, and last-played date (converted
correctly from Plex's Unix-seconds `lastViewedAt`) all round-tripped
correctly by provider id, a second immediate sync was a perfect no-op (0
movies/episodes updated), and the scheduled task registered with the
correct 6-hour `IntervalTrigger`. The Home-user and friend token-exchange
code paths (`SwitchToHomeUserTokenAsync`/`GetServerAccessTokenAsync`/
`GetFriendAccessTokenAsync`) were exercised for listing users but not yet
for a full sync — only an owner-mapped sync has been run end-to-end so
far.

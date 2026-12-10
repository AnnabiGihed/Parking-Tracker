# ADR-0043: Keep the driver's data and the reference data on the server, and run the phone without a database

- Status: Proposed
- Date: 2026-12-10
- Deciders: Gihed Annabi
- Supersedes: ADR-0024, ADR-0026 and ADR-0032, on acceptance
- Supersedes in part: ADR-0009 (the reference data rule and "the phone owns the card, places and parked car"),
  ADR-0015 (the device binding and "the driver's data stays on the phone"; mandatory sign-in and retention stay),
  on acceptance
- Related: ADR-0011, ADR-0018 (already superseded by ADR-0026), ADR-0042, ADR-0044, owner rules R1 and R13
  (`docs/plans/owner-rules-work-plan.md`, track T7)

## Context

On 2026-12-07 the owner set two rules that contradict accepted decisions:

- **R1.** The phone holds no data and no database; every value comes from the API.
- **R13.** No data in files of the solution or as raw data in the code, except seeding.

Today the phone keeps an encrypted SQLite database through sqlite-net-pcl (ADR-0026, `ParkingTracker.Persistence.Device`)
with the resident card, the saved places and favourites, the parking session with its timer, the vehicle, the device
owner binding and the sync state. The card, places and vehicle are copied to the server as one encrypted profile
document (ADR-0032); the parked car and the timer never leave the phone. Reference data (`city-sectors.json`,
`municipalities.json`, `tolerance-sectors.json`) is embedded in `ParkingTracker.Infrastructure` and linked into the
jobs host (`CityDocumentSources`). In `Upstream` mode, still the default for every account (ADR-0039), the phone reads
the public sources itself and falls back to them in `ApiWithUpstreamFallback` (ADR-0024). ADR-0042 already moves the
vehicle to `/api/v1/me/vehicle` and its make list to seed data; this ADR does the same for everything else.

Forces:

- **Honesty.** Never FREE without confirmed data; any missing source gives CAN'T VERIFY (ADR-0009, ADR-0024). Removing
  the local copy must not create a path that answers from old data.
- **Background detection without network.** The `ParkingWatcher` detects a stop from activity transitions and fixes
  on the phone (ADR-0033). The timer alarm is held by Android `AlarmManager`, which forgets it at reboot. Both must keep
  working, or fail visibly, when the network drops.
- **Sensitive data.** Card number, plate, home and work addresses and now the parked position identify a person. The
  server already holds the first three, encrypted with `profile_key` (ADR-0032); the parked position is new.
- **Every merge ships** (server deploy and APK release); old app versions stay in use until `minimumAppVersion` is
  raised, so each step must leave production consistent with the previous app.
- **Licence question Q1** is still open: until the upstream licences allow redistribution, API-served parking data
  does not reach the public (architecture v2, S10). Removing the upstream path from the phone depends on it.
- **The parity-tested decision engine** (20 recorded scenarios) runs on the phone over ports; only adapters change.
- One owner, few users, one VPS without an SLA.

## Decision

We move every value the phone stores to the API, keep nothing on the phone's disk except sign-in tokens and a short,
named list of device settings, and remove `ParkingTracker.Persistence.Device`. The spot decision stays on the phone,
fed only by the API.

### 1. Account resources on the server

Each resource is its own row per account, encrypted with AES-256-GCM under `profile_key` (current and previous key for
rotation) exactly as ADR-0032 describes, with an associated-data **purpose** of its own (`card`, `places`,
`parking-session`), so a payload cannot be moved between resources, accounts, revisions or schema versions. Every row
carries `account_id` (foreign key, cascade delete), `revision` (concurrency token), `schema_version`, `key_id`,
`payload` and `updated_on` (day precision). All routes need a sign-in and use the `profile` rate limit.

| Resource and table | Routes (`/api/v1`) | Rules |
| --- | --- | --- |
| Card, `account_cards` | `GET`, `PUT`, `DELETE /me/card` | As `/me/vehicle` (ADR-0042): strong `ETag` = revision, `304`, `PUT` with `If-Match` or `If-None-Match: *`, `DELETE` with `If-Match`, `428` without a precondition, `412` when stale |
| Places, `account_places` (one document: home, work, favourites) | `GET /me/places`; `PUT`, `DELETE /me/places/home` and `/me/places/work`; `POST /me/places/favourites`; `PUT`, `DELETE /me/places/favourites/{id}` | Every write carries `If-Match` with the revision of the places document (an account without a row has revision `0`); the server applies the command on the current document, so a write changes one item and never replaces the list; at most 50 favourites; one home and one work; coordinates inside the Brussels region; the server creates favourite ids |
| Parking session, `account_parking_sessions` (at most one, with its timer) | `GET`, `PUT`, `DELETE /me/parking-session`; `PUT`, `DELETE /me/parking-session/timer` | Same preconditions as the card; the body holds the position, accuracy, `parkedAt`, the place label and the decision **as codes** (verdict and reason key with arguments, ADR-0044), never as a sentence; on a `412` the phone re-reads and writes again only when its `parkedAt` is newer; ending the session deletes the row (no history) |
| Preferences, `account_preferences` (plain columns, not sensitive) | `GET`, `PUT /me/preferences` | Appearance, navigation app, map layers; ADR-0044 adds the language. Whichever of the two ADRs is built first creates the resource |

- A parking session that is older than 30 days and has no running timer is deleted by the daily account clean-up, so
  a forgotten car does not leave a position on the server.
- Account deletion deletes every row in the transaction that deletes the account; the erasure re-apply after a restore
  covers the new tables. The privacy notice names the parked position, its purpose and retention before the phone
  release that uploads it.
- **From the profile document.** The first access to `/me/card` or `/me/places` of an account that still has an
  `account_profiles` row splits it, in one transaction, into the card and places rows and marks the profile as moved
  (the vehicle already moves through ADR-0042). From then on `GET /me/profile` composes its document from the new
  rows, so an old app sees the server's truth, and `PUT /me/profile` ignores the moved sections and answers `200`, so
  an old app loses its edits until `minimumAppVersion` is raised (the trade-off accepted in ADR-0042).

### 2. Reference data as published data

- Three region sources join the snapshot pipeline of ADR-0011: `Municipalities`, `CitySectors` and `ToleranceSectors`,
  each with its row table keyed `(SnapshotId, Ordinal)`, the usual publication guard, approval and cleanup, and a
  freshness policy that never answers `503` (they change a few times a year; the answer carries `asOf`).
- **Seeding, once.** The three JSON files move out of the phone's Infrastructure project into the server's seeding
  folder (`ParkingTracker.Persistence.EntityFrameworkCore/Seeding/`, the exception R13 allows, next to
  `vehicle-makes.json` of ADR-0042). A `ReferenceDataSeeder` in the jobs host publishes them as version 1 when a
  source has no published snapshot, through the same guard, and does nothing otherwise. A seed file changes only by
  adding a new seed version; the seeder never overwrites a published snapshot.
- **Refresh by jobs.** The existing City documents job already detects a changed City PDF by its fingerprint. A new
  job `refresh:city-sectors` rebuilds the City sectors from the downloaded PDFs (a C# port of
  `tools/build_city_sectors.py`, with the street-count checks of `tools/verify_sectors.py` as its guard) and publishes
  them as a new snapshot that needs approval when the guard rejects it. Municipalities and tolerance agreements have no
  machine-readable source: they change by a new seed version, reviewed in a pull request. `CityDocumentSources` reads
  the document list from the published `CitySectors` snapshot instead of its embedded copy.
- **API.** `GET /api/v1/reference-data` answers the three sets in one body with `asOf` per source, a strong `ETag`
  (hash of the snapshot ids), `304`, `Cache-Control: private, no-cache`, on the `data` rate limit. One request
  replaces the three embedded files because `IReferenceData` already returns the whole `ReferenceDataSet`.
- The `IReferenceData` port becomes asynchronous (`GetReferenceDataAsync`); a failure gives the new code
  `ReferenceData.Unavailable`, which the decider treats as a failed source (CAN'T VERIFY), never as an empty set.

### 3. One data path: the API

- `Api` becomes the only data source mode once Q1 is answered yes. The upstream clients, the mode-switching ports, the
  fallback pipeline behavior and the `dataSourceMode` handling leave the phone. They move to
  `ParkingTracker.Infrastructure.Upstream` for the shadow comparison (ADR-0037) as long as it runs.
- The honesty rules of ADR-0024 that concern the API stay and are restated here so that ADR-0024 can be superseded:
  every non-success outcome of an API call (12 s timeout, connection or TLS failure, a `401` that a refresh does not
  fix, `429`, `5xx`, `503` `parking-data-stale`, an unparseable body, a `verifiedAt` older than the maximum age by the
  phone's clock) is a failed source, `ParkingApi.Unavailable` or `ParkingApi.Stale`, never FREE and never an earlier
  answer. Network errors never sign the user out.
- `GET /client-config` keeps answering `dataSourceMode` (always `Api`) until `minimumAppVersion` excludes the apps that
  read it.

### 4. What the phone keeps

| Where | What | Why |
| --- | --- | --- |
| Android keystore (`SecureStorage`) | `pt.session` (access and refresh tokens) | Sign-in must survive a restart; not application data |
| Android `AlarmManager` | The scheduled timer reminders | Held by Android, not by the app |
| `Preferences` | `pt.alertsEnabled`, `pt.permissionSnooze`, `pt.welcomeSeen`, and the language mirror of ADR-0044 | Device state: the boot receiver must know offline whether to start the watcher; the permission state belongs to this phone. **Needs the owner's agreement (question 2)** |
| Memory, for the life of the process | The reference data set, the card, the places, the parking session, the vehicle, the preferences, the client configuration, and at most one pending session write | See section 5 |

Nothing else is written to disk. The client-configuration cache in `Preferences` (`PreferencesClientConfigCache`) is
removed: an offline start uses the built-in defaults until the API answers.

### 5. Offline behaviour

| Situation | Behaviour |
| --- | --- |
| A screen opens without network and the value is in memory | The screen shows the copy in memory with "Offline, last loaded at HH:MM"; edits are refused with "No connection, not saved" |
| A screen opens without network and nothing is in memory (cold start) | The screen says "No connection" with a retry; nothing is invented |
| Card, places, vehicle or preferences edited without network | Refused; no queued write. These edits are rare and a silent queue lost with the process would be worse |
| Spot check, free-spot search, map layers without network | CAN'T VERIFY with "No connection", as today; data in memory never produces FREE, because the zones and rules always come from a fresh API answer |
| The watcher detects a stop without network | Detection runs on the phone as before. The decision is CAN'T VERIFY "No connection"; the phone posts one notification "Parked at HH:MM. No connection: can't check this spot yet", keeps the session as the single pending write in memory and, when the network returns while the process lives (the foreground service keeps it alive while alerts are on), writes the session and decides again. If the car is still parked and less than 15 minutes have passed, it updates the same notification silently with the answer; otherwise it updates nothing, so the network coming back never makes noise (R2) |
| Timer started or ended without network | The alarm is scheduled or cancelled on the phone at once, so the reminder works offline; the session write is the pending write (latest wins) |
| "I left" or "You drove away" without network | Alarms cancelled at once; the pending write becomes the delete |
| Phone restarts | The boot receiver starts the watcher service when alerts are on; the service reads `/me/parking-session` and schedules the reminders. Without network it waits for the network callback. With alerts off, the reminders come back when the app is next opened. **A reminder due before either happens is lost (question 3)** |
| The process dies with a pending write | The write is lost; the next open shows the server's state. Accepted: no disk queue under R1 (question 3) |
| Another phone changed the session meanwhile | The pending `PUT` gets `412`; the phone re-reads and writes only when its `parkedAt` is newer |

### 6. Moving the data of current users

- **Release A** (the phone on API stores) runs `MoveDeviceDataToAccount` once, after sign-in, only when the device
  owner hash equals the signed-in account (the binding of ADR-0032): one last profile sync with the existing merge
  rules (it uploads unsynced card and places changes), then the parking session and its timer with
  `If-None-Match: *` (on `412` the newer `parkedAt` wins), then the marker `pt.accountMove` in `Preferences`. A failure
  keeps the database and retries at the next start, at most three times. Data that cannot be decrypted (a lost key)
  is not moved; the user enters the card again, as today. A phone bound to another account uploads nothing.
- **Release B** (after `minimumAppVersion` reached release A) deletes, at start, `parkingtracker.db` and its journal
  files, `pt.dbKey`, the old `pt.card`, `pt.car`, `pt.timer` and migration markers, and the Capacitor WebView storage
  left by v1.0.x (ADR-0008 kept it untouched; R1 now removes it). A phone that jumps from before release A straight to
  release B loses data that was never synced; the user enters it again.

### 7. Order of removal

1. Server resources and reference data are added; nothing on the phone changes.
2. Release A switches the phone's ports (`ISettingsStore` card, car and timer, `IPlacesStore`, `IVehicleStore`,
   `IReferenceData`) to API stores and stops the profile sync; the database is only read by the move.
3. `minimumAppVersion` is raised to release A once it is published.
4. Release B deletes the database and keys and removes `ParkingTracker.Persistence.Device`, its test projects,
   the schema steps, `FieldCipher`, the device key store and probe, `ProfileSyncService` and its trigger, the device
   owner binding, `LegacyDataMigration`, `SettingsToDatabaseMigration`, sqlite-net-pcl, and the database entries of
   the backup rules.
5. The server removes `/me/profile` and drops `account_profiles` once no unmoved profile is left.
6. After Q1: `Api` for everyone, then the upstream path leaves the phone (section 3).

### 8. Superseded decisions

- **ADR-0026** (sqlite-net-pcl on the phone) and **ADR-0032** (one synced profile document): superseded whole.
- **ADR-0024** (upstream fallback): superseded whole; its honesty rules are restated in section 3.
- **ADR-0009**: superseded in part. Its decision (a data API, the decision on the phone) stays; "reference data is
  JSON embedded in `ParkingTracker.Infrastructure`" and "the phone owns the card, places and parked car" end.
- **ADR-0015**: superseded in part. Mandatory sign-in and retention stay; "what syncs: nothing" (already replaced by
  ADR-0032), the device database binding and the wipe on another account end, because the phone keeps nothing to wipe.
- **ADR-0018** is already superseded by ADR-0026 and gets no new status.

## Consequences

### Positive

- The phone has no database, no encryption key of its own, no sync and no merge; a new phone or a second phone shows
  the same data at once.
- Every embedded data file leaves the solution; reference data changes without an app release.
- About 2.8 MB and the cold-start cost of the database leave the APK; the start-up gate loses three migration steps.
- One data path (the API) to test instead of two once Q1 allows it.
- The parked position on the server prepares T9 and T10 (state model, availability), which need it there.

### Negative

- Every screen except the map frame needs the network the first time it opens in a process; offline the app shows
  only what it loaded earlier in the same process.
- A queued parking or timer write is lost when the process dies offline, and a timer reminder is lost when the phone
  restarts without network until a network or an app open.
- The server now holds the parked position of identified users; a full server compromise exposes it (the encryption
  protects only against a database-only leak, as in ADR-0032).
- More endpoints, tables, cipher purposes and erasure paths to test and back up.
- Old app versions lose card and places edits between the server release and the raised `minimumAppVersion`.
- Rebuilding the City sectors in C# duplicates `tools/build_city_sectors.py` until the Python tool is retired.
- Removing the upstream fallback means a VPS outage is CAN'T VERIFY everywhere; it is blocked until Q1 is answered.

## Alternatives considered

- **Keep the phone database as a cache.** Rejected: contradicts R1, and keeps the encryption, sync and merge code.
- **A disk queue for offline writes (a file or `Preferences`).** Rejected: it is application data on the phone; the
  in-memory queue covers the case that matters (the foreground service keeps the process alive).
- **Keep the profile document and extend it with the parking session.** Rejected: whole-document writes need a full
  local copy to avoid clearing sections, which is exactly what R1 removes; per-resource commands need none.
- **Move the decision to the server (`POST /spot-decisions`).** Considered: it would send fewer requests and let the
  engine change without an app release. Rejected for this track: the map needs the layer data on the phone anyway,
  every position the user checks would reach the server, and the parity suite would run against a deployed service.
  It can be reopened with T9 or T10.
- **Reference data as EF Core `HasData` in a migration.** Rejected: migrations would carry 100 KB of rows, and a
  change would be a schema migration instead of a reviewed snapshot with a guard.
- **Leave tolerance and municipality data in code.** Rejected by R13.

## Delivery steps

Each step is one pull request that leaves production consistent; phone steps include an emulator run on the owner's
PC (ADR-0027).

| # | Step | Tests |
| --- | --- | --- |
| 1 | Design: this ADR, architecture v2 sections 5.5, 5.8 and 5.9, the privacy notice text for the parked position | Markdown checks |
| 2 | Reference data on the server: sources, row tables, migration, grants, seed files moved, `ReferenceDataSeeder`, `GET /reference-data`; jobs read the City document list from the table | Seeder idempotence and "never overwrite" on Testcontainers PostgreSQL; seeded rows equal the files (street counts per sector, SHA-256 per City source, as the current reader tests); API contract snapshot, `ETag` and `304`; jobs test that the document list matches today's |
| 3 | `account_cards` and `account_places` with their cipher purposes, routes, commands and the profile split | Domain tests (one home, one work, 50 favourites, Brussels box); handler tests; E2E for `428`, `412`, `304`, `If-None-Match: *` races; a payload copied to another purpose, account or revision fails to decrypt; the split is idempotent and `GET /me/profile` composes from the rows; erasure removes every row |
| 4 | `account_parking_sessions` (with timer, decision as codes) and `account_preferences`, routes, the 30-day clean-up | Domain tests (an ended session has no timer); E2E preconditions and the "newer `parkedAt` wins" rule; clean-up job test; erasure |
| 5 | Phone: asynchronous `IReferenceData` and `ApiReferenceData` with its memory cache; embedded JSON removed from the phone | Unit tests: `ETag` revalidation, failure gives `ReferenceData.Unavailable` and CAN'T VERIFY; parity suite green on API-served reference data; emulator spot check |
| 6 | Phone release A: API stores behind the existing ports, the memory cache and the single pending write, the network-return flush, the boot path through the API, `MoveDeviceDataToAccount`, profile sync off, client-config cache removed | Unit tests for every row of the offline table in section 5 (fake API and clock); move tests (owner mismatch uploads nothing, lost key skips, three attempts); emulator scenarios: park offline then network back (one notification, then a silent update), timer set offline fires, restart with and without network, upgrade leg from the previous release with seeded data |
| 7 | Raise `minimumAppVersion` to release A | Config validation test |
| 8 | Phone release B: start-up deletion of the database, key, old keys and Capacitor storage; removal of `Persistence.Device`, its tests, sqlite-net-pcl and the related services | Emulator upgrade leg checks the files and keys are gone; a test that the Release APK contains no sqlite-net assembly; size and cold-start measured as in ADR-0026 |
| 9 | Server: remove `/me/profile` and drop `account_profiles` after a check that no unmoved profile remains | Migration test; OpenAPI snapshot; erasure tests |
| 10 | After Q1: `Api` for everyone through configuration, then the upstream path and mode switching leave the phone | Emulator API-failure scenarios (down, `429`, `5xx`, stale) give CAN'T VERIFY; parity suite in API mode |
| 11 | `refresh:city-sectors` job (C# port of the Python builder) | Parser tests on recorded City PDFs against today's `city-sectors.json`; guard rejects a drop in street counts; job test on Testcontainers |
| 12 | `shadow-points.json` becomes seed data of the shadow schema (R13) | Seeder test; shadow comparison unchanged |

## Questions for the owner

1. Is Q1 (redistribution of the upstream data) answered? Steps 1 to 9 do not need it; step 10 does.
2. May the phone keep the four device settings of section 4 in `Preferences` (alerts on, permission snooze, welcome
   seen, language mirror)? Without them the boot receiver cannot start the watcher offline.
3. Do you accept that a parking or timer change made offline is lost if the app is killed before the network returns,
   and that a reminder is lost after a phone restart without network?
4. Do you accept keeping the parked position on the server (encrypted, no history, deleted when the session ends or
   after 30 days), with the privacy notice updated first?
5. Do you agree that the spot decision stays on the phone, fed only by the API (R1 read as "data", not "code")?
6. City sectors: port the PDF builder to C# (step 11), or keep the Python tool and publish each change as a new seed
   version? Tolerances and municipalities: seed versions only?

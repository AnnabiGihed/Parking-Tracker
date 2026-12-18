# ADR-0043: Keep the driver's data and the reference data on the server, and run the phone without a database

- Status: Accepted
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

Today the phone keeps an encrypted SQLite database through sqlite-net-pcl (ADR-0026,
`ParkingTracker.Persistence.Device`)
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
- **Licence question Q1** is answered (2026-12-11): the API may serve the upstream data, so `Api` can be the mode for
  everyone.
- **One release.** All delivery steps 2 to 12 ship in one pull request and one merge, which deploys the server and
  releases the APK. The server goes first, and the release must stay consistent with its own rollback to the previous
  API.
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
- **From the profile document.** Two paths split an `account_profiles` row, in one transaction, into the card and
  places rows (the vehicle already moves through ADR-0042) and mark the profile as moved:
  - an idempotent job in the jobs host, about one hour after a healthy jobs gate (the eager split);
  - the first access to `/me/card` or `/me/places` of an unmoved account (the lazy split).

  The split stores the revision it moved. When a higher revision appears later (an old app wrote before the phone
  moved), the next split run splits again. The encrypted payload of a moved profile is kept for 30 days, then emptied
  by the daily clean-up. From the split on, `GET /me/profile` composes its document from the new rows, so an old app
  sees the server's truth. `PUT /me/profile` on a moved profile answers `409` with the problem type `profile-moved`;
  the old app keeps the edit dirty and shows "Not saved", so nothing is lost silently (this replaces the silent `200`
  accepted in ADR-0042 for the vehicle).
  (Follow-up B changed this: the vehicle has its own table, the payload is emptied when the move has copied it, and
  `/me/profile` is gone; see its delivery notes.)
- **Capability flag.** `GET /client-config` gains `accountResources: true`. The new APK starts the move and uses its
  API stores only when it sees the flag; without it (a rollback to the previous API) it moves and deletes nothing.
- **App version per account.** The server records the app version of each account from a request header. The owner
  uses it to decide when the follow-up pull request of section 7 can remove the reader code.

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

- `Api` is the data source mode for everyone: `DataSourceMode` and `OwnerDataSourceMode` are both set to `Api`. The
  upstream fallback code stayed in the first APK, dormant, behind `dataSourceMode` as a configuration kill switch, and
  left the phone with the reader-code follow-up of section 7 (done, see the delivery notes of follow-up A). The
  upstream clients stay in
  `ParkingTracker.Infrastructure.Upstream` for the shadow comparison (ADR-0037) as long as it runs.
- The phone tells "Server unavailable" (the API answered with a failure, `5xx`, `429`, `503`) apart from "No
  connection" (no network). Both are CAN'T VERIFY.
- The honesty rules of ADR-0024 that concern the API stay and are restated here so that ADR-0024 can be superseded:
  every non-success outcome of an API call (12 s timeout, connection or TLS failure, a `401` that a refresh does not
  fix, `429`, `5xx`, `503` `parking-data-stale`, an unparseable body, a `verifiedAt` older than the maximum age by the
  phone's clock) is a failed source, `ParkingApi.Unavailable` or `ParkingApi.Stale`, never FREE and never an earlier
  answer. Network errors never sign the user out.
- `GET /client-config` keeps answering `dataSourceMode` (`Api`) and the new `accountResources` field. Old apps read the
  mode and so also use the API; the field is the capability marker of section 1.

### 4. What the phone keeps

| Where | What | Why |
| --- | --- | --- |
| Android keystore (`SecureStorage`) | `pt.session` (access and refresh tokens) | Sign-in must survive a restart; not application data |
| Android `AlarmManager` | The scheduled timer reminders | Held by Android, not by the app |
| `Preferences` | `pt.alertsEnabled`, `pt.permissionSnooze`, `pt.welcomeSeen`, the language mirror of ADR-0044 and `pt.accountMove` (`<ownerHash>:moved`, then `<ownerHash>:deleted`) | Device state: the boot receiver must know offline whether to start the watcher; the permission state belongs to this phone; the marker records the move of section 6 (accepted by the owner, question 2) |
| Memory, for the life of the process | The reference data set, the card, the places, the parking session, the vehicle, the preferences, the client configuration, and at most one pending session write | See section 5 |

Nothing else is written to disk, apart from the old data until section 6 deletes it. The client-configuration
cache in `Preferences` (`PreferencesClientConfigCache`) is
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
| Phone restarts | The boot receiver starts the watcher service when alerts are on; the service reads `/me/parking-session` and schedules the reminders. Without network it waits for the network callback. With alerts off, the reminders come back when the app is next opened. A reminder due before either happens is lost (accepted, question 3) |
| The process dies with a pending write | The write is lost; the next open shows the server's state. Accepted: no disk queue under R1 (question 3) |
| Another phone changed the session meanwhile | The pending `PUT` gets `412`; the phone re-reads and writes only when its `parkedAt` is newer |

### 6. Moving the data of current users

**On the server (first, in the same deploy).** The migrator adds only additive tables and grants; the API starts and
passes its health gate; then `ReferenceDataSeeder` runs. `GET /reference-data` answers `503` until it has seeded, and
the phone shows CAN'T VERIFY meanwhile. Nothing is dropped or deleted in this deploy, so a rollback to the previous API
still works.

**On the phone, the move.** It runs inside the start-up gate, bounded to about 15 s, and continues in the background
after that. It runs only when `accountResources` is seen and the signed-in account hash equals `device_owner`. It reads
the database, `pt.card`, `pt.car`, `pt.timer` and the Capacitor storage, then:

- uploads the card, places and vehicle sections that are dirty, each with `If-Match`;
- re-reads the favourites and removes duplicates by label and coordinates (about 1 m) before it adds the missing ones;
- writes the parking session and its timer with `If-None-Match: *`; on `412` the newer `parkedAt` wins;
- counts as successful only when every write answered `2xx` with an `ETag` and a read-back `GET` matches; then it
  writes the `Preferences` value `pt.accountMove = <ownerHash>:moved`.

**On the phone, the deletion.** A separate, idempotent start-up step, run only when the marker hash equals the current
owner: it deletes `parkingtracker.db` and its journal files, `pt.dbKey`, the old keys (`pt.card`, `pt.car`, `pt.timer`
and the migration markers) and the Capacitor WebView storage left by v1.0.x (ADR-0008 kept it; R1 now removes it), then
writes `:deleted`.

**Failures.**

- Transient failures (network, `5xx`, `429`, `404` from an old server, key unavailable) retry at start, resume and
  network return, and never delete anything.
- Permanent failures (`400`, `413`) get three tries, then the phone shows "Saved data not moved, retry", keeps the
  database and logs the cause.
- A lost key moves only the readable fields; the user enters the rest again, as today.
- A phone bound to another account uploads nothing and keeps its database until the user chooses "Remove from this
  phone" or the bound account signs in.

### 7. One release and its follow-ups

One pull request carries delivery steps 2 to 12. Its merge deploys the server first, then releases the APK.

1. **Server first.** Section 6 describes the order; the APK release waits for a successful deploy (a workflow change,
   step 13). Until that change exists, the owner merges outside the deploy window 02:30 to 05:00; the capability flag
   of section 1 is the safety net, because an APK that meets a server without it moves and deletes nothing.
2. **Dated minimum.** `minimumAppVersion` is not raised at deploy. The configuration holds `MinimumAppVersion` (latest
   plus one) and `MinimumAppVersionEffectiveOn` (merge plus 7 days); the validator accepts the pair. The owner checks
   that the release exists before that date.
3. **Follow-up pull request A (reader code).** When the recorded app versions show that no account still runs a build
   with the reader, it removes `Persistence.Device`, its test projects, sqlite-net-pcl, the schema steps,
   `FieldCipher`, the device key store and probe, `ProfileSyncService` and its trigger, the device owner binding,
   `LegacyDataMigration`, `SettingsToDatabaseMigration`, the upstream fallback code and the database entries of the
   backup rules, and adds the test that the Release APK contains no sqlite-net assembly. Data deletion therefore ships
   now (step 8); code removal is this follow-up.
4. **Follow-up pull request B (profile).** The vehicle gets its own table `account_vehicles`, like `account_cards`
   (encrypted payload with the purpose `vehicle`, revisions, `ETag`, tombstones, rights in `grants.sql`); each vehicle
   is
   copied out of the `account_profiles` payload and `/me/vehicle` is served from the new table. `/me/profile` is
   removed.
   It ships in two releases, because the copy needs the profile key that only the API host holds, and the migrator runs
   before the API starts: **release 1** creates `account_vehicles` (migration `AddAccountVehicles`), copies the vehicles
   and empties the payloads in the API host, and removes `/me/profile` and the reduction pass; **release 2** drops
   `account_profiles` in a later migration that refuses to run while any row is unmoved or still holds a payload, so it
   can only run after release 1 has run its maintenance pass. One release cannot do both: its migrator would meet the
   guard before the API could copy anything.

**Risks.** While `Api` is set for everyone, a VPS outage gives CAN'T VERIFY for everyone, because the dormant fallback
is off. The owner merges only after the shadow check of 2026-12-18 passes.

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
- One data path (the API) to test instead of two; the dormant fallback leaves with follow-up A.
- The parked position on the server prepares T9 and T10 (state model, availability), which need it there.

### Negative

- Every screen except the map frame needs the network the first time it opens in a process; offline the app shows
  only what it loaded earlier in the same process.
- A queued parking or timer write is lost when the process dies offline, and a timer reminder is lost when the phone
  restarts without network until a network or an app open.
- The server now holds the parked position of identified users; a full server compromise exposes it (the encryption
  protects only against a database-only leak, as in ADR-0032).
- More endpoints, tables, cipher purposes and erasure paths to test and back up.
- Old apps' edits of the card and places are refused visibly (`409`, "Not saved") after the split, until they
  update; the dated minimum gives them 7 days.
- The Python builder `tools/build_city_sectors.py` is deleted; the C# job is the only way the City sectors are rebuilt.
- No upstream fallback is active while `Api` is set: a VPS outage is CAN'T VERIFY everywhere. The kill switch
  (`dataSourceMode`) was removed with follow-up A.
- The old data stays on a phone that is bound to another account, or whose move keeps failing, until the user acts.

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

Steps 2 to 13 ship in one pull request and one merge; the server deploys first and the APK is released by the same
merge. The two follow-ups are separate pull requests. Phone steps include an emulator run on the owner's PC (ADR-0027).

| # | Step | Tests |
| --- | --- | --- |
| 1 | Design: this ADR, architecture v2 sections 5.5, 5.8 and 5.9, the privacy notice text for the parked position | Markdown checks |
| 2 | Reference data on the server: sources, row tables, migration, grants, seed files moved, `ReferenceDataSeeder`, `GET /reference-data` (`503` until seeded); jobs read the City document list from the table | Seeder idempotence and "never overwrite" on Testcontainers PostgreSQL; seeded rows equal the files (street counts per sector, SHA-256 per City source, as the current reader tests); API contract snapshot, `ETag` and `304`; jobs test that the document list matches today's |
| 3 | `account_cards` and `account_places` with their cipher purposes, routes, commands, `accountResources` in `/client-config`, `409 profile-moved`, the eager and lazy profile split | Domain tests (one home, one work, 50 favourites, Brussels box); handler tests; E2E for `428`, `412`, `304`, `409`, `If-None-Match: *` races; a payload copied to another purpose, account or revision fails to decrypt; the split is idempotent, re-splits on a higher revision and `GET /me/profile` composes from the rows; erasure removes every row |
| 4 | `account_parking_sessions` (with timer, decision as codes) and `account_preferences`, routes, the 30-day clean-up, the app version per account | Domain tests (an ended session has no timer); E2E preconditions and the "newer `parkedAt` wins" rule; clean-up job test; erasure |
| 5 | Phone: asynchronous `IReferenceData` and `ApiReferenceData` with its memory cache; embedded JSON removed from the phone | Unit tests: `ETag` revalidation, failure gives `ReferenceData.Unavailable` and CAN'T VERIFY; parity suite green on API-served reference data; emulator spot check |
| 6 | Phone: API stores behind the existing ports, the memory cache and the single pending write, the network-return flush, the boot path through the API, the move and the separate deletion step of section 6, profile sync off, client-config cache removed, "Server unavailable" apart from "No connection" | Unit tests for every row of the offline table in section 5 (fake API and clock); move tests (owner mismatch uploads nothing, lost key skips, transient failures never delete, three permanent tries, read-back mismatch, favourites dedupe, no `accountResources` moves nothing); emulator scenarios: park offline then network back, timer set offline fires, restart with and without network, upgrade leg from the previous release with seeded data |
| 7 | Dated minimum: `MinimumAppVersion` = latest + 1 and `MinimumAppVersionEffectiveOn` = merge + 7 days; `DataSourceMode` and `OwnerDataSourceMode` = `Api` | Config validation test (the pair is accepted; a date without a version is refused) |
| 8 | Data deletion on the phone (section 6); the code removal is follow-up A | Emulator upgrade leg checks the files and keys are gone after `:moved`, and kept on failure and on an owner mismatch |
| 9 | Profile payload clean-up (30 days, daily job); the guarded drop of `account_profiles` is follow-up B | Clean-up job test; follow-up B's migration test refuses an unmoved or non-empty row |
| 10 | Emulator API-failure scenarios in `Api` mode | Down, `429`, `5xx`, stale give CAN'T VERIFY; parity suite in API mode |
| 11 | `refresh:city-sectors` job (C# port of the Python builder) | Parser tests on recorded City PDFs against today's `city-sectors.json`; guard rejects a drop in street counts; job test on Testcontainers |
| 12 | `shadow-points.json` becomes seed data of the shadow schema (R13) | Seeder test; shadow comparison unchanged |
| 13 | Workflow: the APK release waits for a successful deploy | Workflow run on a test branch |
| F-A | Follow-up A: reader-code removal and the "no sqlite-net in the Release APK" test; size and cold start measured as in ADR-0026. Done in code (see "Delivery notes (follow-up A)"); the merge waits for the checks named there | As described in section 7; `tools/ci/apk-sqlite-guard.sh` with `tools/ci/tests` |
| F-B | Follow-up B: `account_vehicles` and the copy, remove `/me/profile` (release 1, done); drop `account_profiles` (release 2, done, unconditional) | Release 1: copy tests, `/me/vehicle` on the new table, erasure, OpenAPI snapshot. Release 2: migration test of the drop (no guard, by the owner's decision) |

### Delivery notes (steps 3, 4 and 9, server side)

- The eager split and the 30-day clean-up run as a hosted service in the API host (`AccountMaintenanceService`), not in
  the jobs host: only the API host has the profile key and the rights on the account tables, and the jobs host
  deliberately has neither. Moving the work to the jobs host would give it the key and those rights.
- Superseded by follow-up B, release 1 (below): the vehicle stayed in the `account_profiles` payload until it had a
  resource, and the 30-day clean-up reduced the payload to the vehicle. It now has `account_vehicles`; the move copies
  it there and empties the payload at once, and the reduction pass is gone.
- A deleted card and a cleared parking session stay as tombstone rows (empty payload, revision raised), so revisions
  never
  restart. The composed `GET /me/profile` and its `ETag` went with the route (follow-up B).
- The split leaves a profile unsplit when its key is not configured (it is retried), and marks it moved without rows
  only
  when the payload is damaged for good. A maintenance pass runs on one instance at a time (an advisory lock) and skips
  a profile that failed today (`MaintenanceFailedOn`).
- The parking session clean-up measures the age from the day of the last write, because the park time is encrypted.
- The app version per account (step 4) is not stored yet: the header that carries it is not settled.
- `PUT /me/preferences` merges field by field and `Language` is nullable; the previous release cannot read a row
  without a language.

### Delivery notes (follow-up B, release 1)

- `account_vehicles` (migration `AddAccountVehicles`) follows `account_cards`: `AccountVehicle` is an
  `EncryptedAccountResource` with the purpose `vehicle`, the document is the `ProfileVehicleSection` of the contract,
  `/me/vehicle` keeps its contract and its `ETag` and tombstone rules, and `grants.sql` and the erasure list the table.
- The copy is part of the move of `ProfileSplitter`, so it runs in the API host (lazily on the first access of the card,
  the places or the vehicle, and in the daily pass), where the key is. It copies the vehicle only when the account has
  no
  vehicle row, a tombstone included: a vehicle written first wins, and a deleted vehicle stays deleted, unless the
  vehicle
  of the profile is newer (an older release wrote it after a rollback), which then replaces the row at a higher
  revision. The copied row starts at the revision of the profile plus one, so an old `ETag` gets a `412` and the phone
  reads again (`ApiVehicleStore` reads again and repeats the edit once). The payload is emptied in the same save, also
  when it holds no vehicle; only a payload whose authentication tag does not match is emptied without rows (nobody can
  read it). A key that is not configured, or a payload that decrypts but is not a document this release reads, keeps
  the payload and fails the account, which the next day retries. Two moves that race (the lazy access and the pass) end
  in one winner: the loser starts again and finds the profile moved; the pass lock is not taken on the lazy path,
  because it would make a request wait for a pass.
- The reduction pass (`ReduceProfile`, `ListProfilesToReduce`) and the 30-day wait are removed: the old route that
  needed the payload is gone, so there is nothing to keep it for. `GET` and `PUT /me/profile`, the `profile-moved`
  problem and the composed `ETag` are removed with the controller, its contracts in the OpenAPI document and its texts.
- The phone still carries `ProfileClient` and the profile rounds of `ProfileSyncService`. A phone that sees
  `accountResources: true` never calls them, so they are dead code that follow-up A removes with the rest of the reader
  code.
- Release 2 is the guarded drop of `account_profiles` (section 7, item 4). It also removes `AccountProfile`, the
  splitter and the profile cipher purpose once nothing reads the table. It must wait for release 1 to have run its
  maintenance pass: the runbook has the query that must say `0`.

### Delivery notes (follow-up B, release 2)

- The owner decided on 2026-12-18 to drop `account_profiles` at once, without waiting for the runbook count: there
  are no real users and the data is not critical. Migration `DropAccountProfiles` drops the table with no guard; a
  profile that was not yet copied is lost. This replaces the guarded drop of section 7 item 4, delivery step 9 and
  the release 1 notes; the refusal test was not built.
- The lazy split on first access, the daily split pass, `AccountProfile`, its repository, `ProfileSplitter` and the
  `profile` cipher purpose are removed. The card, places, vehicle and parking session keep their own purposes and
  the same key, so stored rows still decrypt.

### Delivery notes (R13, vehicle makes)

- The curated `vehicle-makes.json` of ADR-0042 moved from an embedded file of `Infrastructure.Upstream` to
  `Persistence.EntityFrameworkCore/Seeding/`. It is the reference source `VehicleMakes` (14), stored in
  `reference_vehicle_makes` and seeded by the jobs host with the other reference lists.
- `GET /reference-data` carries `vehicleMakes` (code and name, no aliases) with its own `asOf`, inside the strong
  `ETag`. The phone builds its make list from it; the hard-coded `VehicleMakes` list of the Domain is gone.
- `PUT /me/vehicle` refuses a make that is not published with `400` `Vehicle.Make.Unknown`; `other` is always
  accepted.
- The vehicle makes are the one source whose absence is not an error: while `VehicleMakes` was never published (before
  the jobs host has started after a deploy) `GET /reference-data` answers `200` with an empty `vehicleMakes` and a null
  `asOf.vehicleMakes`, and the `ETag` is stable and changes when the makes are published. Municipalities and the two
  sector lists keep the `503` rule. The phone reads a missing or null `vehicleMakes` as an empty list and lists only
  "Other"; the summary of a saved vehicle leaves the make out until the makes were read.
- The seeder skips a source that already has a snapshot, so a new make needs the versioned seed or the catalogue job
  of ADR-0042; the runbook says so.

### Delivery notes (steps 5 and 6, phone side)

- Step 5 is complete: `IReferenceData.GetReferenceDataAsync`, `ApiReferenceData` (named client, `ETag`, `304`,
  revalidation
  after one hour, the copy in memory is kept when a revalidation fails) and no embedded JSON in the phone projects. The
  shadow tool serves the same port from `GetReferenceDataQuery`; the parity and API tests read the seed files of the
  Entity Framework project through a test double.
- Step 6 is built behind `accountResources`: `ApiSettingsStore`, `ApiPlacesStore` and `ApiVehicleStore` replace the
  device
  stores as the ports and delegate to them while the flag is off. The device stores stay as readers of the old data
  (follow-up A removes them). The move is `AccountMove`, started by `ProfileSyncService` instead of the profile rounds
  when the flag is on; the deletion is the separate step `ILocalDataRemover` (implemented in the host).
- The client-config cache is removed (`IClientConfigCache` and its preferences implementation). Without it an offline
  cold
  start would read the default (`accountResources` false) and fall back to the device stores that the move has emptied,
  so `AccountResourcesSwitch` keeps the stores on the server when the marker `pt.accountMove` exists.
- "Server unavailable" is told apart from "No connection": `AccountFailures` maps the failure of a call to the texts
  `ServerNotSaved`, `ServerNotLoaded`, `NoConnectionNotSaved` and `NotLoaded` (English, French and Dutch).
- When the network returns, the host (`PlatformRelay`) asks `CarViewModel.HandleNetworkReturnedAsync`: it writes the
  pending
  change of the parked car, reads the car again, checks the parked place again and, when the headline changed, sends a
  notification. The same check rebuilds the headline of a session restored from the server.
- Known limit of the pending write: it is held in memory only, because rule R13 allows no driver data on the phone. A
  car
  parked while the phone is offline is lost if the app is killed before the network returns; the next start shows what
  the server holds.
- The parking session sends `Decision` as `null` (accepted): the server keeps decision codes, the phone keeps the
  headline
  in memory and rebuilds it by checking the place again.
- The move deletes on the server a section that the phone cleared on purpose (a cleared marker not older than the last
  change of the section). `LocalDataRemover` also clears the web storage of the first version through
  `Android.Webkit.WebStorage.Instance.DeleteAllData()` on the main thread.
- For the emulator test the hook `ptTest.seedReferenceData` fills the memory copy from
  `test/fixtures/reference-data/reference-data.json`,
  which `ReferenceDataFixtureTests` keeps equal to the answer of the API.

### Delivery notes (steps 7 to 12)

- **Step 7, dated minimum and `Api`.** `appsettings.Production.json` sets `DataSourceMode` and `OwnerDataSourceMode`
  to `Api`,
  `MinimumAppVersion` to `1.0.203` (latest `1.0.202` plus one), `LatestAppVersion` to `1.0.203` (the release of this
  merge, so
  the start-up check `minimum <= latest` holds) and `MinimumAppVersionEffectiveOn` to `2026-12-25` (the earliest merge,
  2026-12-18,
  plus 7 days). Until that day `GET /client-config` answers `PreviousMinimumAppVersion` (`1.0.0`), so the minimum is not
  raised at
  deploy. The previous minimum is a third setting that the decision did not name: without it the server would have
  nothing to answer
  before the date. The validator refuses a previous minimum above the minimum and a date without a minimum above the
  previous one.
  If the merge slips, move the date to merge plus 7 days in the same pull request and check that release `1.0.203`
  exists before
  the date. The owner no longer switches `OwnerDataSourceMode` to `ApiWithUpstreamFallback` on 2026-12-18: this release
  ships `Api`
  for everyone, and the merge waits for the shadow check of that day.
- **Step 8, deletion only.** `LocalDataRemover` already deleted the database, its journals, `pt.dbKey`, the card, car
  and timer keys
  and the web storage of the first version (step 6); it now also removes `pt.clientConfig`, the cache of the removed
  class
  `PreferencesClientConfigCache`. The migration markers stay on purpose (a migration must not run again on a moved
  phone), and so do
  `pt.appearance`, `pt.layers` and `pt.navigationApp`: the move sends them first (field by field, only where the server
  holds no value,
  then read back), they are deleted with the rest, and once `accountResources` is on the API settings store answers the
  default for a
  value the server does not hold and never reads the phone's copy (rule R13). The code removal is follow-up A.
- **Step 9, already covered.** The 30-day clean-up of the kept profile payload is the daily
  `AccountMaintenanceService` pass of steps
  3 and 4 (`CleanUpAccountResourcesCommandHandler`, with its tests); nothing more is built for this step. The guarded
  drop of
  `account_profiles` is follow-up B.
- **Step 10, `Api` for everyone.** The configuration of step 7 is the whole change on the server; the dormant fallback
  code is not
  touched. The unit tests of the routing (`DataSourceRoutingTests`) and of the client (`ParkingDataApiClientTests`)
  already prove
  that in `Api` mode a failure, `429`, `5xx` and a stale answer are CAN'T VERIFY and never reach upstream. The emulator
  scenarios
  of this step run on the owner's PC before the merge.
- **Step 11, the City sector builder.** `refresh:city-sectors` is a recurring job of the region
  (`RefreshJob.CitySectors`, daily at
  04:30, Europe/Brussels) that publishes the `CitySectors` source through the usual run and publication transaction. The
  sector list,
  the address of each document and everything a document does not hold (names, municipality, area, tolerances) come from
  the
  published sectors, never from code. A sector whose document has the SHA-256 the sector already holds is passed on
  untouched, so an
  unchanged City changes nothing and the parser cannot alter a sector whose document did not change; a changed document
  is read
  (`CityPdfText`), parsed (`CityStreetTable`, `CitySideRule`, the port of the deleted `build_city_sectors.py`) and
  checked with the guard of the
  publication against the street count of the published sector (a drop of more than 20 %, no street, or a document that
  cannot be
  read fails the source and keeps the published sectors, with no snapshot for admin approval; the check is on streets
  because the guard of the publication counts the
  ten sectors, not their streets, and a rejected snapshot for approval is not built for it). The jobs image is chiseled
  and has no
  `pdftotext`, so the text is read by PdfPig (Apache-2.0, managed), which gives the text with its layout rebuilt from
  the positions
  of the words. On the ten recorded documents the parser gives the seeded street rows with three differences, each on a
  row that
  asks to check the signs or that is not a street (the Python builder read the title of the Bois de la Cambre document
  as a street,
  split the condition in words of Chaussée de Vilvorde in Laeken over the two sides, and dropped the slash of "au / tot"
  on Square
  de Meeûs). `tools/build_city_sectors.py` is deleted; `tools/verify_sectors.py` stays, because it checks the hand-kept
  `tolerance-sectors.json` against the City documents. Municipalities
  and tolerances still change by a seed version.
- **Step 12, shadow points.** `shadow-points.json` moved to `Persistence.EntityFrameworkCore/Seeding/` and is read
  through the same
  door as the other seeds (`SeedFile.OpenRead`); the shadow tool no longer embeds a file of its own.

### Delivery notes (follow-up A)

Follow-up A (section 7, item 3) is done in code on the branch `feature/T7-FA-remove-device-reader`. The merge is held
until after 2026-12-25 (the minimum app version then locks out the old phones) and until the app version check says no
account still runs a build with the reader. The server does not store the app version per account yet, so that check is
manual: the owner confirms that the release carrying the move reached every phone he knows about.

- **Removed from the phone and the shared layers.** `ParkingTracker.Persistence.Device` with
  `ParkingTracker.Persistence.Device.Tests` and `ParkingTracker.Testing.Device`; `sqlite-net-pcl` (package, projects and
  `ParkingTracker.slnx`); the schema steps, `FieldCipher`, the device key store and probe and `LostKeyCleanup`; the
  profile sync (`ProfileSyncService`, its trigger, the merge, `ProfileClient`); the device owner binding and its
  verification; the wipe-on-other-account flow, the sync line and the confirm-sign-out sheet of the account screen;
  `AccountMove`, `ILocalDataRemover` and the `AccountResourcesSwitch`; the start-up gate, `LegacyDataMigration`,
  `SettingsToDatabaseMigration`, the LevelDB parser and the hidden web view reader; the upstream fallback (the data source
  choice, log, router, fallback behavior and the five mode-switching clients) and the `DataSourceMode` type; the device
  database entries of `backup_rules.xml` and `data_extraction_rules.xml`; the `migration`, `dbMigration` and
  `dataSourceLog` test hooks.
- **Server.** `ClientConfig:DataSourceMode` and `ClientConfig:OwnerDataSourceMode` are no longer in the settings files.
  The options still read them as free text and ignore any value. A deployment that still sets `Upstream` or
  `ApiWithUpstreamFallback` (the production server gets `ApiWithUpstreamFallback` from the scheduled task of 2026-12-18)
  starts, logs a warning and answers `Api`; `ClientConfigRemovedModeTests` and `ClientConfigEndpointTests` prove it. The
  runbook has the step to delete the setting after the deploy. `GET /client-config` keeps `dataSourceMode: "Api"` and
  `accountResources: true` for old apps; the phone ignores both.
- **Kept on purpose.** The server `profile` endpoints and the `account_profiles` table (follow-up B drops them).
  `ParkingTracker.Infrastructure.Upstream` and its clients, which the shadow comparison tool uses. The 12 s timeout of
  `ParkingDataApiClient`.
- **Leftover cleaner.** Section 4 says the phone keeps nothing to wipe, but phones that ran the earlier releases still
  hold files and keys. `LeftoverDataCleanup` deletes them once at the first start (the database and journal files,
  `pt.dbKey`, the old secure and preference keys, the markers and the web storage of the first version). It records
  `pt.leftoverRemoved` after a full success. That marker is a small deviation from section 4, which lists the device
  preferences without it; it keeps a new install to one preference read and stops a repeated web storage deletion.
  The cleaner deletes only when the move of PR #99 is recorded (`pt.accountMove` ends with `:deleted`). Without that
  marker it keeps everything, logs once per start and writes no `pt.leftoverRemoved`, so an older build can still
  recover the data and a later start cleans up after the move ran. Any unexpected failure (including a keystore
  error) is logged, returns "not done" and is tried again at the next start; the host observes the background task, so
  nothing crashes the app.
- **Maille options.** The card form's maille options still come from the upstream parking service, exactly as before: the
  API endpoint `GET /mailles/options` needs a municipality that the port `IParkingBrusselsClient.GetMailleOptionsAsync`
  does not carry. Changing the port touches the shadow comparison ports and the upstream client, so it is left for its own
  change.
- **Test that the Release APK carries no SQLite.** `tools/ci/apk-sqlite-guard.sh` runs in `android.yml` after the Release
  publish. It fails on a `sqlite-net`, `SQLitePCLRaw` or `e_sqlite3` entry in the APK, on such an assembly in the built
  output, and on a reference to them in an assembly of ours. It prints the APK size. The script is tested by
  `tools/ci/tests/test_apk_sqlite_guard.py`.
- **Not measured.** The size and cold start comparison of ADR-0026 needs the emulator and two APKs of the CI runs, so it
  was not done here. After the first CI run of the branch, run `budget-check.mjs size` and `cold-start` against the
  APK of
  `main` (`test/ParkingTracker.E2E.Tests/README.md`); the sqlite stack leaving should lower both. The emulator and upgrade
  scripts were adapted (no fallback scenario, no migration checks) and have not been run. The `ParkingTracker.App` project
  does not build on a PC, so its changes are checked by CI.

## Owner's answers (2026-12-11)

1. Q1 is answered: the upstream data may be served by the API, so `Api` is the mode for everyone (section 3).
2. Yes: the device settings of section 4 stay in `Preferences`, with `pt.accountMove`.
3. Yes: the offline losses of section 5 are accepted.
4. Yes: the parked position is kept on the server as described; the privacy notice is updated first.
5. Yes: the spot decision stays on the phone, fed only by the API.
6. The PDF builder is ported to C# (step 11); tolerances and municipalities change through seed versions.
7. One release for steps 2 to 12, the server deployed first and the APK released by the same merge; the merge waits
   for the owner's shadow check of 2026-12-18.

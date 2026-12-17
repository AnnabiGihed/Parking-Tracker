# Parking Tracker architecture v2: parking data service, sign-in, admin app and local database

Status: Accepted (2026-11-17). Nothing on this page is built yet. Each decision is recorded in an Accepted ADR
([ADR-0009](adr/0009-add-a-parking-data-service-and-keep-the-decision-on-the-phone.md) to
[ADR-0025](adr/0025-test-the-api-path-with-api-mode-parity-and-testcontainers.md)). The
implemented design of the Android app is described in [architecture.md](architecture.md); this page describes what
changes on top of it. The two pages are kept apart because one describes a built system and the other a proposal;
they are merged when stage S10 of section 9 ships.

The framework selected for this design was Pivot.Framework 2.1.0. The current solution targets .NET 11 and uses
Pivot.Framework 3.0.0. See the [current build requirements](../README.md#build-test-and-docs).

## 1. Scope and inputs

### 1.1 Capability served

Parking Tracker gets a back end. A data service on one OVH VPS becomes the main provider of parking data to the
Android app and is refreshed by scheduled jobs per Brussels municipality. Drivers and administrators sign in with
Google. An admin web app shows the refresh jobs, their failures, durations and the freshness of every dataset. The
driver's own data (card, home, work, parked car) moves into a local database on the phone. The domain gets real
aggregates where something has identity and a lifecycle, and the screens move to Radzen components.

### 1.2 Inputs

There is no separate functional analysis. The owner's requirements and decisions of 2026-11-17 and the current code
are the specification; they are cited here, not restated.

| Ref | Owner requirement | Answered in |
| --- | --- | --- |
| R1 | A back-end API on an OVH VPS becomes the main provider of parking data to the app | 3.2, 5.3, 5.5 |
| R2 | PostgreSQL (PostGIS allowed) | 3.4 |
| R3 | Scheduled jobs refresh the API's data, one job per municipality (19) plus the region-wide sources | 3.6, 5.6 |
| R4 | Google sign-in for drivers and administrators | 3.7, 6.1 |
| R5 | A local database on the phone for the card, home, work and similar data | 3.8, 3.11, 5.8 |
| R6 | An admin web app (Blazor, Radzen) for job runs, failures, durations and freshness; admins only | 3.10 |
| R7 | A domain model with aggregates, entities, value objects and events that keeps the parity-tested logic | 3.13, 5.1, 5.2 |
| R8 | The mobile screens move to Radzen components | 3.12 |

Owner decisions of 2026-11-17 that shape the design (they override the earlier proposals where they differ):

| Ref | Decision | Consequence here |
| --- | --- | --- |
| D1 | Pivot.Framework; PostgreSQL, PostGIS allowed | ADR-0010 |
| D2 | Google sign-in directly, JWT for the API, no Keycloak; account erasure is the app's own endpoint | ADR-0014, a recorded deviation from Pivot's Keycloak-only authentication packages |
| D3 | Sign-in is required in the mobile app | ADR-0015; the app has no signed-out mode |
| D4 | The admin web app is public, protected by Google sign-in and an allow-list of Google account IDs, with hardening | ADR-0017 |
| D5 | The owner's shared OVH VPS-1 (2 vCores, 4 GB RAM), as it is; `<domain>` is `parking.pivotsoftwares.com`; no Backblaze B2 | ADR-0028 (supersedes ADR-0022) |
| D6 | Hangfire with `Hangfire.PostgreSql` directly, because Pivot's scheduling package supports SQL Server only | ADR-0013, a recorded deviation and an upstream Pivot improvement |
| D7 | The remaining open questions take the proposals' recommendations, decided by default | Section 10.2 |

Existing system read for this design: [architecture.md](architecture.md), ADR-0001 to ADR-0008, the solution under
`src/` and `test/`, `README.md`, `Directory.Packages.props`, `nuget.config`, the two workflows in `.github/workflows/`
and the Pivot.Framework source at commit `c6c6bf0` (2026-11-10).

### 1.3 Assumptions

Each assumption changes the design if it is wrong.

| # | Assumption | Impact if wrong |
| --- | --- | --- |
| A1 | At most about 1,000 installs and 100 drivers active at the same time, below 5 API requests per second | Above that: a second API instance, a distributed lock for the outbox drain, a shared cache for sessions |
| A2 | The upstream open-data licences allow redistribution through our API with attribution | Open question Q1. Until it is answered, API-served data is not released to the public (stage S10) |
| A3 | A daily refresh is accurate enough for zones, spaces, mailles, address points and rules; roadworks need an hourly refresh | If zones change during the day without notice, a day-old answer can be wrong; the shadow comparison of stage S6 measures it |
| A4 | The spot decision keeps running on the phone | A server-side decision sends card data and precise positions to the server and changes the privacy analysis (6.3) |
| A5 | The Pivot.Framework source at `c6c6bf0` matches the published 2.1.0 packages | Every API named here is checked against the package assemblies in stage S4 |
| A6 | Android Credential Manager ("Sign in with Google") can be called from the MAUI app through the .NET Android bindings | Stage S5 starts with a spike; the fallback is in the risks (10.1). Confirmed on the emulator by the S5 spike (2026-11-19). |
| A7 | A driver accepts a mandatory Google sign-in, and an upgrade from v1.0.x asks for it once | Fewer active users; the decision is the owner's (D3) |

### 1.4 Evidence gaps

- The installed `pivot-*` skills cover Domain, Application, Infrastructure.Abstraction, dependency injection and
  testing only. The PostgreSQL persistence, EF Core persistence, messaging, Containers.API and scheduling packages
  were read in the Pivot.Framework source instead. Re-run the collection setup with the matching package groups once
  the package references exist.
- The installed `pivot-application` skill still describes MediatR. Pivot 2.x has its own mediator (`AddPivotMediator`),
  which the existing code and ADR-0001 already use. The source wins.
- Not verified yet, each assigned to the stage that first needs it: `Hangfire.PostgreSql` version and compatibility
  with Hangfire 1.8 on .NET 10, Hangfire's `MapHangfireDashboardWithAuthorizationPolicy`, the Credential Manager
  bindings for .NET Android, Radzen inside a MAUI `BlazorWebView`, EF Core start-up time on the emulator, WFS paging
  on each upstream layer, the .NET 10 chiseled image tag with time-zone data and ICU, the real memory use of each
  container against the 1 GB budget of ADR-0028, and Google's current consent-screen requirements.

## 2. Quality attributes

| Attribute | Target | Argued in |
| --- | --- | --- |
| Honesty (dominant) | Never FREE on stale, failed, partial or suspicious data. Every CAN'T VERIFY cause of today stays, and stale or unavailable API data is a new cause | 3.3, 3.15 |
| Freshness | Each dataset verified against its source within its maximum age: 36 h for daily sources, 3 h for roadworks, 7 h for the City documents | 3.3, 5.3 |
| Decision latency | One check within today's per-source timeout (12 s); API p95 under 300 ms server-side for a bounding-box query | 3.4, 5.5 |
| Availability | Best effort, 99 % per month for the API. An API outage degrades to direct upstream calls or CAN'T VERIFY, never to a wrong answer | 3.15, 7.7 |
| Recovery | RPO 24 h for accounts, schedules and run history; parking data is rebuilt from upstream; RTO about 4 h on a new VPS | 7.5 |
| Volume | About 25 k street surfaces, 170 k address points and 150 k on-street spaces per generation; under 2 GB with three generations kept | 3.4 |
| Upstream politeness | At most 2 concurrent requests per upstream host, paged requests, one full pass per area per day | 5.6 |
| Privacy | Card number, plate, home, work and the parked car stay on the phone, encrypted per field. The server keeps a keyed hash of the Google account ID, day-precision activity and run history, and no location history | 3.8, 6.3 |
| Security of the public admin app | Every page and the job dashboard need an allow-listed Google account; brute force and scraping are rate-limited | 3.10, 6.2 |
| Auditability | Every job attempt recorded with its steps, durations, row counts, error codes and the dataset it published | 5.1, 5.6 |
| Parity | The 20 recorded parity scenarios give the same verdicts and texts in upstream mode at every stage, and the same verdicts through the API | 5.2, 6.7 |
| Local verifiability | Domain, Application, Persistence, API, Jobs and Admin build and test on a PC (Docker for the database); Android only in CI, as today | 4.4, 6.7 |

## 3. Architecture decisions

Each decision below gives the options, why the chosen one wins, and the negatives accepted. The full argument is in
the ADR linked at the end of each subsection.

### 3.1 Architecture pattern

**Decision:** Pivot pattern A (outbox CQRS) on the server, with the outbox drained in process by the Jobs host only.
Pattern D (lightweight aggregates and a unit of work, no read models, no events dispatched) for the on-device database.

**Options:** A outbox CQRS; B CQRS with event history; C orchestrated process (sagas); D simple CRUD-style aggregates.

**Why A on the server:** two cross-process reactions need after-commit delivery: an admin changes a schedule or asks
for a run in the API, and the Jobs host must act on it. A gives that with the framework's outbox and no broker. B adds
nothing the `RefreshRun` rows do not already record, and its event history would need upcasting work. C solves
cross-service transactions this system does not have. D gives no reliable after-commit reaction.

**Why D on the phone:** the card, places and parking session have invariants but no asynchronous reaction that the
command handler cannot do. Draining an outbox on the phone needs Pivot's messaging package, which brings
`RabbitMQ.Client` and Quartz into the APK for nothing.

**Accepted negatives:** device aggregates raise no domain events, so a future sync needs its own design; the phone's
unit of work is a small hand-written one over sqlite-net (3.11), not Pivot's.

ADRs: [0012](adr/0012-drain-the-outbox-in-the-jobs-host-without-a-message-broker.md),
[0019](adr/0019-model-aggregates-per-bounded-context-and-keep-the-decision-engine-pure.md).

### 3.2 A data API, with the decision kept on the phone

**Decision:** the API serves parking data with its freshness. The phone keeps the decision engine and asks the API
instead of the upstream services. The existing ports (`IParkingBrusselsClient`, `IAddressPointsClient`,
`IParkingRulesClient`, `IMobilityLayersClient`, the City document check) get a second implementation that calls the
API. The decider, the step runner and the view models do not change.

**Options:** A data API, decision on the phone; B decision API (the phone sends position and card scope, the server
returns a `SpotDecision`); C both, with a decision API for the background alert only.

**Why A:** honesty and privacy dominate. A keeps the parity proof intact by construction, keeps the card and precise
positions off the server, and keeps the background parking alert working as today. B sends the card scope and every
checked position to the server, which would make the server a location history of identified users, and makes every
check depend on the VPS. C has the costs of both and two decision paths to keep equal.

**Accepted negatives:** several requests per decision until the bundle endpoint of stage S11; engine changes still
need an app release; the contract follows the value objects, so a value object change is a contract change.

ADR: [0009](adr/0009-add-a-parking-data-service-and-keep-the-decision-on-the-phone.md).

### 3.3 Versioned snapshots, publication guard and fail-closed freshness

**Decision:** the API stores every parking dataset as an immutable snapshot per coverage area and source, published
only after validation. A dataset older than its maximum age, measured from its last successful verification, is never
served for a decision: the API answers `503` with the problem type `parking-data-stale`, and the app maps it to a
failed source, so the decider answers CAN'T VERIFY as it does today for a failed source. A box that touches a stale
neighbouring municipality near a border also gets `503` (decided by default, 10.2); the server knows what a box
touches from the stored municipality outlines (5.5).

**Options:** A versioned snapshots with a publication guard and fail-closed freshness; B overwrite tables in place and
serve whatever is there with an `asOf` field; C serve stale data with a warning flag and let the app decide.

**Why A:** it is the only option in which neither a failed run nor a client bug can produce FREE on bad data. B leaves
mixed data after a half-finished run, and an empty upstream answer would erase the zones and read as "unregulated,
free for everyone". C puts the honesty rule in every client version. The app also checks `verifiedAt` against its own
clock, so a wrong server clock cannot hide staleness.

**Accepted negatives:** storage for several generations and a cleanup job; when a municipality's job keeps failing for
longer than its maximum age, that municipality answers CAN'T VERIFY (or falls back to upstream, 3.15).

ADR: [0011](adr/0011-store-upstream-data-as-versioned-snapshots-with-fail-closed-freshness.md).

### 3.4 PostgreSQL with PostGIS through Pivot

**Decision:** PostgreSQL 17 with PostGIS, through `Pivot.Framework.Infrastructure.Persistence.PostgreSQL`
(`AddPostgreSqlContext<TContext>` and its outbox configuration) on
`Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore` (`PivotDbContextBase`, `UnitOfWork<TContext>`,
`BaseAsyncCommandRepository`). Geometries are stored in EPSG:3857 as upstream sends them, with GiST indexes. Snapshot
rows are bulk-loaded with Npgsql binary `COPY`.

**Options:** A PostgreSQL with PostGIS geometry columns; B PostgreSQL without PostGIS, GeoJSON text and four
bounding-box columns; C SQL Server, the Pivot default.

**Why A:** D1 fixes PostgreSQL. Between A and B, `ST_Intersects` reproduces the WFS `bbox` semantics the parity
fixtures were recorded with; B's envelope overlap returns a superset and could make the free-spot search pick a
candidate the recorded run never saw. C needs 2 GB of RAM on the VPS and contradicts D1.

**Accepted negatives:** one extension to install and upgrade; NetTopologySuite types in the persistence project only;
the bulk `COPY` bypasses the unit of work (recorded deviation: the rows are immutable facts keyed by a snapshot, and the
snapshot's publication goes through the unit of work).

ADR: [0010](adr/0010-use-postgresql-with-postgis-through-pivot-persistence.md).

### 3.5 Outbox drain, no broker

**Decision:** `AddInProcessMessagePublisher()` and `AddOutboxDraining<ParkingDataDbContext>` in background polling
mode (5 s) in the Jobs host only. The API registers the unit of work and writes to the outbox but does not drain. No
message broker, no integration events, so no `ParkingTracker.IntegrationEvents` project.

**Options:** A in-process publisher with one drainer; B RabbitMQ through Pivot's outbox (the house default); C both
hosts drain the same outbox in process.

**Why A:** there is no second service and no external consumer. One drainer avoids the double processing that Pivot's
polling drain allows, because it has no distributed lock (known framework limitation). B adds a broker to operate for
two processes. C processes the same message twice.

**Accepted negatives:** an admin action reaches the Jobs host after up to one polling interval; if the Jobs host is
down, the action waits (the Jobs host re-synchronises every schedule at start, so nothing is lost). Domain events that
cross the outbox declare the Newtonsoft JSON constructor that keeps their `Id`, so a redelivery is recognisable.

ADR: [0012](adr/0012-drain-the-outbox-in-the-jobs-host-without-a-message-broker.md).

### 3.6 Refresh jobs: Hangfire on PostgreSQL, outside Pivot's scheduling package

**Decision:** Hangfire 1.8 with `Hangfire.PostgreSql` storage (schema `hangfire` in the parking database), one
Hangfire server in the Jobs host with two workers. Recurring jobs are registered with
`IRecurringJobManager.AddOrUpdate<TJob>` and expression-based method calls, in the `Europe/Brussels` time zone. Each
attempt is a `RefreshRun` aggregate (5.1, 5.6).

**Options:** A Hangfire with `Hangfire.PostgreSql`, configured in the Jobs host; B Pivot's `AddHangfireWithDashboard`
and `IRecurringJobService`; C Quartz.NET; D a `BackgroundService` with a cron parser and an own run table.

**Evidence against B** (Pivot.Framework source, commit `c6c6bf0`,
`Src/Infrastructure/Pivot.Framework.Infrastructure.Scheduling/Extensions/HangfireExtensions.cs` and the recurring-job
service next to it):

- `AddHangfireWithDashboard` hard-codes `UseSqlServerStorage`; there is no storage callback, so it cannot run on
  PostgreSQL.
- `IRecurringJobService.CreateJob` hands Hangfire a captured `Func<>`, which Hangfire cannot reliably serialise
  (listed among the framework's known defects).
- `RecurrenceConfig.Daily` always means 00:00 UTC: no staggering and no Brussels time.
- The dashboard filter expects a Keycloak token and checks authentication but no role.
- The only cached package version is 1.1.7, and the project file still says 1.0.0.

**Why A:** B cannot meet D1 and D2. A keeps Hangfire, the house scheduler, with persistent queues, retries,
`DisableConcurrentExecution`, a dashboard and time-zone-aware cron. C has no dashboard and no per-job retry policy.
D re-implements a scheduler, retries and locking.

**Upstream improvement (Pivot):** a storage callback on `AddHangfireWithDashboard`, expression-based recurring jobs
with a time zone, and a dashboard filter that takes an authorization policy. When Pivot ships them, a new ADR can
retire this deviation.

**Accepted negatives:** a community storage package; jobs take only primitive arguments; Quartz stays in the
dependency graph through Pivot's messaging package.

The jobs host installs and upgrades the `hangfire` schema at start-up as `pt_jobs`, its owner; `roles.sql` creates the
empty schema ([ADR-0035](adr/0035-let-the-jobs-host-install-the-hangfire-schema-at-start-up.md)).

ADR: [0013](adr/0013-run-refresh-jobs-with-hangfire-on-postgresql-outside-pivot-scheduling.md),
[0035](adr/0035-let-the-jobs-host-install-the-hangfire-schema-at-start-up.md).

### 3.7 Authentication: Google directly, API-issued tokens, no Keycloak

**Decision:** Google is the only identity provider and is used directly.

- **Mobile app:** Android Credential Manager ("Sign in with Google") returns a Google ID token whose audience is the
  API's Web client ID and whose nonce was issued by the API. The app sends it once to `POST /api/v1/sessions`.
- **API:** validates the Google ID token (signature against Google's published keys, issuer, audience, expiry, nonce),
  finds or creates the account, and issues its own short-lived access token (JWT, ES256, 15 minutes) and a rotating
  refresh token (30 days sliding, 90 days absolute, stored hashed). Every other endpoint uses ASP.NET Core JWT bearer
  authentication against the API's own signing key.
- **Admin web app:** ASP.NET Core OpenID Connect against `https://accounts.google.com` (authorization code flow with
  PKCE, confidential client), an HttpOnly cookie, and the allow-list check (3.10). It exchanges the admin's ID token at
  the API for an admin access token that stays on the server.
- **Erasure:** `DELETE /api/v1/me` is the app's own endpoint (6.1).

**Options:** A Google ID token exchanged for API-issued JWTs; B the Google ID token itself as the bearer token; C
Keycloak brokering Google with Pivot's authentication packages; D a full OAuth server of our own (OpenIddict) or a
managed identity service.

**Why A:** the owner ruled out C (D2). B is simpler but a Google ID token lives one hour and the background parking
alert runs in the foreground service, where a silent refresh through Credential Manager is not a supported path; it
would also put Google's token in every request log path and give no server-side sign-out. A refreshes without UI,
supports sign-out and revocation, and keeps the token audience and lifetime under our control. D makes us a general
token issuer with far more surface than one exchange endpoint, or adds a third-party processor of personal data.

**Deviation from Pivot:** Pivot's authentication packages are Keycloak-only (`KeycloakOptions` builds every URL as
`{BaseUrl}/realms/{Realm}/...`, roles come from `realm_access`). Not used: `Pivot.Framework.Authentication.AspNetCore`
(`AddKeycloakAuthentication`, role policies, Redis token caching and revocation), `Authentication.Blazor`
(`AddKeycloakBlazor`), `Authentication.Maui` (`AddKeycloakMaui`, `AddKeycloakHandler`), `Authentication.Hangfire`
(`AddHangfireKeycloakBrowserAuth`), `Authentication.API` (BFF) and `IIdentityProviderAdminService`. Still used: Pivot's
current-user contract, implemented from our own claims, so audit stamps carry the account ID and never an e-mail.

**Accepted negatives:** we own a token signing key, its rotation and a refresh-token store; the exchange endpoint is
security-critical code that we write and test; the deviation is permanent unless Pivot gains a generic OIDC option.

ADR: [0014](adr/0014-sign-in-with-google-directly-and-issue-api-tokens-without-keycloak.md).

### 3.8 Mandatory sign-in, and the driver's data stays on the phone

**Decision:** the app cannot be used signed out (D3). The first start (and the first start after the upgrade from
v1.0.x) shows the sign-in screen after the local data migration. The card, home, work, favourite places, the parked
car and the timer live only in the phone's database. Nothing of them is sent to or synchronised with the server. The
server knows the account (a keyed hash of the Google account ID), its sessions and the day it was last seen.

**Options for what syncs:** A nothing (local only); B an end-to-end encrypted backup of the device database on the
server, keyed on the device; C plain server-side storage of the card and places.

**Why A:** the card and the home and work addresses are the most sensitive data the app holds, and the decision runs
on the phone, so the server has no use for them. B needs key management that survives a lost phone (otherwise the
backup cannot be read), which is the hard part, for a benefit (no re-entry after a new phone) that the card photo scan
already makes cheap. C turns the server into a store of identified home addresses. A future multi-device need would
reopen B in its own ADR.

**Accepted negatives:** a new phone or a reinstall starts empty; the first start needs network and a Google account
with Google Play services; without network nothing can be checked anyway (CAN'T VERIFY), so only the very first
sign-in is newly blocked.

ADR: [0015](adr/0015-require-sign-in-and-keep-the-drivers-data-on-the-phone.md).

**Changed by ADR-0032 (stage S5A, accepted 2026-11-27):** on 2026-11-26 the owner asked for the places, the vehicle
profile and the card to follow the account to a new phone. ADR-0032 chooses a fourth option: one profile document per
account, encrypted on the server with a server key (`profile_key`), synchronised with revisions and `If-Match`, the
phone remaining the working copy offline (5.8). The parked car and the timer stay on the phone. The decision above
still holds for mandatory sign-in and for everything outside the profile.

### 3.9 API style and versioning

**Decision:** REST over HTTPS with JSON, controllers on Pivot's `ApiController` (`HandleResult`, `HandleFailure`,
ProblemDetails), `AddPivotApiVersioning()` with the URL segment as the documented form (`/api/v1/...`). The OpenAPI
document comes from Swashbuckle and is checked by a snapshot test. Scalar renders it in Development only (decided
by default, 10.2). Transport records live in `ParkingTracker.Contracts`. Pivot 2.1.0's `WithSwagger` is an option of
`AddKeycloakAuthentication` and needs Keycloak settings, which ADR-0014 excludes, so the API calls Swashbuckle's
`AddSwaggerGen()` itself: the same generator, without Pivot's helper (S4).

**Options:** A REST, URL versioning, Swashbuckle and Scalar; B gRPC (`Pivot.Framework.Containers.Grpc`); C REST with
`Microsoft.AspNetCore.OpenApi` and a generated client.

**Why A:** works through Caddy and from the admin app, readable in Scalar, payloads map one-to-one onto the value
objects. B needs HTTP/2 end to end and gRPC-Web for the admin app. C adds a second OpenAPI generator next to the
Swashbuckle one that Pivot's packages already bring.

**Accepted negatives:** JSON polygons are larger than binary (mitigated by Brotli and gzip and by the bundle endpoint);
no reference page in Production.

ADR: [0016](adr/0016-expose-a-rest-api-versioned-by-url-segment-with-scalar-in-development.md).

### 3.10 Public admin web app

**Decision:** `ParkingTracker.AdminWeb`, Blazor Server with Radzen.Blazor, public at `https://admin.<domain>` (D4).
Every request needs the `AdminOnly` policy: a Google account whose ID (`sub`) is on the allow-list and whose e-mail is
verified. The allow-list is configuration (a secret file), shared with the API, never stored in the repository and not
editable from the app. The allow-list is checked again on every request, so removing an ID takes effect at once. Domain
data and admin actions go through the API's admin endpoints on the internal network; Caddy does not route
`/api/v1/admin/*` from the internet. The Hangfire dashboard is mounted in the admin app at `/jobs`, against the same
storage, with no Hangfire server, behind the same policy, and read-only: the dashboard has no action buttons
(`IsReadOnlyFunc`), and its database role `pt_admin_hangfire` can only read the `hangfire` schema. Hardening: rate
limiting, security headers, short cookies (6.2).

The sign-in follows the code flow of 6.1 with two choices of the app. The nonce Google puts in the ID token comes from
the API's challenge (`POST /api/v1/sessions/challenges`, called only when a sign-in really starts), so the API checks
it,
server-side and single use, and the handler's own nonce check is off; state and PKCE still protect the flow. The access
and refresh tokens stay in an in-memory session store on the server, refreshed under a per-session lock; a restart of
`admin` therefore signs the admins out. The app calls the API at `http://parking-api:8080` with the proxy key and
`X-Forwarded-For` set to the visitor's address, so the API's per-IP limits count per visitor. Only a sign-in with the
admin Web client starts an admin session (the session flag of ADR-0038); a phone sign-in never carries the admin role.

**Options:** A public, Google sign-in plus allow-list, hardened; B private, reachable only through an SSH tunnel or a
WireGuard or Tailscale interface; C public with an IP allow-list in Caddy; D the Hangfire dashboard as the only admin
UI.

**Why A:** the owner chose public access (D4). B is stronger but the owner wants to reach it from anywhere without a
tunnel. C breaks on mobile networks and changing addresses. D shows Hangfire jobs, not domain facts (freshness, row
counts, rejected datasets).

**Accepted negatives:** an internet-facing admin surface that must be patched and watched; the security of the admin
role rests on the admins' Google accounts (2-step verification is required by the owner's rule, not enforceable by
the app); an allow-list change needs a restart.

ADR: [0017](adr/0017-build-a-public-admin-web-app-with-google-sign-in-and-an-allow-list.md).

### 3.11 On-device database

**Decision:** SQLite through sqlite-net-pcl, with no EF Core and no Pivot persistence package on the phone. One
hand-written repository per aggregate (`ResidentCard`, `SavedPlaces`, `ParkingSession`, `Vehicle`) maps the aggregate to
row types and back; a small device unit of work commits the staged changes in one `RunInTransactionAsync` call and
returns a `Result`. The schema is versioned in a `schema_version` table and changed by ordered, numbered steps. The card
number, the plate and the coordinates of home, work and the parked car are encrypted per field with AES-GCM; the 256-bit
key is kept in MAUI `SecureStorage` (Android Keystore). The database file, its journal files and the key are excluded
from Android backup. The budget of 8 MB and 300 ms on the API 34 emulator stays.

**Options:** A EF Core and Pivot's EF Core persistence with field encryption (ADR-0018); B sqlite-net-pcl with
hand-written repositories; C keep `SecureStorage` and `Preferences`; D SQLCipher for the whole file.

**Why B:** ADR-0018 chose A behind a budget gate, and the S3 spike (section 9) measured A at +40.09 MB and +827 ms
against +2.84 MB and +97 ms for B. B keeps the aggregates, their invariants and `Result`; only persistence differs from
the server. C has no relational structure for places and sessions and does not meet R5. D needs a licensed or
community native build per ABI.

**Accepted negatives:** hand-written mapping, unit of work and schema steps, each with its own tests; no LINQ provider
beyond sqlite-net's simple single-table queries; the phone and the server use different repository contracts; a
restored backup on a new phone cannot decrypt the fields (the app asks again, as today).

ADRs: [0026](adr/0026-store-the-drivers-data-with-sqlite-net-pcl-on-the-phone.md), superseding
[0018](adr/0018-keep-the-drivers-data-in-an-encrypted-on-device-sqlite-database.md).

### 3.12 Phone screens on Radzen

**Decision:** add Radzen.Blazor to `ParkingTracker.Shared` and rebuild dialogs, forms, buttons, switches, lists,
notifications and the status sheet from Radzen components. The map stays Leaflet in `map.js`. One theme file sets
Radzen's CSS variables to the current colours. The selectors the emulator test reads are kept.

**Options:** A Radzen with Leaflet kept; B Radzen including its Google Maps component; C keep the hand-written HTML and
CSS (ADR-0001).

**Why A:** R8 decides Radzen. B cannot draw the parking.brussels WMS layer and the polygon styling, which are the
product. C contradicts R8.

**Accepted negatives:** a larger APK; bUnit tests need Radzen's JS interop set up explicitly; the look changes.

**Tab bar, dialog bridge, layers and back button.** The app keeps one route (`/`), because the Leaflet map is a
singleton that a second route would destroy; the tab bar (described at the end of this section) switches the views over
it. `DialogBridge` joins an `IDialogViewModel` to `DialogService` (`OpenAsync`/`Close`, and `OnClose` back to the view
model's `Close`), so view models stay free of Radzen; the sheets of the app (spot details, layers, timer, appearance,
navigation app) go through `DialogService` as bottom sheets, and `DialogShell` is gone. A sheet that must not be
dismissed is opened with `Dismissible="false"`: no title bar, close button, mask click, escape key or back button.
Layers: the layers sheet and the Radzen mask 1500 and dialog 1501 (`radzen-theme.css`), Radzen's popups 2000, the toast
2100, the map 0. The back button closes the newest open screen: `IBackNavigation` is a singleton stack that the pushed
views and the bridge register in; `MainPage.OnBackButtonPressed` dispatches `TryGoBack` into Blazor through
`BlazorWebView.TryDispatchAsync` and leaves the app only when nothing is open.

**Map picker for Home and Work.** Setting a place is a map mode, not a dialog (`PlacePickerViewModel`: Idle, Searching,
Results, Confirming, Saving). The Places tab starts it for a place that is not set; `Home` gives its root
the class `picking`, which hides the bottom sheet, the find button and the right-hand controls, and the top bar becomes
`PlacePickerHeader` (back, "Set home" or "Set work", "Use my position", a search box and the `AddressResults` list).
One match goes straight to the confirm step, several are listed; a pick, the position, a tap on the map or a drag of
the pin moves a separate draggable marker (`map.js` `setCandidate`, reported back as `OnCandidateMoved`) and
`PlaceConfirmBar` shows its label, "Drag the pin to adjust", Cancel and Save, plus Remove when the place is already
saved (a saved place opens with its pin). Nothing is written before Save; Save is disabled outside the Brussels box and
the domain still refuses such a place. The back button closes the list first and then cancels the picker. The old place
dialog is gone.

**My vehicle.** `VehicleForm` is a `RadzenTemplateForm` pushed inside the Account tab under a back header (the
`ShellViewModel` holds the pushed views);
`VehicleViewModel` holds the fields and saves through `IVehicleStore` (`DeviceVehicleStore`, which passes the current
year from `TimeProvider` to the domain). The plugs, battery and range show only for an electric vehicle or a plug-in
hybrid and are cleared when the fuel changes; the first rule the domain refuses is shown next to the form
([0031](adr/0031-keep-one-vehicle-profile-on-the-phone.md)).

ADR: [0020](adr/0020-use-radzen-for-the-phone-screens-and-keep-leaflet-for-the-map.md),
[0030](adr/0030-keep-one-map-page-with-a-side-menu-and-dialogs-through-dialogservice.md).

**Redesign (ADR-0040, proposed).** The screens are answer first, as specified in
[the UI design specification](reference/ui-design.md), and replace the side menu and the dialogs of the first version:

- `ShellViewModel` holds the selected tab (`#tabHere`, `#tabCar`, `#tabPlaces`, `#tabAccount`) and the views pushed
  inside Account. The Here content and the one `MapView` stay mounted under an opaque layer for the other tabs.
- The verdict banner (`StatusBlock`, `#status`) heads Here. The details, the map layers, the timer, the appearance and
  the navigation app open as bottom sheets through `DialogBridge`.
- `FirstRunScreen` (welcome, location, card) follows the sign-in once. `CardForm` and `VehicleForm` are shared by the
  first run and the Account views.
- The status bar follows the appearance through the `IStatusBarStyle` port; the parking alert's "Start timer" action
  opens the Car tab through `LaunchRequestRouter`.
- `AppMenu`, `CarDialog`, `CarChip`, `FavouritesDialog`, `PlaceChips`, `CardDialog`, `VehicleDialog`, `WelcomeDialog`
  and `LayersPopover` are gone.

### 3.13 Bounded contexts and project layout

**Decision:** two bounded contexts in one repository. *Parking data* (server): coverage areas, snapshots, refresh runs,
accounts. *Driver assistant* (phone): card, places, parking session and the decision. They share one Domain project,
because the engine's value objects are the language of both, and have one Application project each, so the APK never
carries server handlers and ports.

**Options:** A one Domain, two Application projects; B one Domain, one Application; C two Domain and two Application
projects.

**Why A:** B puts job, admin and repository ports into the APK and into the phone's mediator scan. C duplicates the
value objects the API serialises and the parity relies on.

**Accepted negatives:** the APK carries the server aggregates' types (small, no dependencies); the layout departs from
the single-Application canonical tree.

ADR: [0021](adr/0021-map-the-canonical-layout-to-two-bounded-contexts.md).

### 3.14 Hosting and deployment

**Decision:** the owner's shared OVH VPS-1 (2 vCores, 4 GB, Gravelines), as it is, beside the `pivotsoftwares.com`
website, Delivery Atlas and RaidManager. Docker Compose under `/opt/apps/parking-tracker` with the API, the Jobs host,
the admin app, a one-shot migrator and PostgreSQL with PostGIS, within a memory budget of about 1 GB, behind the
server's shared Caddy (TLS with Let's Encrypt) on subdomains of `parking.pivotsoftwares.com`. Private images in GitHub
Container Registry (decided by default, 10.2), built and smoke-tested in GitHub Actions and deployed over SSH to a
forced command. Backups: OVH's daily server backup and nightly local dumps, restore tested monthly; no off-site copy.

**Options:** runtime A Docker Compose, B systemd services, C single-node k3s; deploy path A push over SSH with a forced
command, B pull by a timer on the VPS, C SSH through Tailscale.

**Why:** Compose gives immutable image digests, rollback by tag and the Dockerfile per host that the house layout asks
for, at about 100 MB of overhead; systemd ties the .NET runtime to the host's packages; k3s is too much for one node.
The forced command gives feedback in the Actions run with a key that can do one thing; pulling needs a registry
token on the VPS and has no feedback; Tailscale is a good later step.

**Accepted negatives:** Docker-published ports bypass the host firewall, so only the shared Caddy publishes ports; a
PostgreSQL major upgrade is a dump and restore; port 22 stays open to the internet for the deploy job; the 1 GB budget
may prove too small in S6; the backups stay with OVH; Parking Tracker shares the server's memory and proxy with four
other workloads.

ADRs: [0028](adr/0028-host-on-the-shared-ovh-server-with-ovh-backups-only.md) (supersedes
[0022](adr/0022-host-on-one-ovh-vps-with-docker-compose-and-off-site-backups.md)),
[0023](adr/0023-deploy-from-github-actions-through-an-ssh-forced-command.md).

### 3.15 Honesty across the network boundary, and the upstream fallback

**Decision:** any non-success outcome of an API call is a failed source for the decider, never FREE and never an
earlier answer: timeout (12 s), connection or TLS failure, `401` that a refresh does not fix, `429`, `5xx`, `503`
stale, an unparseable body, or a `verifiedAt` older than the maximum age by the phone's clock. The data source mode
(`Upstream`, `ApiWithUpstreamFallback`, `Api`) comes from a small configuration document served by the API
(`GET /api/v1/client-config`) and cached on the phone, with a built-in default per release, so the owner can switch
every phone back to the upstream services without a release.

**Options:** A remote-switchable mode with an upstream fallback; B API only; C upstream only (no change).

**Why A:** a single VPS without an SLA must not make the app less available than today, and the licence question (Q1)
must be able to keep public users on upstream data. B makes every VPS outage a CAN'T VERIFY everywhere. C does not meet
R1.

**Accepted negatives:** two data paths stay in the app until a later ADR retires the fallback; the fallback still
sends bounding boxes to the upstream services, as today.

ADR: [0024](adr/0024-fall-back-to-upstream-services-when-the-api-cannot-answer.md).

### 3.16 Left out deliberately

| Left out | Condition that would bring it back |
| --- | --- |
| RabbitMQ or another broker | A second service that consumes events |
| Event history and projections | An audit requirement per change |
| Sagas | A cross-service transaction |
| MongoDB read store | Read volume beyond PostgreSQL |
| Redis | A second API or admin instance |
| gRPC | A non-HTTP client |
| Keycloak | A second identity provider or federated organisations (owner decision D2) |
| Server sync of the parked car and the timer | A need to see the parked car from another phone (ADR-0032 syncs only the profile) |
| Offline answers from cached data | An ADR that decides it (decided by default, 10.2) |
| E-mail alerts | Stage after the admin app's alerts prove useful (decided by default, 10.2) |
| Prometheus, Grafana, Loki | A need that logs, health checks and the admin app cannot cover |

## 4. Component and deployment model

### 4.1 System context

The system, its users and the systems around it. Drivers and administrators sign in with Google; the jobs read the
public data sources daily, and the phone reads them directly only as a fallback.

```mermaid
flowchart LR
    driver([👤 Driver with a residents' card])
    admin([👤 Administrator])
    pt(Parking Tracker<br/>Android app, data service, admin app<br/>Is this spot free with my card?)
    google[Google Identity<br/>Sign in with Google, OIDC]
    pb[parking.brussels<br/>WFS and WMS<br/>zones, spaces, mailles]
    bm[Brussels Mobility<br/>rules API and WFS<br/>hours, works, car parks, chargers]
    urbis[UrbIS address points<br/>WFS<br/>house numbers]
    bxl[bruxelles.be<br/>official sector documents]
    osm[OpenStreetMap<br/>tiles and Nominatim search]
    photon[Photon, komoot<br/>address suggestions while typing]
    nav[Waze, Google Maps, pay apps]

    driver -->|checks spots<br/>Android app| pt
    admin -->|follows refresh jobs<br/>browser, HTTPS| pt
    pt -->|signs users in<br/>OIDC, ID tokens| google
    pt -->|daily refresh, live fallback<br/>HTTPS GeoJSON| pb
    pt -->|daily and hourly refresh, live fallback<br/>HTTPS JSON| bm
    pt -->|daily refresh, live fallback<br/>HTTPS GeoJSON| urbis
    pt -->|document check every 6 h<br/>HTTPS| bxl
    pt -->|tiles, address search<br/>HTTPS| osm
    pt -->|suggestions while typing<br/>HTTPS| photon
    pt -->|opens links<br/>Android intents| nav

    classDef person   fill:#fce5cd,stroke:#b45f06,stroke-width:1px,color:#000
    classDef system   fill:#cfe2f3,stroke:#2c5aa0,stroke-width:2px,color:#000
    classDef external fill:#e8e8e8,stroke:#666,stroke-width:1px,color:#000
    class driver,admin person
    class pt system
    class google,pb,bm,urbis,bxl,osm,photon,nav external
```

### 4.2 Containers as deployed

What runs in production: the APK on phones, and the containers on the shared OVH server behind its Caddy. No Aspire
AppHost and no development container appears here. Google, the upstream sources and the uptime monitor are external.
The other applications on the server are left out.

```mermaid
flowchart TB
    driver([👤 Driver])
    admin([👤 Administrator])

    subgraph phone[Android phone]
        app[ParkingTracker.App<br/>.NET MAUI Blazor Hybrid, Radzen<br/>decision engine, background alerts]
        devdb[(Device SQLite<br/>card, places, parking session<br/>field-level encryption)]
    end

    subgraph vps[Shared OVH VPS-1, Docker Compose project parking-tracker]
        caddy[Shared Caddy<br/>TLS, reverse proxy<br/>api, admin and apex host names]
        api[ParkingTracker.ApiService<br/>ASP.NET Core + Pivot Containers.API<br/>REST v1, token exchange, outbox writes]
        jobs[ParkingTracker.RefreshJobs<br/>Hangfire server<br/>refresh per area, outbox drain]
        web[ParkingTracker.AdminWeb<br/>Blazor Server + Radzen<br/>allow-listed admins, job dashboard]
        mig[Migrator<br/>EF Core migration bundle<br/>one-shot per deployment]
        db[(PostgreSQL + PostGIS<br/>snapshots, runs, accounts,<br/>outbox, Hangfire schema)]
    end

    google[Google Identity<br/>OIDC, signing keys]
    upstream[Upstream open data<br/>parking.brussels, Brussels Mobility,<br/>UrbIS, bruxelles.be]
    ovhb[OVH Automated Backup<br/>daily, whole server]
    mon[Uptime monitor<br/>health and TLS checks]

    driver -->|uses| app
    admin -->|uses<br/>HTTPS, browser| caddy
    app -->|reads/writes<br/>sqlite-net, SQLite| devdb
    app -->|gets ID token<br/>Credential Manager| google
    app -->|token exchange, data queries<br/>HTTPS JSON, bearer JWT| caddy
    app -->|fallback when the API cannot answer<br/>HTTPS| upstream
    caddy -->|/api/v1 except /admin<br/>HTTP| api
    caddy -->|admin site<br/>HTTP, WebSocket| web
    web -->|signs admins in<br/>OIDC code flow + PKCE| google
    web -->|admin endpoints, token exchange<br/>HTTP, internal network| api
    web -->|job dashboard<br/>Npgsql, hangfire schema only| db
    api -->|ID token signing keys<br/>HTTPS JWKS| google
    api -->|reads snapshots, writes commands<br/>EF Core, Npgsql| db
    jobs -->|stages, publishes, records runs, drains outbox<br/>EF Core, COPY, Hangfire| db
    jobs -->|downloads pages<br/>HTTPS| upstream
    mig -->|applies migrations<br/>Npgsql, owner role| db
    db -->|daily backup of the server, nightly dumps included<br/>OVH| ovhb
    mon -->|probes health and TLS<br/>HTTPS| caddy

    classDef person   fill:#fce5cd,stroke:#b45f06,stroke-width:1px,color:#000
    classDef internal fill:#cfe2f3,stroke:#2c5aa0,stroke-width:1px,color:#000
    classDef external fill:#e8e8e8,stroke:#666,stroke-width:1px,color:#000
    class driver,admin person
    class app,devdb,caddy,api,jobs,web,mig,db internal
    class google,upstream,ovhb,mon external
```

### 4.3 Local development composition (not deployed)

On a developer PC the Aspire AppHost starts PostgreSQL with PostGIS (`postgis/postgis` image) and the three hosts.
Sign-in
uses OAuth clients of a separate Google Cloud project for development; the emulator reaches the API through the
emulator's host address. There are two Google Cloud projects. Development has a Web client and an Android client with
the debug key's SHA-1. Production has a Web client and an Android client with the release key's SHA-1. A package and
SHA-1 pair can be registered in one project only. Release builds use the production Web client ID and debug builds
the development one, and the API accepts both as audiences. Until 2026-12-01 the release key's Android client was in
the development project (added 2026-11-26) so the owner could sign in from the released APK on a phone; it then
moved to the production project, whose consent screen is published.

```mermaid
flowchart LR
    dev([👤 Developer])
    subgraph aspire[ParkingTracker.AppHost, local only]
        pg[(postgres container<br/>postgis image)]
        apidev[ApiService<br/>Scalar at /scalar]
        jobsdev[RefreshJobs]
        webdev[AdminWeb]
    end
    googledev[Google Identity<br/>development project, test users]
    emu[Android emulator<br/>ParkingTracker.App, debug build]

    dev -->|starts, opens dashboard| aspire
    apidev -->|EF Core| pg
    jobsdev -->|EF Core, Hangfire| pg
    webdev -->|HTTP| apidev
    webdev -->|OIDC| googledev
    apidev -->|JWKS| googledev
    emu -->|HTTP via 10.0.2.2| apidev

    classDef person   fill:#fce5cd,stroke:#b45f06,stroke-width:1px,color:#000
    classDef internal fill:#cfe2f3,stroke:#2c5aa0,stroke-width:1px,color:#000
    classDef external fill:#e8e8e8,stroke:#666,stroke-width:1px,color:#000
    class dev person
    class pg,apidev,jobsdev,webdev internal
    class googledev,emu external
```

The AppHost follows the scaffolding rules: `Properties/launchSettings.json` with `https` and `http` profiles and fixed
dashboard ports, a `UserSecretsId`, secrets as `AddParameter(..., secret: true)` (Google client IDs and the admin
client secret, the PostgreSQL password, the development token signing key), a dashboard link to the Scalar page, and
run instructions in `README.md`.

### 4.4 Solution layout

The canonical Pivot tree, adapted as 3.13 decides. `new` marks a project that does not exist yet; `S4` marks what
stage S4 added.

```text
ParkingTracker.slnx                               everything that builds on a PC (the MAUI host stays out, as today)
deploy/                                           S4   compose.yaml, Caddy block, role SQL, pt-deploy, provisioning
src/
  Containers/
    API/ParkingTracker.ApiService                 S4   ASP.NET Core, Pivot Containers.API, health, Dockerfile, sign-in (S5)
    Jobs/ParkingTracker.RefreshJobs               S6   Hangfire server, recurring jobs, outbox drain, Dockerfile
    Shadow/ParkingTracker.ShadowCompare           S6   hourly shadow comparison worker, no HTTP endpoint, Dockerfile
    Aspire/Defaults/ParkingTracker.ServiceDefaults  S4   OpenTelemetry, health checks, resilience (server hosts)
    Aspire/Hosting/ParkingTracker.AppHost         S4   local composition only, never deployed
    UI/
      Core/ParkingTracker.Shared                  phone Razor components (moves to Radzen)
      Core/ParkingTracker.ViewModels              phone view models (adds Account, Places)
      Core/ParkingTracker.Admin.ViewModels        new  admin view models and admin API client interfaces
      Hosting/ParkingTracker.App                  MAUI host (adds sign-in, device persistence wiring)
      Hosting/ParkingTracker.AdminWeb             new  Blazor Server + Radzen, Hangfire dashboard, Dockerfile
  Core/
    ParkingTracker.Domain                         shared: decision engine (unchanged) and the aggregates of both contexts
    ParkingTracker.Application                    phone use cases (existing) and the card, places, session commands
    ParkingTracker.Backend.Application            S5   sessions (S5), refresh pipeline, data queries, admin commands (later)
    ParkingTracker.Contracts                      S5   v1 transport records, no dependencies
  Infrastructure/
    ParkingTracker.Infrastructure                 upstream clients and parsers (jobs and phone fallback),
                                                  the phone's API client, embedded reference data
    ParkingTracker.Persistence.EntityFrameworkCore  S4   ParkingDataDbContext, PostgreSQL + PostGIS, migrations,
                                                  migration bundle Dockerfile
    ParkingTracker.Persistence.Device             new  sqlite-net repositories and rows, field encryption, schema steps
test/                                             mirrors src/, one test project per source project, plus:
  ParkingTracker.E2E.Tests                        emulator and upgrade tests (existing), API-mode scenario added
  ParkingTracker.Api.E2E.Tests                    S4   API (jobs and admin later) against Testcontainers PostgreSQL
  fixtures/                                       parity fixtures (existing) and recorded WFS pages for the jobs
```

No `ParkingTracker.IntegrationEvents` project: nothing leaves the service as a message (3.5). The migrator is not a
project: its image is built from `ParkingTracker.Persistence.EntityFrameworkCore` with
`dotnet ef migrations bundle --self-contained`.

### 4.5 Package references

All `Pivot.Framework.*` packages stay pinned together at 2.1.0 in `Directory.Packages.props`.

| Project | Pivot packages | Other notable packages |
| --- | --- | --- |
| Domain | `Domain` | none |
| Application (phone) | `Domain`, `Application`, `Tools.DependencyInjection` | FluentValidation |
| Backend.Application | `Domain`, `Application`, `Infrastructure.Abstraction` | FluentValidation |
| Contracts | none | none |
| Infrastructure | `Application` (as today) | `Microsoft.Extensions.Http` |
| Persistence.EntityFrameworkCore | `Infrastructure.Persistence.PostgreSQL` (brings `.EntityFrameworkCore`) | `Npgsql.EntityFrameworkCore.PostgreSQL.NetTopologySuite` |
| Persistence.Device | none (Pivot's `Domain` through `ParkingTracker.Domain`) | `sqlite-net-pcl` (brings SQLitePCLRaw 3 and the native SQLite library) |
| ApiService | `Containers.API`, `Infrastructure.Messaging.EntityFrameworkCore`, `Tools.DependencyInjection` | `Microsoft.AspNetCore.Authentication.JwtBearer`, `Scalar.AspNetCore` |
| RefreshJobs | `Infrastructure.Messaging.EntityFrameworkCore` | `Hangfire.Core`, `Hangfire.NetCore`, `Hangfire.PostgreSql` |
| AdminWeb | `Tools.DependencyInjection` | `Microsoft.AspNetCore.Authentication.OpenIdConnect`, `Radzen.Blazor`, `Hangfire.AspNetCore`, `Hangfire.PostgreSql` (dashboard only, no server) |
| App (MAUI) | as today, plus the device persistence | `Radzen.Blazor`, the AndroidX Credentials and Google Identity bindings (to verify, A6) |

Deliberately not referenced: `Pivot.Framework.Infrastructure.Scheduling` (3.6) and every
`Pivot.Framework.Authentication.*`
package (3.7). `Pivot.Framework.Containers.API` 2.1.0 still brings `Authentication.AspNetCore`, `Authentication.Caching`
(Redis), `RabbitMQ.Client` and `Microsoft.Data.SqlClient` as transitive dependencies (seen in S4); nothing calls them,
and ADR-0014's "not used" holds. Splitting them out of Containers.API is an upstream question for Pivot.Framework.

## 5. Data and integration design

### 5.1 Domain model

Not everything becomes an aggregate. What the upstream services publish (a street surface, a rule, an address point)
are facts without identity in this system: they stay value objects, and the decision engine stays a set of pure
domain services over them. Aggregates appear where something has identity and a lifecycle that we own.

#### Parking data context (server)

| Aggregate | Root and children | Invariants | Domain events |
| --- | --- | --- | --- |
| `CoverageArea` (`AggregateRoot<CoverageAreaId>`) | `AreaCode`, `AreaKind` (Municipality, Region), `MunicipalityProfile` (names, `MunicipalityKind`, UrbIS code, prefixes, lims; municipalities only), `RefreshSchedule` per job kind, child entities `PublishedDataset` (one per `SourceKind`) | One published dataset per source; the required source set follows the kind; a new dataset is accepted only within the `PublicationGuard` of the current one; `VerifiedAtUtc` only moves forward; freshness is computed, never stored | `CoverageAreaScheduleChangedDomainEvent`, `RefreshRequestedDomainEvent`, `DatasetPublishedDomainEvent`, `DatasetVerifiedUnchangedDomainEvent`, `DatasetRejectedDomainEvent`, `OfficialListChangedDomainEvent` |
| `RefreshRun` (`AuditableAggregateRoot<RefreshRunId>`) | area code, `RunTrigger` (Scheduled, Manual, Retry), attempt number, `ScheduledForDate`, status, `RunPeriod`, child entities `SourceFetch` (source, requests, rows, bytes, duration, `StepOutcome`, `FailureCode`, message, snapshot ID) | Status machine (diagram below); a run finishes once; `Succeeded` needs every required source published or verified unchanged; a failed step carries a code; durations come from the injected `TimeProvider` | `RefreshRunStartedDomainEvent`, `RefreshRunSucceededDomainEvent`, `RefreshRunFailedDomainEvent` |
| `DatasetSnapshot` (`LightweightAggregateRoot<DatasetSnapshotId>`) | area, source, fetched at, `ContentHash`, row count, `SnapshotStatus` | Staged rows are immutable; only the `CoverageArea` decides publication, the snapshot records it | none |
| `UserAccount` (`AggregateRoot<UserAccountId>`) | `SubjectHash`, created on (day), last seen on (day), child entities `DeviceSession` (family ID, refresh token hash, created, last used day, absolute expiry, revoked) | One account per subject hash; at most 5 active sessions (the oldest is revoked); a refresh token is used once, and reuse of a rotated token revokes its whole family; last seen is rounded to the day; erasure deletes the account and its sessions (hard delete, no soft delete) | none dispatched (sign-in, refresh and erasure finish in their command) |

The snapshot rows (`zone_surfaces`, `reserved_spaces`, `sector_mailles`, `address_points`, `parking_rules`, `works`,
`car_parks`, `charging_points`, `official_documents`, `area_outlines`) are not aggregate state. They are immutable facts
keyed by
`DatasetSnapshotId`, written by `COPY` and read by queries, in the shapes of the existing value objects.

`CoverageArea.GetFreshness(SourceKind, DateTimeOffset now, FreshnessPolicy)` returns `Fresh`, `Stale(age)`,
`Failing(age, lastFailure)` or `Missing`. `FreshnessPolicy` holds one `MaxAge` per source (5.3), is loaded from
configuration and validated at start.

Illustrative only (C#, Pivot 2.1.0 types, not a scaffold; headers and regions omitted):

```csharp
public Result PublishDataset(SourceKind source, DatasetSnapshotId snapshot, int rowCount, ContentHash hash,
    DateTime verifiedAtUtc)
{
    var current = _datasets.SingleOrDefault(dataset => dataset.Source == source);
    if (current is not null && current.ContentHash == hash)
        return current.MarkVerified(verifiedAtUtc);

    var guard = PublicationGuard.Check(current?.RowCount, rowCount);
    if (guard.IsFailure)
    {
        RaiseDomainEvent(new DatasetRejectedDomainEvent(Id.Value, source.ToString(), snapshot.Value, guard.Error.Code));
        return guard;
    }

    ReplaceOrAdd(PublishedDataset.Create(source, snapshot, rowCount, hash, verifiedAtUtc));
    RaiseDomainEvent(new DatasetPublishedDomainEvent(Id.Value, source.ToString(), snapshot.Value, rowCount));
    return Result.Success();
}
```

#### Driver assistant context (phone)

| Aggregate | Root and children | Invariants | Replaces |
| --- | --- | --- | --- |
| `ResidentCard` (`LightweightAggregateRoot<ResidentCardId>`) | `MunicipalityCode`, optional `SectorCode`, `CardPeriod`, mailles, lims, tolerance codes, `CardNumber` and `LicencePlate` (encrypted) | Valid from before valid to; a sector only for a street-list municipality; mailles only for a maille municipality and only with its prefixes; lims only from the municipality's list; plate in capitals; `ToParkingCard()` returns the existing `ParkingCard` record | `pt.card` |
| `SavedPlaces` (`LightweightAggregateRoot<SavedPlacesId>`, one per device) | child entities `SavedPlace` (`PlaceKind`: Home, Work, Favourite; label; `GeoPoint`, encrypted; address text) | At most one Home and one Work; at most 20 favourites; a point must be inside the Brussels box | new (R5) |
| `ParkingSession` (`LightweightAggregateRoot<ParkingSessionId>`) | position (encrypted), parked at, decision headline, optional `ParkingTimer` | One open session; a timer between 5 and 1,440 minutes, after the parking moment; `End()` closes it; `ToParkedCar()` keeps the shape the view models use | `pt.car`, `pt.timer` |
| `Vehicle` (`LightweightAggregateRoot<VehicleId>`, one per device, ADR-0031) | make code from `VehicleMakes`, model, model year, `FuelType`, `EuroNorm`, `ChargingConnector` set, battery kWh, range km, optional `LicencePlate` (encrypted, apart from the card's plate) | Make from the curated list or "Other"; model at most 60 characters; year from 1950 to the current year plus one (the caller passes the year); plugs, battery (1 to 250 kWh) and range (10 to 1,000 km) only for an electric car or a plug-in hybrid; `Create`, `Update`, `Restore`; `ToDetails()` returns the `VehicleDetails` record | new |

The device database also holds a single `DeviceOwner` row (a SHA-256 hash of the signed-in Google account ID, 5.8).
Device settings with no invariant (layer switches, alerts switch, welcome seen, permission snooze) stay in
`Preferences`.

#### Value objects and services that stay as they are

`GeoPoint`, `GeoBox`, `SurfaceShape`, `HouseNumber`, `HouseRange`, `SideRule`, `RuleSet`, `StreetRules`,
`SectorDefinition`, `ToleranceAgreement`, `Municipality`, `ZoneSurface`, `ParkingRule`, `SectorMaille`,
`AddressPoint`, `ReservedSpace`, `WorkItem`, `DecisionContext`, `SpotQuestion`, `DecisionStep`, `SpotDecision`,
`Verdict`, `ParkingDetector`, and the services `SpotDecider`, `AreaDecider`, `SurfaceStatusEvaluator`,
`SpotAnnotator`, `AddressAssigner`, `SectorModel`, `ZoneClassifier`, `PaidHours`, `BelgianHolidays`, `TariffText` and
`CardScopeEvaluator`. They are correctly modelled as value objects and stateless domain services; changing them would
risk parity for no modelling gain.

#### Domain type catalogue

| Type | Kind | Rule |
| --- | --- | --- |
| `CoverageAreaId`, `RefreshRunId`, `DatasetSnapshotId`, `UserAccountId`, `DeviceSessionId`, `ResidentCardId`, `SavedPlacesId`, `ParkingSessionId`, `VehicleId` | `StronglyTypedGuidId<T>` | Never `Guid.Empty`; one type per aggregate or entity; an EF value converter each on the server, mapped by hand to a row column on the phone (ADR-0026) |
| `AreaCode` | value object | Lower-case slug from the municipality IDs of the reference data, plus `region`; unique |
| `SourceKind` | enumeration | Zones, Spaces, Mailles, AddressPoints, Rules, Works, CarParks, Chargers, CityDocuments, AreaOutlines |
| `RefreshSchedule` | value object | Cron expression in Europe/Brussels, enabled flag |
| `PublicationGuard` | value object and policy | Rejects zero rows, and a drop of more than 20 % against the published count (per source, configurable) |
| `ContentHash` | value object | SHA-256 of the canonical rows, 64 lower-case hex characters |
| `FreshnessPolicy`, `Freshness` | value objects | Maximum age per source; result of the evaluation |
| `RunStatus`, `RunTrigger`, `StepOutcome`, `SnapshotStatus` | enumerations | See the state diagrams |
| `FailureCode` | value object | Dotted code, the same codes as the clients (`ParkingBrussels.Timeout`, `Refresh.GuardRejected`) |
| `SubjectHash` | value object | HMAC-SHA256 of issuer and Google `sub` with a server key, 64 hex characters |
| `RefreshTokenHash` | value object | SHA-256 of the 256-bit random refresh token; the token itself is never stored |
| `MunicipalityCode`, `SectorCode` | value objects | Known in the reference data |
| `CardNumber`, `LicencePlate` | value objects | Trimmed; plate in capitals; persisted encrypted; `LicencePlate` is shared by the card and the vehicle |
| `PlaceKind` | enumeration | Home, Work, Favourite |
| `FuelType`, `EuroNorm`, `ChargingConnector` | enumerations | Stored as their numbers, never renumbered (ADR-0031) |
| `VehicleMakes` | curated list | Stable lower-case make codes with brand names, "Other" last; a code is never renamed or removed |

Domain event payloads use primitives (Guid, string, int, UTC DateTime) and declare the Newtonsoft constructor that
keeps `Id` and `OccurredOnUtc`. There are no integration events.

#### State of a refresh run

A run starts, then succeeds, fails, or is found abandoned after a host crash.

```mermaid
stateDiagram-v2
    [*] --> Running: Start
    Running --> Succeeded: every required source published or unchanged
    Running --> Failed: a required source failed or was rejected
    Running --> Abandoned: host stopped, found at next start
    Failed --> [*]
    Succeeded --> [*]
    Abandoned --> [*]
```

A Hangfire retry starts a new `RefreshRun` with the same `ScheduledForDate` and the next attempt number, so every
attempt stays visible.

#### State of a dataset snapshot

A snapshot is staged, validated and either published or rejected; a rejected snapshot can be approved by an admin.

```mermaid
stateDiagram-v2
    [*] --> Staged: rows copied
    Staged --> Validated: parsers and shape checks pass
    Staged --> Rejected: invalid rows
    Validated --> Published: CoverageArea accepts it
    Validated --> Rejected: publication guard
    Rejected --> Published: admin approves
    Published --> Superseded: newer snapshot published
    Superseded --> [*]: cleanup after 7 days
    Rejected --> [*]: cleanup after 30 days
```

### 5.2 Keeping the parity-tested engine

Rules for every step: refactoring commits are separate from behaviour commits; the parity suite
(`test/fixtures/parity`, 20 scenarios), the domain tests and the emulator test stay green at every commit; no type the
parity tests touch is renamed or reshaped.

1. **Add, do not replace.** The aggregates are new types in new feature folders (`Features/ResidentCards`,
   `Features/SavedPlaces`, `Features/ParkingSessions`, `Features/CoverageAreas`, `Features/RefreshRuns`,
   `Features/DatasetSnapshots`, `Features/Accounts`). The engine's folders do not move.
1. **Bridge through value objects.** `ResidentCard.ToParkingCard()`, `ParkingSession.ToParkedCar()` and
   `CoverageArea.ToMunicipality()` produce the records the engine and the view models already use. A characterisation
   test per bridge proves that a card read from `pt.card` JSON through the aggregate yields the same `ParkingCard`, and
   that every parity scenario gives the same answer with a card built that way.
1. **Switch callers behind the ports.** `ISettingsStore` gets a database-backed implementation; the view models keep
   the port. The key-value implementation stays until the data migration (5.8) has shipped once.
1. **Reuse the parsers on the server.** The jobs call the existing `ZoneSurfaceParser`, `ReservedSpaceParser`,
   `SectorMailleParser`, `AddressPointParser`, `ParkingRuleParser`, `WorkItemParser`, `CarParkParser` and
   `ChargingPointParser`; the API serialises their output into `ParkingTracker.Contracts` records that mirror the value
   objects field by field; the phone's adapter maps them back. The API-mode parity test (6.7) proves the round trip.
1. **Not migrated:** the decider's `Func<>`-based `DecisionStep` chain, the sentence texts and the
   `OfficialListStatus` logic. They are pure and tested; only the source of their inputs changes.

### 5.3 Data ownership and freshness

| Data | Owner after the change | Refresh | Maximum age for a decision | When the job fails |
| --- | --- | --- | --- | --- |
| Street surfaces, zone colour, municipality | API, per municipality | daily | 36 h | Previous snapshot served until 36 h, then `503` stale and CAN'T VERIFY ("Parking data for Ixelles is out of date") |
| Reserved on-street spaces | API, per municipality | daily | 36 h | same |
| Mailles and the card-form options | API, per municipality | daily | 36 h | same; the card form shows "options unavailable" |
| Address points | API, per municipality | daily | 36 h | same |
| Paid days, hours, tariffs | API, region | daily | 36 h | The engine's rule "rules unavailable, assume paid hours" stays; staleness gives CAN'T VERIFY |
| Roadworks and traffic events | API, region | hourly | 3 h | Note omitted with "roadworks unknown", as today when the source fails |
| Car parks, EV charging points | API, region | daily | 7 days (map layers only) | Shown with an "as of" date; never used for a verdict |
| Municipality outlines (UrbIS `urbadm_mu`) | API, region | daily | 7 days (they change rarely, and a failed night must not block every box) | Municipal box answers stop with `503`, because no box can tell which areas it touches |
| City of Brussels sector documents (fingerprints) | API, `bruxelles` area | every 6 h | 7 h | `OfficialListStatus.Unverified`; City answers stop, as today |
| City street lists, tolerance lists, municipalities (ADR-0043, step 2) | API, region: the sources `Municipalities`, `CitySectors` and `ToleranceSectors`, seeded from files of the persistence project at the jobs host's start and published again only by a later seed or an admin | on change (Python tools, then a new seed) | none: the policy lists 3650 days so the sources never go stale; the answer carries `asOf` | `GET /reference-data` is `503` only when a source was never published |
| Paid-now evaluation, holidays, Brussels time | Phone, computed | at every check | n/a | n/a |
| Map tiles (OpenStreetMap), zone WMS image | Phone, live (tile policies forbid proxying without agreement) | live | n/a | map without background |
| Address search (Nominatim) | Phone, live, only the typed text | live | n/a | "search unavailable" |
| Address suggestions while typing (Photon, ADR-0041) | Phone, live, only the typed text, from 3 characters after 300 ms | live | n/a | nothing shown; the search still works |
| Position, GPS accuracy, connectivity | Phone | live | ±25 m, 15 s (unchanged) | CAN'T VERIFY (unchanged) |
| Card, places, parked car, timer | Phone only (3.8) | user edits | n/a | n/a |
| Account, sessions | API | at sign-in and refresh | n/a | n/a |

Every data response carries `freshness`: one entry per dataset used (`areaCode`, `source`, `verifiedAt`, `status`). A
municipal box answer lists the outlines first and then one entry per area whose outline the box touches (5.5). A box
that
touches any area whose dataset is not fresh gives `503`.
The phone's adapter adds two failure codes, `ParkingApi.Unavailable` and `ParkingApi.Stale`, which the engine treats
like any other failed source.

### 5.4 Data model

The server tables, annotated with the domain type each column maps to. The snapshot row tables are shown once
(`ZONE_SURFACES`); the others follow the same pattern.

```mermaid
erDiagram
    COVERAGE_AREAS ||--o{ PUBLISHED_DATASETS : publishes
    COVERAGE_AREAS ||--o{ REFRESH_RUNS : "is refreshed by"
    REFRESH_RUNS ||--o{ SOURCE_FETCHES : records
    DATASET_SNAPSHOTS ||--o{ ZONE_SURFACES : contains
    PUBLISHED_DATASETS }o--|| DATASET_SNAPSHOTS : "points to"
    USER_ACCOUNTS ||--o{ DEVICE_SESSIONS : holds
    COVERAGE_AREAS {
        uuid Id PK "CoverageAreaId (StronglyTypedGuidId)"
        text Code UK "AreaCode (VO)"
        text Kind "AreaKind (enum)"
        jsonb Profile "MunicipalityProfile (VO, owned)"
        jsonb Schedules "RefreshSchedule per job kind (VO, owned)"
        int Version "aggregate version (Pivot)"
        timestamptz Audit_CreatedOnUtc "AuditInfo (Pivot owned type)"
        text Audit_CreatedBy "AuditInfo (Pivot owned type), account ID"
    }
    PUBLISHED_DATASETS {
        uuid CoverageAreaId PK "CoverageAreaId (child of aggregate)"
        text Source PK "SourceKind (enum)"
        uuid SnapshotId FK "DatasetSnapshotId"
        int RowCount "guard input"
        text ContentHash "ContentHash (VO)"
        timestamptz VerifiedAtUtc "freshness input"
    }
    DATASET_SNAPSHOTS {
        uuid Id PK "DatasetSnapshotId"
        text AreaCode "AreaCode (VO)"
        text Source "SourceKind (enum)"
        text Status "SnapshotStatus (enum)"
        int RowCount "row count"
        text ContentHash "ContentHash (VO)"
        timestamptz FetchedAtUtc "UTC"
        int Version "aggregate version (Pivot)"
    }
    ZONE_SURFACES {
        uuid SnapshotId FK "DatasetSnapshotId (row key part)"
        text ZoneId "ZoneSurface.Id"
        text FrenchName "ZoneSurface.FrenchName"
        text DutchName "ZoneSurface.DutchName"
        text Municipality "ZoneSurface.Municipality"
        int ColourCode "ZoneSurface.ColourCode"
        text ZoneCode "ZoneSurface.ZoneCode"
        geometry Shape "SurfaceShape, EPSG:3857, GiST index"
    }
    REFRESH_RUNS {
        uuid Id PK "RefreshRunId"
        text AreaCode "AreaCode (VO)"
        text Trigger "RunTrigger (enum)"
        int Attempt "attempt number"
        date ScheduledForDate "Brussels date"
        text Status "RunStatus (enum)"
        timestamptz StartedAtUtc "RunPeriod (VO)"
        timestamptz FinishedAtUtc "RunPeriod (VO)"
        int Version "aggregate version (Pivot)"
        timestamptz Audit_CreatedOnUtc "AuditInfo (Pivot owned type)"
    }
    SOURCE_FETCHES {
        uuid RunId FK "RefreshRunId (child entity)"
        text Source "SourceKind (enum)"
        text Outcome "StepOutcome (enum)"
        int Requests "count"
        int Rows "count"
        bigint Bytes "count"
        int DurationMs "duration"
        text FailureCode "FailureCode (VO)"
        text FailureMessage "plain text, no personal data"
        uuid SnapshotId "DatasetSnapshotId or null"
    }
    USER_ACCOUNTS {
        uuid Id PK "UserAccountId"
        text SubjectHash UK "SubjectHash (VO), keyed hash of the Google sub"
        date CreatedOn "day precision"
        date LastSeenOn "day precision"
        int Version "aggregate version (Pivot)"
    }
    DEVICE_SESSIONS {
        uuid Id PK "DeviceSessionId"
        uuid AccountId FK "UserAccountId (child entity)"
        uuid FamilyId "rotation family"
        text TokenHash UK "RefreshTokenHash (VO)"
        date LastUsedOn "day precision"
        timestamptz AbsoluteExpiryUtc "90 days after sign-in"
        timestamptz RotatedOn "null until the token is rotated"
        bool Revoked "reuse or sign-out"
    }
    SIGN_IN_CHALLENGES {
        text Nonce PK "random, single use"
        timestamptz ExpiresAtUtc "short lifetime"
    }
    ERASURE_LOG {
        text SubjectHash PK "SubjectHash (VO)"
        date ErasedOn "re-applied after a restore, purged after 6 months"
    }
    OUTBOXMESSAGES {
        uuid Id PK "event Id"
        text EventType "assembly-qualified CLR type"
        jsonb Payload "Newtonsoft JSON (PostgreSQL configuration)"
        bool Processed "drain state"
        int RetryCount "OutboxRetryOptions"
    }
```

`DEVICE_SESSIONS` holds one row per issued refresh token. A token whose row has `RotatedOn` set has been used, so
presenting it again is a reuse and revokes the family. `SIGN_IN_CHALLENGES` holds the nonces of 6.1: a nonce is
consumed atomically with `DELETE ... RETURNING` after the Google signature check, and expired rows are purged when a
challenge is created. The nonces are in the database, not in memory, so a deployment during a sign-in does not lose
them.

As built in S6 (migration `AddParkingData`, additive): `PUBLISHED_DATASETS` keeps the child entity's own `Id` as its
primary key and enforces "one dataset per source" with a unique index on `(CoverageAreaId, SourceKind)`; its
`SnapshotId` is a restricting foreign key, so the snapshot being served cannot be deleted. `SOURCE_FETCHES.SnapshotId`
is a plain column, because a run's history outlives the cleanup of its snapshot. Enumerations are `text`, the schedules
are one `jsonb` document keyed by job name, and `DurationMs` stores whole milliseconds. Every snapshot row table has
the key `(SnapshotId, Ordinal)`, where `Ordinal` is the position of the row in its snapshot, a foreign key to
`DATASET_SNAPSHOTS` that cascades, and, when it holds a geometry (`geometry(…,3857)`), a GiST index. `WORKS` and
`PARKING_RULES` keep the validity text upstream gave (`StartsAt`, `EndsAt`; `ActiveFrom`, `DisabledOn`);
`OFFICIAL_DOCUMENTS` holds the fingerprint of each City document; `AREA_OUTLINES` (migration `AddAreaOutlines`) holds
the
outline of each municipality (`AreaCode`, `NationalCode`, the two names and a `geometry(MultiPolygon,3857)`) and is
published as the `AreaOutlines` dataset of the region. `MunicipalityProfile` is not stored yet. Migration
`AddOutboxAndInbox` adds Pivot's `OutboxMessages` table (`jsonb` payload, `timestamptz` moments, a claim index) and the
inbox table `OutboxMessageConsumers`; the event history table is not created. The unit of work writes the outbox rows
in the same save as the aggregates and never drains them.

The snapshot stager (`ISnapshotRowStager`) copies the rows of one table with Npgsql binary `COPY` on the caller's
transaction, streaming an `IAsyncEnumerable` so no dataset is held in memory, and returns the row count and the
`ContentHash`. The hash is the SHA-256 of one byte stream, the canonical row encoding `pt-rows-v1`: the text
`pt-rows-v1` and the table name, then each row's column values in column order (without `SnapshotId` and `Ordinal`),
then the row count. A value is a tag byte and a little-endian payload: null, text (length and UTF-8), 32-bit and
64-bit integers, boolean, decimal (`decimal.GetBits` without trailing zeros), integer array, and geometry (length and
little-endian WKB without SRID). The same rows in the same order give the same hash; a changed, added, removed or
reordered row gives another, and a change of the encoding needs a new version tag. The reader
(`IPublishedDataReader`, whose `ReadTouchedAreasAsync` finds the areas a box touches) is a no-tracking query that joins
the rows to `published_datasets` in one statement, so only
the published snapshot is visible, by area code or by an EPSG:4326 bounding box (`ST_Intersects` on the GiST index),
and returns the datasets read with their `VerifiedAtUtc` so a caller can tell a missing dataset from an empty one.

Hangfire's tables live in the schema `hangfire` and are managed by `Hangfire.PostgreSql`. The inbox table that
`AddInboxSupport` creates holds the idempotency keys of "run now" (5.5). Database roles (7.2): `pt_owner` owns the
schema and runs migrations; `pt_api`, `pt_jobs` and `pt_admin_hangfire` get only the rights their host needs. Since
S6 pull request 6 those rights are per table: `deploy/sql/grants.sql` revokes and grants them again after every
migration, in one transaction, and `pt_shadow` (the shadow comparison, pull request 9) has a login with `CONNECTION
LIMIT 2`, SELECT on the published-data tables and SELECT and INSERT on `shadow.comparisons` (migration
`AddShadowComparisons`), nothing else. Since pull request 7
`pt_jobs` also reads and writes `coverage_areas` and `published_datasets`, writes `refresh_runs`
and `dataset_snapshots` (with `DELETE` for the cleanup), appends `source_fetches`, and may only `INSERT` into
`parking_rules`, `works`,
`car_parks`, `charging_points` and `area_outlines`. The account resource tables (`account_cards`,
`account_places`, `account_vehicles`, `account_parking_sessions`, migrations
`AddAccountResources` and `AddAccountVehicles`, 5.11) are read and written by `pt_api` only. The reference data tables
(`reference_municipalities`,
`reference_city_sectors`, `reference_tolerance_sectors`, migration `AddReferenceData`, ADR-0043) are read by `pt_api`
and
`pt_shadow`, and `pt_jobs` may `INSERT` into them and also `SELECT` from `reference_city_sectors`, because the City
documents check reads its list of documents there. Each row table has a deferrable snapshot key like the others; the
nested lists (documents, streets, tolerance agreements, prefixes) are `jsonb` columns of their row. `pt_jobs` owns the
empty `hangfire` schema, has `CONNECTION
LIMIT 10`, and no `CREATE` right on the database or
on `public`.

### 5.5 API contract outline (v1)

Base `https://api.<domain>/api/v1`. JSON, camelCase. Bounding boxes in EPSG:4326 as `minLon,minLat,maxLon,maxLat`,
validated to lie inside the Brussels box with a maximum size; geometries returned in EPSG:3857 as upstream sent them.
Errors are ProblemDetails from `ApiController`. Data responses carry `ETag` (hash of the snapshot IDs served) and
`Cache-Control: private, max-age=300`; `If-None-Match` gives `304`. Brotli and gzip on. The OpenAPI document
(`/swagger/v1/swagger.json`) is the contract; a committed snapshot `openapi.v1.json` is compared in a test.

| Method and route | Who | Answer |
| --- | --- | --- |
| `GET /me/preferences` (T8, ADR-0044) | signed-in driver, rate limit `profile` | body `{"language": ...}` with `en`, `fr`, `nl` or `null`; `null` when the account never chose one; `401` when the token names an account that no longer exists. From T7 the body also holds `appearance` (`FollowPhone`, `Light`, `Dark`), `navigationApp` (`Waze`, `GoogleMaps`) and `mapLayers` (five booleans), each `null` until chosen. |
| `PUT /me/preferences` (T8, ADR-0044) | signed-in driver, rate limit `profile` | body `{"language": "fr"}`; `204`; any other language is `400` with the problem type `Account.Language.Unsupported`; the last write wins (one field, no revision); erased with the account. From T7 the write is field by field: a field that is sent replaces the stored one and a field that is `null` stays; a body without any field is still `400` `Account.Language.Unsupported`; `Account.Appearance.Unsupported` and `Account.NavigationApp.Unsupported` are `400`. |
| `GET /me/card` and `PUT`, `DELETE /me/card` (T7, ADR-0043) | signed-in driver, rate limit `profile` | the decrypted card with a strong `ETag` (revision in quotes), `304` for a matching `If-None-Match`, `404` without a card. `PUT`: `If-Match` or `If-None-Match: *` (`428` without, `400` malformed, `412` stale, `413` above 40 KB). `DELETE`: `If-Match`, `204`. The first access moves an unmoved profile into its rows (5.11) |
| `GET /me/places` (T7, ADR-0043) | signed-in driver, rate limit `profile` | home, work and favourites with an `ETag`; an account without a row has empty places at revision `0` |
| `PUT`, `DELETE /me/places/home` and `/work`; `POST /me/places/favourites`; `PUT`, `DELETE /me/places/favourites/{id}` (T7) | signed-in driver, rate limit `profile` | one change applied to the current document; `If-Match` is required (`0` for an account without a row); the server creates the favourite's `id` (`201`); the 51st favourite is `400` `Places.Favourites.TooMany`; an unknown favourite is `404` |
| `GET`, `PUT`, `DELETE /me/parking-session` and `PUT`, `DELETE /me/parking-session/timer` (T7) | signed-in driver, rate limit `profile` | the parked car (`ParkedAt`, position, accuracy, label), its decision as codes (verdict, reason key, arguments; never a sentence) and its timer; the same preconditions as the card; the timer routes need the revision of the session and answer `404` without a session |
| `GET /me/vehicle` and `PUT`, `DELETE /me/vehicle` (T7, ADR-0043) | signed-in driver, rate limit `profile` | the vehicle of `account_vehicles` with a strong `ETag` (its own revision), `304`, `404` without a vehicle. `PUT`: `If-Match` or `If-None-Match: *` (`428`, `400`, `412`). `DELETE`: `If-Match`, `204`, and the row stays as a tombstone (5.11). `GET` and `PUT /me/profile` of ADR-0032 no longer exist: the routes were removed with the profile document (5.11) |
| `POST /sessions/challenges` | anonymous, rate-limited per IP (one bucket of 10 per minute shared with `POST /sessions`) | a one-time nonce, valid 5 minutes |
| `POST /sessions` | anonymous, rate-limited per IP | body: Google ID token; answer: access token, refresh token, expiry; `401` when the token is invalid |
| `POST /sessions/refresh` | anonymous (holder of a refresh token), rate-limited per IP, a policy of its own: 30 per minute | body: refresh token; answer as `POST /sessions`; one generic `401` for an unknown, revoked, expired or reused token, and a reuse revokes the family |
| `DELETE /sessions/current` | signed-in user | sign-out: revokes the session family named in the `sid` claim of the access token (`204`, also when it is gone); access tokens already issued work until they expire |
| `GET /me` | signed-in user | account ID, created on, last seen on, active session count |
| `DELETE /me` | signed-in user | erasure (`204`, also when the account is gone), see 6.1; the old access token then fails on `GET /me` with `401` |
| `GET /client-config` (S9, ADR-0039) | signed-in user, rate limit `account` | `{dataSourceMode, minimumAppVersion, maximumAges, accountResources}`: `accountResources` is `true` once the server holds the account resources of ADR-0043 (the new app starts its move and uses its API stores only when it sees it); the mode (`Upstream`, `ApiWithUpstreamFallback` or `Api`; an account on the admin allow-list gets `ClientConfig:OwnerDataSourceMode`, every other one, also an unknown account, `ClientConfig:DataSourceMode`), the minimum supported app version (dated since ADR-0043 step 7: `ClientConfig:MinimumAppVersion` takes effect on `ClientConfig:MinimumAppVersionEffectiveOn`, and until that UTC day the answer is `ClientConfig:PreviousMinimumAppVersion`), and the maximum age in seconds of each source from the freshness policy; no owner flag; `Cache-Control: private, no-cache` and `Vary: Authorization`. The phone keeps no copy of the answer: a start without a connection uses the built-in default (flag off) until the next good answer, and the marker `pt.accountMove` of the move keeps the stores on the server once the move ran |
| `GET /zones?bbox=` | signed-in user | street surfaces and `freshness`; `503` `parking-data-stale` |
| `GET /reserved-spaces?bbox=` | signed-in user | spaces and `freshness` |
| `GET /mailles?bbox=`, `GET /mailles/options?municipality=` | signed-in user | mailles and `freshness`; card-form options |
| `GET /address-points?bbox=` | signed-in user | address points and `freshness` |
| `GET /parking-rules?code=&at=` | signed-in user | rules in force at `at` (now when omitted), by code (all when omitted), and `freshness` |
| `GET /works?bbox=&at=` | signed-in user | roadworks and events active at `at` |
| `GET /car-parks?bbox=`, `GET /charging-points?bbox=` | signed-in user | map markers and `asOf` |
| `GET /official-lists/status` | signed-in user | City document status (Ok, Changed, Unverified) and checked at |
| `GET /reference-data` (ADR-0043) | signed-in user, rate limit `data` | `{municipalities, citySectors, toleranceSectors, asOf}`: the 19 municipalities and the sectors of the City and of the tolerance agreements as the phone reads them today, with `asOf` (when each source was published). Strong `ETag` = hash of the three snapshot ids, `Cache-Control: private, no-cache`; `304` for a matching `If-None-Match`; `503` `parking-data-stale` only when a source was never published, never because of age |
| `GET /freshness` | signed-in user | every area by source |
| `GET /areas/snapshot?bbox=` (stage S11) | signed-in user | every decision layer of the box in one answer |
| `GET /admin/areas`, `PUT /admin/areas/{code}/schedules/{job}` | admin, rate limit `admin` | areas with schedules and freshness; change or pause a schedule |
| `POST /admin/areas/{code}/refresh-requests` | admin, rate limit `admin` | body `{requestId, job}` (`Daily`, `Roadworks`, `CityDocuments` or `CitySectors`); `202` with `Location` (the run list of the area), also for a repeat of the same `requestId`; `400` for a job the area does not run, `404` for an unknown area |
| `GET /admin/refresh-runs?area=&status=&from=&to=&page=`, `GET /admin/refresh-runs/{id}` | admin | paged runs; one run with its steps |
| `GET /admin/datasets?area=&source=&status=` | admin | snapshots with counts and guard results |
| `POST /admin/datasets/{id}/approval`, `DELETE /admin/datasets/{id}` | admin | approve or discard a rejected snapshot |
| `GET /admin/sources/health?days=30` | admin | success rate and median latency per upstream source |
| `GET /admin/alerts` | admin | open problems: stale areas, failed runs, rejected datasets |
| `GET /health/live`, `GET /health/ready`, `GET /health/data` | anonymous, rate limit `health` | liveness, readiness (PostgreSQL), per-area freshness summary: `200` `Healthy` when every dataset is fresh, `503` `Degraded` otherwise (6.4) |

**How the phone uses the account routes (T7 steps 5 and 6, ADR-0043).**

- **Reference data.** `ApiReferenceData` sends `GET /reference-data` once per process and holds the answer in memory. It
  revalidates after one hour with `If-None-Match` (`304` keeps the copy; a failed revalidation keeps answering the
  copy). A
  first load that fails is the failure `ReferenceData.Unavailable`, which the decision turns into CAN'T VERIFY, never
  into
  an empty list. The phone embeds no reference file.
- **Revisioned resources** (`/me/card`, `/me/vehicle`, `/me/parking-session`, and the list of `/me/places`). A read
  sends the
  revision it holds as a strong `If-None-Match`; `304` keeps the copy in memory, `404` is "none". A replace sends
  `If-Match`
  with the revision, or `If-None-Match: *` to create; a delete sends `If-Match`. `412` means the revision is stale: the
  phone reads again and repeats the write once (the parked car instead keeps the session with the newer `parkedAt`).
  `400`, `413` and `428` are refusals that a retry does not change. The places commands always send `If-Match`, with `0`
  for an account without a row, and the timer routes send the revision of the session. `/me/preferences` has no
  revision;
  its `PUT` replaces only the fields that are sent.
- **Memory only.** Nothing of the driver's data is written to the phone. A copy is served for 30 seconds without a
  request;
  an older one is revalidated. A value that was never loaded and cannot be read is a temporary failure, never "nothing
  saved".
- **Offline.** An edit of the card, places, vehicle or preferences without a connection is refused with "No connection,
  not
  saved"; a server error says "Server unavailable, not saved" (a read says "No connection. Your saved data could not be
  loaded." or "Server unavailable. Your saved data could not be loaded."). The parked car is the one exception: it is
  the
  single pending write, latest wins, kept in memory, retried by every read and change and when the network returns, and
  lost with the process. The decision of the session is not sent (`null`): the phone checks the parked place again when
  a
  session is restored from the server and when the network returns, rebuilds the headline in memory, and updates the
  notification when the answer changed.
- **`409 profile-moved`.** The old profile route keeps the edit on the phone and shows "Not saved".
- **Move.** Once per device and account, `AccountMove` writes what the server does not hold yet, deletes on the server a
  section the phone cleared on purpose (a cleared marker not older than the last change of the section), reads the
  resources back, writes `pt.accountMove = <ownerHash>:moved`, and only then deletes the local copy (database and
  journal
  files, `pt.dbKey`, the keys of earlier versions and the web storage of the first version) and writes `:deleted`.

"Run now" is a non-generic `ICommand` that implements `IIdempotentCommand` with the client-generated request ID as its
key (`AddInboxSupport<ParkingDataDbContext>().AddIdempotentCommands()`), so a double click starts one run. It raises
`RefreshRequestedDomainEvent`; the Jobs host enqueues the job when it drains the outbox. Data queries use a no-tracking
read context that joins `published_datasets` to the row tables, so a query never reads a staged or superseded row. A
breaking change creates `v2` beside `v1`, and `v1` stays until the last app version that uses it is below 5 % of
active installs. The full operation descriptions, schemas and examples follow `docs-api-contracts` and live in the
OpenAPI document, not here.

As built in S6 pull request 9 (the admin endpoints): every route under `/api/v1/admin` carries the policy `AdminOnly`
(6.2) and
the rate limit `admin`, a token bucket per account of 60 requests per minute with a burst of 20. Run now is the command
`RequestRefreshCommand`, idempotent on the caller's `requestId` through the inbox; it raises
`RefreshRequestedDomainEvent`, which
the jobs host handles when it drains the outbox, so the run appears in the run list, with the trigger `Manual`, within
seconds.
Pivot's idempotency check is not atomic, so two concurrent requests with the same `requestId` can both start a run
(ADR-0037); a
sequential retry is always safe. The OpenAPI snapshot `openapi.v1.json` lists the admin operations.

As built in S6 (the read-only data endpoints, all `GET`, signed-in driver, no admin):

- **Box.** `bbox` is `minLon,minLat,maxLon,maxLat`, inside the Brussels box (50.75 to 50.93, 4.23 to 4.49, edges
  included), minimum below maximum, at most 0.08 degrees of longitude by 0.05 degrees of latitude (about 5.6 km by
  5.5 km). Anything else is `400` with a validation problem that never repeats the box.
- **Row cap.** A box answers at most as many rows as the phone asks upstream for the same layer: 3000 street
  surfaces, 5000 of every other box layer (spaces, mailles, address points, works, car parks, charging points). The
  server reads one row more than the cap; when that row exists the answer is `413` with the problem type
  `box-too-large` and no body about the box, so the phone sends a smaller box instead of drawing truncated data. A
  box with exactly the cap is served.
- **Time.** `at` is an ISO 8601 moment with an offset (one without is read as UTC) and defaults to now; it is read as
  text by the validator, so a value that is not a moment is `400` without being echoed. Rules and works
  use `ParkingRuleParser.InForce`, `WorkItemParser.RoadworksInForce` and `EventsInForce` of ADR-0034 on the stored
  validity texts, with the moment in Brussels time.
- **Freshness.** Every answer carries `freshness` (`areaCode`, `source`, `verifiedAt`, `status`) for each dataset
  used. Any dataset that is Stale, Failing or Missing, or no published dataset at all, is `503` with the problem type
  `parking-data-stale`. The four municipal box sources (zones, spaces, mailles, address points) check exactly the areas
  the box touches: the server stores the UrbIS outlines of the 19 municipalities (`AreaOutlines`, a region dataset
  refreshed daily and fresh for 7 days; the job refuses an answer that misses a municipality or names one twice, since a
  box over a missing one would touch no area and be answered without rows), and a box touches an area when it, grown by
  50 metres (a feature assigned to an
  area by attribute can sit just over its border), intersects the outline. The answer is `503` when the outlines are
  not published or not fresh, or when a touched area has no fresh dataset of the source (a touched area that never
  published it is `Missing`, as an area of the 19 that is not yet covered is, until S7). An area the box does not touch
  never counts. A box outside the
  region touches no area and is a `200` without rows, with the outlines as its only freshness entry. The outlines are
  part
  of the `freshness` entries and of the `ETag`. The mailles, `GET /mailles/options` and the region sources (rules,
  works, car parks, charging points, the City documents) do not use the outlines: the mailles are a region source (5.6),
  so the box endpoint reads the region dataset and `GET /mailles/options` answers the region's options, whatever valid
  municipality it is asked for. Phones read these endpoints only in the API modes (S9); in `Upstream` mode none
  does. Car parks and charging points use their 7
  days, roadworks 3 hours, the City documents 7 hours. `GET /freshness` is the report and answers `200` whatever the
  statuses.
- **Cache.** `ETag` is a strong hash of the snapshot IDs, their verification moments and what else decides the rows
  (the box, the code, and the moment: the exact instant when `at` is given, the minute when it defaults to now);
  `Cache-Control: private, max-age=300`; `304` for a matching
  `If-None-Match` (weak tags, lists and `*` accepted), decided after the freshness check so stale data is never `304`.
  `503` is `no-store`; `/freshness` is `private, no-cache`.
- **Limit.** The `data` policy: a token bucket per account of 120 requests per minute with a burst of 30, its own
  bucket apart from `/me` and the profile.
- **Official documents.** `GET /official-lists/status` returns the stored fingerprints and when they were checked; the
  phone decides Ok or Changed by comparing them with the fingerprints its lists were built from, and the stale `503`
  is its Unverified.
  The phone adapter answers the header check of a document from its stored fingerprint (a document the server does not
  hold is a `404`) and its download as a PDF with the stored hash, because the server stores only documents that were
  downloaded as a PDF; the check job (pull request 8) must keep that rule. The adapter reads the status once and keeps
  it
  for its lifetime, so one decision makes one request. The check of `verifiedAt` against the phone's clock (5.7) is in
  the adapter since S9: an entry older than the maximum age of its source in the phone's configuration (5.9) is refused
  with `ParkingApi.Stale`, whatever the server's status says. The adapter keeps no cache of the official lists now: it
  reads the status on every call, and the fallback of 5.9 reruns a whole decision on one source only.
  `GET /mailles/options` is not asked of the API: the phone's maille options always come from upstream, because they
  need a municipality that the phone port does not give.

### 5.6 Jobs design and run history

Recurring jobs, all in `Europe/Brussels` time, staggered so that at most two run at once (two Hangfire workers):

| Job ID | Content | Schedule |
| --- | --- | --- |
| `refresh:<area-code>` (19) | zones, spaces, address points of one municipality | daily, staggered between 02:30 and 05:00 |
| `refresh:region` | parking rules, car parks, charging points, municipality outlines, mailles | daily, 02:30 |
| `refresh:roadworks` | roadworks and traffic events | hourly |
| `check:city-documents` | fingerprints of the City sector documents | every 6 hours |
| `refresh:city-sectors` | the City sectors, rebuilt from their documents when a document changed (5.6) | daily, 04:30 |
| `cleanup:snapshots` | superseded snapshots after 7 days, rejected after 30, runs after 400 days, Hangfire history after 30 days, erasure log after 6 months | daily, 05:10 |

The nightly backup runs at 02:00 before the window, and the unattended OS reboot at 05:30 after it (7.1).

One run of `refresh:<area>`; the other refresh jobs run the same pipeline with their sources.

```mermaid
sequenceDiagram
    participant H as Hangfire (Jobs host)
    participant J as RefreshAreaJob
    participant M as Pivot mediator + validation
    participant R as RefreshRun aggregate
    participant U as Upstream client (existing)
    participant S as Snapshot stager (COPY)
    participant A as CoverageArea aggregate
    participant DB as PostgreSQL
    participant O as Outbox drain (Jobs host)
    H->>J: RunAsync(areaCode), one at a time per area
    J->>M: Send(StartRefreshRunCommand)
    M->>R: Start(area, trigger, attempt)
    M->>DB: save run (unit of work)
    loop each required source of the area
        J->>U: paged requests over the area envelope
        U-->>J: Result per page (parsed value objects)
        J->>S: COPY rows into a new snapshot (Staged)
        J->>M: Send(PublishDatasetCommand)
        M->>A: PublishDataset(source, snapshot, rows, hash)
        A-->>M: Published, Unchanged or Rejected
        M->>DB: area, snapshot status, run step, outbox in one transaction
    end
    J->>M: Send(FinishRefreshRunCommand)
    M->>R: Succeed or Fail(step codes)
    M->>DB: save run and outbox
    O->>DB: read unprocessed events
    O->>O: handlers (re-register schedules, enqueue run-now jobs)
```

Rules:

- **Partitioning.** The region layers are read for the region envelope in tiles small enough to stay under the WFS
  `count` limits used today, with WFS 2.0 paging (`startIndex` and a stable `sortBy`). A municipality's layers are not
  read by box: every layer of the municipal sources has a municipality attribute, so the features are filtered on the
  server with the GeoServer `cql_filter` (no `bbox`) and paged the same way. A feature belongs to the one area its
  attribute names, so a feature on a border is never in two areas and no point-in-boundary test is needed. The mailles
  are a region source, because their codes cross the borders of the municipalities (`LIM_AUD_WABO`) and Bruxelles has
  none of its own.
- **Retries.** `AutomaticRetry` with 3 attempts after 5, 15 and 60 minutes, for transient failures only (`*.Timeout`,
  `*.Unavailable`, HTTP 5xx). A parse failure or a guard rejection fails the run without retry and waits for the next
  run or an admin.
- **Idempotency.** Every attempt writes a new snapshot; publication compares the content hash, so a rerun the same day
  publishes nothing new and only moves `VerifiedAtUtc`. A crash leaves staged rows that the cleanup job deletes.
- **Freshness is verification, not change.** An unchanged dataset that was checked successfully is fresh.
- **Concurrency.** `DisableConcurrentExecution` per area; an `HttpClient` handler allows 2 concurrent requests per
  upstream host; the user agent stays `ParkingTracker/1.0`, with today's per-source timeouts.
- **Start-up.** The Jobs host synchronises every recurring job from the `CoverageArea` schedules (idempotent
  `AddOrUpdate`, removes unknown IDs) and marks runs left `Running` as `Abandoned`. Pull request 6 delivers the first
  steps: it abandons the runs left `Running`, seeds the pilot areas (`region` and `bruxelles`, with their schedules;
  defaults that never overwrite what the admin changed) and registers the `heartbeat` recurring job. It runs as the
  first hosted service, so it ends before Hangfire and the outbox drain start.
- **Run history.** The `RefreshRun` and `SourceFetch` rows are the history the admin app shows (runs, steps,
  durations, rows, bytes, failure codes, published or rejected snapshot). Hangfire's own history is kept 30 days for
  the dashboard only; the domain history is kept 400 days.

As built in S6 pull request 7 (it depends on the egress firewall of pull request 7a, which must be merged and
provisioned
first, because the host now reads the upstream services):

- **Jobs.** `refresh:region` (rules, car parks, chargers, and from pull request 8a the municipality outlines, and
  from pull request 8b the mailles; daily from the area schedule, retried 3 times after 5, 15 and 60 minutes) and
  `refresh:roadworks` (the sites, then the traffic events, as one `Works` dataset; hourly at :10, retried once after 5
  minutes) run through one pipeline: start the run, publish each required source in its own transaction, finish the run,
  ping the dead-man check on success. Pull request 7 registered `Daily` and `Roadworks` of `region`; pull request 8b
  adds `refresh:bruxelles`, and pull request 8c adds `check:city-documents` (below). `cleanup:snapshots` deletes
  superseded snapshots 7 days after their replacement, rejected ones after 30 days, staged ones after one day and runs
  after 400 days, with their rows and steps by cascade, in batches of 500 with every batch in its own transaction.
  Hangfire keeps job history 30 days.
- **Publication transaction.** One explicit transaction per source: `lock_timeout` of 20 s (below the 30 s command
  timeout), a row lock on the area
  (`SELECT ... FOR UPDATE`; another publication of the area waits, and a lock timeout or a command timeout during the
  wait becomes the transient `Refresh.AreaBusy`),
  a deferred check of the snapshot keys (they are `DEFERRABLE INITIALLY IMMEDIATE`, so rows are copied with Npgsql
  binary `COPY` before the snapshot row is saved), the snapshot, the dataset, the step and the outbox messages, then one
  commit. A failed save, such as an outbox insert that fails, leaves nothing visible; the published snapshot stays
  served
  while another is staged. An unchanged dataset or a failed download discards its rows with a rollback to a savepoint.
- **Guard per source.** An empty dataset is always refused; a drop of more than 20 percent is refused, except for the
  works
  (50 percent, because roadworks change in bursts). A refused snapshot is saved as `Rejected` with its rows, for the
  admin
  to approve, and the run records `Refresh.GuardRejected`.
- **Upstream reads.** Standard resilience is removed from the upstream client: one attempt per request, 12 s per call,
  no
  client timeout. A gate allows 2 requests in flight per host. A layer is read page by page in key order, each page
  starting after the features received, and ends only on an empty page, because a
  service may cap a page below the size asked for; more than `MaxPages` fails with `Refresh.PageLimit`, an answer over
  `MaxResponseBytes` with `Refresh.ResponseTooLarge`. 408, 429 and 5xx are `Unavailable` (transient); other statuses are
  `Refused`.
- **Runs never stay running.** The pipeline finishes every run it starts, except on shutdown; when the finish fails the
  run is
  abandoned, and the next start of a job abandons a run of the same area and job that has been running for more than
  `RefreshJobs:StuckRunAfter` (2 hours).
- **Run history.** `RefreshRun` now carries its `Job`; the index on the runs is `(AreaCode, Job, ScheduledForDate)`, and
  a
  retry is allowed only for the latest run of its area and job, once.
- **Deviations from the design.** `DatasetSnapshot.Stage` has an overload that takes the snapshot identifier, because
  the
  rows are copied under it before the snapshot exists; the index is on `ScheduledForDate`, not on the started time,
  which
  EF cannot index on an owned column; the host gate sits inside `UpstreamPageReader`, with no separate handler; the test
  fixtures are built in code, not recorded from the live services.

As built in S6 pull request 8c (the City documents check):

- **Job.** `check:city-documents` runs the `CityDocuments` schedule of `bruxelles` (every 6 hours at :20 by default, in
  Brussels time) through the same pipeline as the other jobs: one source, `CityDocuments`, fresh for 7 hours. It is
  retried twice, after 5 and 15 minutes, and only on a transient failure; one run at a time.
- **What it reads.** The ten distinct PDF addresses of the published `CitySectors` source (the table
  `reference_city_sectors`, ADR-0043), in address order. The jobs host seeds that source at its start from
  `city-sectors.json` in `Persistence.EntityFrameworkCore/Seeding/` when it has none (the seed never overwrites a
  published source and records no run), and the check fails with a clear message when none is published. The phone
  still embeds the same file until the phone step of ADR-0043, so the phone and the server check the same documents.
  Each document is one GET through the shared upstream client, with the 2-per-host gate, the 30 s limit of a document
  and the `MaxResponseBytes` limit enforced while the body is read. The fingerprint logic (SHA-256, size and the `%PDF`
  signature) lives in the shared `DocumentFingerprint` of the Upstream project (ADR-0034); the phone's
  document client calls the same code.
- **What it publishes.** Ten `SourceFingerprint` rows (`Url`, `ETag`, `Length`, `LastModified`, `Sha256`; the headers
  of the GET) in `official_documents`, under the area `bruxelles`, read by `GET /official-documents`. An unchanged
  rerun verifies the dataset unchanged and stores nothing; a document that changed gives a new snapshot, replaces the
  dataset and raises `OfficialListChangedDomainEvent`, which is what the alert of pull request 10 will listen to.
- **Failures.** A request that fails or times out, a non-success status (408, 429 and 5xx are `City.Unavailable`, any
  other status `City.Refused`) or a body that is not a PDF (`City.BadResponse`, for example a page of the website in
  place of the file) fails the source and stores nothing: the previous dataset stays published and goes stale after 7
  hours. A body over the limit fails with `Refresh.ResponseTooLarge`.
- **Grants.** `deploy/sql/grants.sql` gives `pt_jobs` `INSERT` on `official_documents`, like the other row tables; the
  grants are applied after every migration, so no manual step follows.
- **Dead-man check.** The plan carries the key `CityDocuments`, which maps to no address yet: this pull request adds no
  server secret. The dead-man check and the alert for the City documents come with pull request 10.

As built for ADR-0043 step 11 (the City sector builder):

- **Job.** `refresh:city-sectors` runs the `CitySectors` schedule of the region (daily at 04:30, Europe/Brussels)
  through the same
  pipeline: one source, `CitySectors`, published through the run and the publication transaction, retried twice (after
  15 and 60
  minutes) and only on a transient failure; one run at a time. It replaces the Python builder that was run by hand
  (deleted).
- **What it reads.** The published `CitySectors` rows give the list of sectors, the address of the document of each
  and the parts a
  document does not hold (names, municipality, area, tolerances). Each document is one GET through the shared upstream
  client, kept
  in memory. A sector whose document has the SHA-256 the sector holds is passed on as it was; a changed document is read
  as text
  with its layout (`CityPdfText`, PdfPig: the jobs image is chiseled and has no `pdftotext`), parsed into street rows
  (`CityStreetTable` and `CitySideRule`, the port of the Python builder) and given the new fingerprint.
- **Guard.** The street count of a rebuilt sector is checked with the guard of the publication (at most 20 % fewer
  streets than
  the published sector, and at least one): an unreadable document (`Refresh.CitySectorUnreadable`), a drop
  (`Refresh.CitySectorStreetsDropped`), a body that is not a PDF (`City.BadResponse`) or a failed request fails the
  source and the
  published sectors stay. The check is on streets because the publication guard counts the ten sector rows.
- **Dead-man check.** The plan carries the key `CitySectors`, which maps to no address: no server secret is added.

### 5.7 A decision through the API

The decider is unchanged; only the port adapter behind it now calls the API, with the fallback of 3.15.

```mermaid
sequenceDiagram
    participant UI as View model or location service
    participant H as DecideSpotQueryHandler (unchanged)
    participant D as SpotDecider (unchanged)
    participant P as Port adapter (new: API, upstream fallback)
    participant API as ApiService
    participant DB as PostgreSQL (published snapshots)
    UI->>H: Send(DecideSpotQuery)
    H->>D: Begin(question)
    D-->>H: step: needs zones(box)
    H->>P: GetZonesAsync(box)
    P->>API: GET /api/v1/zones?bbox= (bearer, If-None-Match)
    API->>DB: ST_Intersects on the published zone snapshot
    API-->>P: 200 zones and freshness, or 503 parking-data-stale
    alt fresh, and verifiedAt within the maximum age by the phone's clock
        P-->>H: Result.Success(zones)
    else stale, unreachable, 401 after refresh, 429 or 5xx
        P->>P: upstream client when the mode allows it
        P-->>H: Result (success from upstream, or failure)
    end
    H->>D: Resume(result)
    D-->>H: next steps, then a verdict or CAN'T VERIFY
    H-->>UI: Result of SpotDecision
```

### 5.8 Mobile local database

> **Retirement (ADR-0043, accepted; built behind `accountResources` in phone release A).** The move is `AccountMove`,
> started by the profile sync; the local deletion is the host's `ILocalDataRemover`, which also clears the web storage
> of the first version. One release replaces this database with account resources on the server. On
> start-up, inside the gate (about 15 s, then in the background), and only when the signed-in account hash equals
> `device_owner`, the phone uploads the dirty card, places and vehicle sections with `If-Match`, re-reads and
> de-duplicates the favourites (label and coordinates, about 1 m), and writes the parking session and timer with
> `If-None-Match: *` (the newer `parkedAt` wins on `412`). Only when every write answered `2xx` with an `ETag` and a
> read-back matches does it store `pt.accountMove = <ownerHash>:moved` in `Preferences`. A separate idempotent step,
> run only when the marker hash equals the current owner, then deletes the database and journal files, `pt.dbKey`,
> `pt.card`, `pt.car`, `pt.timer`, `pt.appearance`, `pt.navigationApp`, `pt.layers` (sent first to `/me/preferences`,
only the fields the server holds no value for, and read back), `pt.clientConfig` (the cache of the removed
client-configuration cache; step 8), the migration markers (the host keeps them, so a migration never runs again) and
the Capacitor storage, and writes `:deleted`. Transient
> failures (network, `5xx`, `429`, `404` from an old server, key unavailable) retry and never delete; `400` and `413`
> get three tries, then "Saved data not moved, retry", and the database stays. A phone bound to another account
> uploads nothing and keeps its data until "Remove from this phone" or the bound account signs in. The code of this
> section (`Persistence.Device`, sync, merge) is removed by a follow-up pull request, once the app versions the server
> records show no account on a build that has it.

- One `SQLiteAsyncConnection` (sqlite-net-pcl, ADR-0026) on the SQLite file `parkingtracker.db` in the app's private
  data directory. `DeviceDatabaseInitializer` brings the schema up to date inside the existing start-up gate, after
  `LegacyDataMigration` (Capacitor to `Preferences`, ADR-0008) and before the sign-in screen.
- **Schema versioning.** `schema_version` holds one row per applied step (version, applied at). The steps are numbered
  classes with explicit SQL in `ParkingTracker.Persistence.Device`, applied in order, each in one transaction with its
  `schema_version` row; step 1 creates the tables below, step 2 (`AddVehiclesStep`, ADR-0031) adds `vehicles` and step
  3 (`AddSyncStateStep`, ADR-0032) adds `sync_state`. A released step is never edited. A database newer than the app
  stops the initializer with a failed `Result`. sqlite-net's `CreateTableAsync` is not used for the schema.
- Tables: `resident_cards` (municipality, sector, period, mailles, lims and tolerances as JSON columns, card number
  and plate as AES-GCM ciphertext), `saved_places` (kind, label, address text, coordinates as ciphertext),
  `parking_sessions` (coordinates as ciphertext, parked at, headline, timer end and minutes, ended at), `device_owner`
  (one row: the hash of the bound account and the moment it was bound), `vehicles` (step 2: make code, model, model
  year, fuel and Euro standard as enum numbers, plugs as a JSON array of numbers, battery kWh, range km, plate as
  ciphertext), `sync_state` (step 3, one row: the base revision of the server copy, a changed flag, the
  pending-removal flag `erase_pending` and the moment each synced section last changed, in milliseconds since 1970;
  written by the stores (a user change), by `ProfileLocalStore` (the sync) and by the wipes) and `schema_version`.
  There is no outbox table (3.1). The phone holds one card, one list of places, one session and one vehicle profile,
  and the schema enforces it: a `slot` column that is always 1 and unique in `resident_cards`, `parking_sessions` and
  `vehicles`, a unique index on `position` and a partial unique index on `kind` for home and work in `saved_places`.
  Every row carries the identifier of its aggregate (`saved_places` also the identifier of the list).
- **Repositories.** One per aggregate (`ResidentCard`, `SavedPlaces`, `ParkingSession`, `Vehicle`): narrow ports in the
  phone's Application project, implementations by hand in `ParkingTracker.Persistence.Device`. They map each aggregate
  to row types that never leave the project and rehydrate through the aggregates' `Restore` factories (stored
  identifier, same invariants, no domain events), so an invalid row gives a failed `Result`. Queries use sqlite-net's
  single-table LINQ or hand-written SQL through `QueryAsync`.
- **Unit of work.** Every operation that changes the database calls `IDeviceUnitOfWork.BeginAsync()` and gets its own
  `IDeviceChangeScope`. The repositories stage inserts, updates and deletes in the scope they are given;
  `IDeviceChangeScope.CommitAsync` applies them in one `RunInTransactionAsync` call (commit when the delegate returns,
  rollback when it throws) and returns a `Result`. There is no shared list of staged changes, so one caller never
  commits what another staged. A scope holds the one write gate of the database until it is disposed: the settings
  store, `SettingsToDatabaseMigration` and any background writer are serialised, and the migration plans, writes and
  reads back inside one scope. Pivot's `IUnitOfWork`, `IAsyncCommandRepository`, EF Core repositories and outbox are not
  used on the phone.
- `FieldCipher` (AES-GCM, random 96-bit nonce per value, key ID prefix for rotation) is called by the repositories. The
  associated data of every value is the key ID plus a `FieldBinding` (table, column, row or aggregate ID), so a
  ciphertext copied into another column or row, or relabelled with another key ID, fails the tag check. The key is
  created on first use and stored in `SecureStorage` under `pt.dbKey`. The database file, its journal files, the
  preferences file of `SecureStorage` and the plain preferences file are excluded from Android backup (see *Backup*).
  Three different failures are never mixed up: **key unavailable** (the storage threw, or holds something that is not
  a key; `DeviceDataErrors.KeyUnavailable`) means the data may be fine and only cannot be read now; **key lost**
  (`DeviceDataErrors.KeyLost`: the storage holds no key, but the database holds encrypted rows) and **key missing or
  value rejected** (`DeviceDatabase.Key.Missing`, `DeviceDatabase.Cipher.Rejected`) mean these values can never be read
  (a restore on a new phone, a key that MAUI dropped, a changed or moved value). A field that cannot be decrypted
  fails the read of the aggregate; it is never dropped silently. `EncryptedDataProbe` decides "key lost" by counting
  the rows that hold a ciphertext: a card with a number or plate, any saved place, any parking session and a vehicle
  profile with a plate. It counts only the tables that exist, so a database not yet at the latest step still reports
  the encrypted rows it has.
- `SettingsToDatabaseMigration` runs once, after `LegacyDataMigration`: it reads `pt.card`, `pt.car` and `pt.timer`
  through the existing `SettingsJson` readers, creates `ResidentCard` and `ParkingSession` in one unit of work and
  writes the marker `pt.dbMigration`. It never overwrites a row, keeps the old keys in the release that migrates (a
  later release removes them) and gives up after three failed attempts, like `LegacyDataMigration`.
- **Implementation notes (S3).**
  - *Key storage.* The host keeps the 256-bit key in MAUI `SecureStorage` under `pt.dbKey`
    (`SecureStorageDeviceKeyStore`):
    a key from the system random generator, created on first use. A key in the Android Keystore itself would need Java
    interop that the pull request could not verify without a device; `SecureStorage` already wraps its values with a
    Keystore key, and its preferences file is excluded from backup. The port `IDeviceKeyStore` allows a later move to a
    Keystore key; the key ID in front of each value keeps old values readable.
  - *Never replace a key that could not be read.* `IDeviceKeyStore` answers a `Result<DeviceKey>`.
    Reading a key never creates one: `GetCurrentAsync` answers `DeviceDatabase.Key.Missing` when
    `SecureStorage.GetAsync`
    returns `null` without throwing, and `CreateCurrentAsync` makes a key only when `FieldCipher` asks for it. When the
    storage throws, or holds a value that is not a 256-bit key, the store logs the cause, answers
    `DeviceDataErrors.KeyUnavailable` and writes nothing, so a transient storage fault cannot orphan every stored field.
    A new key is returned only after `SetAsync` succeeded. `FieldCipher` also turns an exception of the key store, or a
    key of the wrong length, into `KeyUnavailable` and logs the cause.
  - *A key that MAUI dropped is not replaced silently.* MAUI Android answers `null` from `SecureStorage.GetAsync` after
    it failed to decrypt the entry, and removes the entry. A new key behind existing rows would leave them unreadable
    without anyone being told. Before `FieldCipher` asks for a key to be created it asks the port
    `IEncryptedDataProbe` (implemented in `ParkingTracker.Persistence.Device` by `EncryptedDataProbe`: a card with a
    number or plate, any saved place, any parking session) whether encrypted rows exist. With rows the encryption fails
    with `DeviceDataErrors.KeyLost` and creates nothing; a probe that cannot read the database is `KeyUnavailable`,
    never "no rows"; with no row (a first install, or after the removal below) the key is created. The host only keeps
    the key; it does not know the database.
  - *Re-entering the card after a lost key.* Reading the card or the car then fails with `DeviceDatabase.Key.Missing`,
    which is permanent: see the next note. `DeviceSettingsStore.SaveCardAsync` is the only way out: when staging the
    card fails with `KeyLost`, it stages the removal of the stale rows of the card, the session and the saved places in
    the same scope (one write gate), commits that, stages the card again (which now creates the key) and commits. A car
    that is saved meanwhile fails and writes nothing, so a parked car never wipes the card by itself.
  - *Unreadable is not "no data".* The repositories pass every failure other than `NotStored` on.
    `DeviceSettingsStore` throws `SavedDataUnreadableException` (an `InvalidOperationException`) from `GetCardAsync`,
    `GetCarAsync` and `GetTimerAsync`, instead of answering `null`, for a key that cannot be read now
    (`KeyUnavailable`, `IsTemporary`), a lost or missing key, a rejected ciphertext and an invalid row. The spot check
    (`DecideSpotQueryHandler`, also the parked-car alert that decides through it) answers **CAN'T VERIFY** with "Your
    saved card could not be read. Please enter it again." and never FREE; the card line shows "Card not readable" with
    the add-card link, and the card dialog opens empty with the same text. Screens that only decide what to show (the
    welcome dialog, the map layers, the alarm restore, the car card) use `GetCardOrNoneAsync` and its siblings, which
    read an unreadable value as none. A permanent failure is cached for the session, so it is not read and logged on
    every
    check, until the user saves a card (or saves or clears the car); a temporary one is retried every time. Writes that
    have to read first still fail on a temporary failure, so no write replaces what could not be read.
    `SettingsToDatabaseMigration` waits for the next launch and does **not** count the run as a failed attempt, so a
    storage fault never makes it give up.
  - *Deleted data does not come back.* While the marker `pt.dbMigration` is absent (the move has not finished, or will
    be retried), a save or clear of the card also removes the old `pt.card`, and a save or clear of the car removes the
    old `pt.car`, after the database change is committed; a timer without a car is never imported. Once the marker
    exists the old copies stay for the release, as stated above. A failed removal is logged and does not fail the call.
  - *Identity across loads.* Each phone aggregate has a `Restore` factory (`ResidentCard.Restore`,
    `ParkingSession.Restore`,
    `SavedPlaces.Restore` with `StoredPlace`) that rebuilds it from stored state with the stored identifier, checks the
    same invariants as the behaviours and raises no event. The rows store the aggregate identifier (and the list
    identifier for places), and the identifier is part of the associated data of the encrypted fields. An empty list of
    places has no row, so it gets a new list identifier on each load. `ParkingSession.Restore` also refuses a session
    that ended and still has a timer, as `StartTimer` refuses an ended session.
  - *One row, never overwritten.* `AddAsync` of the three repositories stages "insert only when the table is empty", so
    the move can never overwrite newer data; `UpdateAsync` replaces. The unique constraints of the schema are the last
    line of defence. Step 1 of the schema was changed instead of adding a step 2, because the branch is unmerged and no
    release contains it; from the first release on step 1 is frozen.
  - *Nothing stored.* Pivot's `Result<T>` cannot hold `null`: `GetAsync` of the card and session repositories answers
    the
    failure `DeviceDataErrors.NotStored` (kind `NotFound`) when nothing is stored.
  - *Where the settings go.* `DeviceSettingsStore` implements `ISettingsStore` over the repositories, so the view
    models,
    handlers and test hooks are unchanged. A timer that the session cannot hold (no car is saved, or the length is
    outside
    5 minutes to one day, as the test hook starts one) stays in `pt.timer` of the preferences, as in the first version.
  - *Start-up gate.* `StartupGate` runs `LegacyDataMigration`, then `DeviceDatabaseInitializer`, then
    `SettingsToDatabaseMigration`; the screens, the relay and the host application wait for it. The legacy migration
    still
    writes to the key-value store, so the database exists only after it. `DeviceSettingsStore` itself waits for the gate
    (`IStartupGate`) before every read and write, **outside** any scope (the move needs the write gate, so waiting
    inside
    a scope would deadlock). Every reader, including the background service, the boot receiver, `HandleParked`,
    `TimerRestorer` and `ParkingAlertCoordinator`, reads through this store, so an early read starts the gate and
    waits for the move instead of caching "no card". The gate creates the schema, and the store checks it again on first
    use.
  - *Backup.* `backup_rules.xml` and `data_extraction_rules.xml` exclude `parkingtracker.db` and its `-journal`, `-wal`
    and `-shm` files (domain `file`, the app's files directory, `FileSystem.AppDataDirectory`), the preferences file of
    `SecureStorage` with the key and the plain preferences file. Checked against the source of .NET MAUI Essentials
    10.0.130 (Android): `SecureStorage` writes the file named by its `Alias`,
    `Preferences.GetPrivatePreferencesSharedName("preferences")`, which is
    `{PackageName}.microsoft.maui.essentials.preferences`, so
    `be.parkingtracker.app.microsoft.maui.essentials.preferences.xml` (the Tink keyset of `EncryptedSharedPreferences`
    is
    a key of the same file). `PreferencesValueStorage` passes the shared name `parkingtracker` to `Preferences`, which
    `Preferences.android.cs` hands to `Context.GetSharedPreferences` as it is, so the plain file is
    `parkingtracker.xml`;
    it holds the migration marker, the old car and timer, the alerts, layers and welcome flags. It is excluded because a
    restored marker without the excluded database would tell the move that the data was already moved. The price: those
    preferences are not restored on a new phone either.
- **Binding to the account.** Whenever a signed-in account becomes known (after sign-in and `GET /me`, when the sheet
  opens, and when `AccountView` refreshes the state at start), `AccountViewModel` compares the hash of the API account
  ID
  (lowercase hex SHA-256 of the ID in the `N` format, so no account ID is stored in plain text) with `device_owner`
  through `IDeviceOwnerStore`; the owner row is the source of truth, so a restart or a closed sheet loses nothing. No
  owner: the account is bound, because migrated data belongs to the first account that signs in. Same hash: nothing
  happens and `IsOwnerVerified` is true (the sync service uploads only while it is). A different hash: the sheet asks
  "Remove and continue" or "Cancel", and a mismatch found at start opens the sheet; the first wipes the profile
  (places, vehicle, card and sync state, not the parking session) and binds the new hash, the second signs the new
  account out and keeps the data (a failed sign-out keeps the question and binds nothing). If the owner cannot be read
  right after a sign-in, the new account is signed out and an error is shown; on open or refresh the check is only
  tried again later. Account deletion calls `DELETE /me` first; a refused or failed call touches no flag and no data.
  Only after the server confirmed it, the app sets `sync_state.erase_pending` (the flag means "deleted on the server,
  not yet wiped here") and wipes everything (profile, parking session, owner and the flag, in one transaction) and
  cancels the reminder alarms. A wipe that fails is shown in the sheet, can be retried there, and runs again by itself
  at the next open or refresh while the flag is set, whatever the sign-in state, also after a restart. Each wipe is
  one transaction of `IDeviceDataWiper` in `ParkingTracker.Persistence.Device`; afterwards `DeviceDataResetNotice`
  makes the stores forget what they cached and the view models read their data again, so the screens show it empty
  without a restart. A phone that holds no place, vehicle or card (`IProfileLocalStore.ReadAsync` says empty; a
  profile that cannot be read counts as full) skips that question: it wipes the old sync state, binds the new hash and
  verifies it, because the old base revision must never be matched against another account's revisions.
- **What syncs (ADR-0032).** The home place, the work place, the list of favourites (one section), the vehicle and the
  residents' card with its number and plate. The parked car, the timer and the card photos never sync. The tokens live
  in `SecureStorage` (`pt.session`), never in the database.
- **Change tracking.** Every save or clear of a section by `DevicePlacesStore`, `DeviceVehicleStore` or
  `DeviceSettingsStore` stages, through `IProfileChangeTracker`, the section's `*_updated_at` (clock, in milliseconds)
  and `dirty = 1` in the scope of the data change, so data and stamp are committed together or not at all; after the
  commit the tracker raises `Changed`. Writing data that came from the server goes through `IProfileLocalStore` and
  never stamps. A section that was cleared keeps its moment, with no data.
- **Sync (`ProfileSyncService`).** The server no longer answers `/me/profile` (5.11); the rounds below are the code of
  the previous release, which follow-up A removes, and a phone with `accountResources` never runs them. One run at a
  time; later callers join it. It starts only when `OwnerVerification`
  holds the hash of the account read from `/me` in this run and the hash stored in `device_owner` equals it; otherwise
  it makes no call. A round reads the local profile as a `ProfileDocument` (a section without a moment carries the
  Unix epoch, which reads as "no moment") and the sync state, then `GET /me/profile` with `If-None-Match` of the base
  revision: 304 uploads with `If-Match` when `dirty`; 200 applies the server copy when the base is set and the phone
  did not change, otherwise merges, applies the merge and uploads it with `If-Match` of the revision just read when it
  differs from the server copy; 404 creates the profile with `If-None-Match: *` when the phone holds a section. `412`
  repeats from the read, at most three rounds (then `Error`); `400`, `413` and `428` are logged by status only and
  stop the run with the changes kept; a network failure or timeout ends `Offline` with the changes kept. The base
  revision is stored and `dirty` cleared in one transaction that first checks that no section moment changed since the
  snapshot; an edit made during the upload therefore keeps `dirty` and runs one more round, and applying a download is
  refused the same way. The state (`Synced`, `Pending`, `Syncing`, `Offline`, `Error`) has a `Changed` event;
  `AccountView`
  shows it under the account line (`syncText`): "Saved to your account", "Saving…", "Waiting for network", "Not
  saved, try later".
- **Document shape.** `schemaVersion` 1, `home`, `work`, `favourites` (always present, with its own `updatedAt`),
  `vehicle`, `card` and the optional `cleared` (`home`, `work`, `vehicle`, `card`: the moment a section that is absent
  from the document was cleared). The phone writes a `cleared` moment for each absent section that has a
  `*_updated_at` and reads it back as the moment of that absent section; the server accepts it only for a section that
  is absent from the same document, within a day ahead of its clock, and stores it in the encrypted JSON like the
  rest.
- **Merge (`ProfileMerge`).** Per section: the newer moment wins; a missing moment is older than any moment; on equal
  moments the server wins; a section cleared on the phone (no data, a moment) beats an older server value. Where
  neither side has a moment, the side that holds data wins over an empty one, so data from before the sync existed is
  not discarded; with data on both sides the server wins. A clear travels in `cleared`, so a clear made on another
  phone beats this phone's older value in a merge too; a document written before `cleared` existed has no moment for
  an absent section, which reads as "no moment". Applying a document writes only the sections that differ from the
  phone, in one transaction with the new sync state.
- **Triggers.** After the owner is verified (sign-in, open, refresh), when the app starts or resumes and when the
  network returns (`PlatformRelay` calls `ProfileSyncTrigger.RequestNow`), and two seconds after the last user change
  (`ProfileSyncTrigger` debounces the tracker's `Changed`).
- **Sign-out.** When the owner is verified, `AccountViewModel.SignOutAsync` asks for a sync and waits at most ten
  seconds for it (an unreachable server must not hold the sheet; the sync itself goes on). Only a request that
  actually ran a sync that ended `Synced` counts (`ProfileSyncResult.IsSaved`); a state kept from an earlier run
  proves nothing. It then signs out on the server and removes the places, vehicle, card and sync state (not the
  parking session and not `device_owner`) with `IDeviceDataWiper.WipeProfileIfSavedAsync`, which reads the changed
  flag in the transaction of the removal. If a change landed after the sync, nothing is removed and the signed-out
  sheet asks "Remove from this phone" or "Keep on this phone". Any other end of the sync (not saved, offline, timeout,
  did not run) opens the sheet with "Your latest changes are not saved to your account yet. If you sign out now they
  are removed from this phone.": "Sign out anyway" signs out and wipes without condition, "Stay signed in" changes
  nothing. An owner that was never verified signs out without a sync and without a wipe, because the data was never
  synced to this account. A failed server sign-out wipes nothing.
- **Races.** A caller that asks for a sync while one runs makes it go through one more pass when it ends (still one
  run at a time), so a change made after a pass read the phone is not left for the next trigger. A round that wrote
  nothing reads the changed flag again before it reports `Synced`. Every write of the sync (`ApplyAsync`,
  `MarkSavedAsync`) names the verified account hash and is refused, inside its transaction, when the phone is bound
  to another account or its profile was removed since the snapshot.

```mermaid
sequenceDiagram
    participant U as User
    participant S as Stores
    participant P as ProfileSyncService
    participant L as Device database
    participant A as API
    U->>S: save or clear a section
    S->>L: data + updated_at + dirty (one transaction)
    S-->>P: Changed (2 s debounce)
    P->>L: read local profile and sync state
    P->>A: GET /me/profile (If-None-Match base)
    alt 304 and dirty
        P->>A: PUT If-Match base
    else 200
        P->>P: apply server copy, or merge
        P->>L: write sections + base revision (only if no section changed)
        opt merge differs from server copy
            P->>A: PUT If-Match revision read
        end
    else 404 and the phone has data
        P->>A: PUT If-None-Match *
    end
    P->>L: base revision, dirty = 0 (only if no section changed)
```

- The upgrade job of `android.yml` gets a second leg: install the latest release, seed card, car and timer through the
  test hooks, install the new APK over it, and check that the card comes from the database and the marker says
  `migrated`.

### 5.9 Fallback and offline behaviour

| Situation | Behaviour |
| --- | --- |
| No internet | CAN'T VERIFY (unchanged) |
| Not signed in | Sign-in screen; no answer is given |
| Signed in, API reachable, data fresh | API data |
| API answers stale for the box | Upstream live fallback if the mode allows it, else CAN'T VERIFY with the stale reason |
| API unreachable, timeout (12 s), `429` or `5xx` | Upstream live fallback if allowed, else CAN'T VERIFY; the session is kept |
| Refresh token rejected (`401` from `POST /sessions/refresh`) | Sign-in screen; local data kept |
| City documents changed or unverified | City answers stop, as today |

The mode starts at `Upstream` in the first release with sign-in and moves to `ApiWithUpstreamFallback` for the owner
only. With ADR-0043 (accepted) the licence question Q1 is answered and `DataSourceMode` and `OwnerDataSourceMode` are
both `Api` for everyone. The upstream fallback code stays in the app, dormant, behind `dataSourceMode` as a
configuration kill switch, and leaves with the reader-code follow-up. While `Api` is set, a VPS outage gives CAN'T
VERIFY for everyone; the phone tells "Server unavailable" (the API answered with a failure) apart from "No
connection". There are no offline answers from cached data (decided by default, 10.2).

How the phone applies this (S9, pull request 2):

- **Sign-in is mandatory.** The shell (`MainLayout`) reads only the keystore: tokens present means the app opens, with
  no call to the server, so an offline start with an expired access token still works. No tokens, or an update
  required, shows the sign-in screen or the update screen instead of the page. Signing in, signing out and a refused
  session raise the session-changed event of the token store, and the shell swaps the screens at once. A `401` that
  a refresh cannot fix (the refresh token is refused, or the retried request is refused again) deletes the tokens;
  local data is kept. The sign-in screen names a missing Google Play services, a missing network, a cancel and a
  refused sign-in in words, and links to the privacy notice.
- **The configuration.** The phone starts from a built-in default (`Upstream`, minimum `0.0.0`, the ages of the
  freshness policy), loads its last good copy from the preferences at start-up, and refreshes it from
  `GET /api/v1/client-config` after a sign-in, at start-up when signed in and when the app resumes. A refresh that
  fails keeps the copy. An answer with an unknown mode, a minimum that is not a version or whose major version is more
  than one above the app's, or an age that is not positive is dropped whole and never kept, so a damaged answer cannot
  lock the phone out.
- **The minimum version.** An app older than the minimum shows the update screen, which links to the latest release
  page, also from the cached copy and without a network.
- **One source for a whole decision.** The decision queries (the spot check, the free-spot search, the area statuses,
  the map layers and the mailles) run through a pipeline behavior. In `Upstream` it runs the handler on upstream. In
  `Api` it runs it on the API; a `ParkingApi.Stale` or `ParkingApi.Unavailable` stays the answer (CAN'T VERIFY). In
  `ApiWithUpstreamFallback` it runs it on the API and, when any port recorded one of those two codes, runs the whole
  handler again on upstream and returns only that answer, never a mix. Other failures do not fall back. Each engine
  port has a mode-switching implementation that sends its calls to the source of the running decision (a call outside a
  decision follows the mode on its own), and every outcome is logged: `api`, `upstream`, `fallback <codes>` or
  `api-failed <codes>`.
- **Worst case.** A fallback costs the 12 s timeout of the API call plus the upstream decision.
- **Test hooks.** The emulator build adds `ptTest.seedSession`, `clearSession`, `setClientConfig` and `dataSourceLog`.
  They exist only in that build; CI fails a Release build whose assemblies contain them.

### 5.10 Vehicle catalogue and the account vehicle

Proposed in [ADR-0042](adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md);
only pull request 2a (the domain rules and the Open EV Data parser) is built. The EEA column codes, paging and
dataset licence are not verified yet (the EEA services were down on 2026-12-06) and are checked before the EEA code
starts.

**Catalogue snapshots.** Three new sources on the `region` area, on the pipeline of
[ADR-0011](adr/0011-store-upstream-data-as-versioned-snapshots-with-fail-closed-freshness.md): `VehicleRegistrations`
(11, aggregated EEA rows read from Discodata, EU-wide, 2010 to the latest year), `EvSpecifications` (12, the Open EV
Data file pinned to a commit, frozen at April 2025) and `VehicleCatalogue` (13, the variants the API reads). A variant
id is `v1-` plus a hash of its key, so a saved choice survives every refresh. A make or model needs at least 10
registrations. `FuelType` gains `Hydrogen` and `FlexFuel`; the domain has them from pull request 2a, but the phone
offers them from pull request 6, when the vehicle leaves the profile document. The freshness policy allows 45 days; a
stale catalogue is served with its `asOf` and never answers `503`.

**Job.** `refresh:vehicle-catalogue`, monthly on the 2nd at 06:15, outside the refresh window. Three steps, each a
publication of its own: the Open EV Data file, the EEA registrations, then the derived catalogue, only when both inputs
are published or unchanged. The usual guard, approval and cleanup apply. It has its own dead-man ping secret.

**Tables.** Migration `AddVehicleCatalogue`: `vehicle_registrations`, `ev_specifications` and `catalogue_variants`,
all keyed `(SnapshotId, Ordinal)` as in 5.4, and `account_vehicles` (account id, revision, key id, encrypted payload,
day of the last update). `pt_jobs` may insert the snapshot rows; `pt_api` may read them and change `account_vehicles`.

**API routes.** All need a sign-in. The catalogue routes use the `data` rate limit, with `ETag` and `private,
max-age=3600`:

| Method and route | Answer |
| --- | --- |
| `GET /vehicle-catalogue` | The catalogue version and the attribution text |
| `GET /vehicle-catalogue/makes` | The makes |
| `GET /vehicle-catalogue/makes/{makeCode}/models` | The models of a make |
| `GET /vehicle-catalogue/makes/{makeCode}/models/{modelKey}/variants` | The variants of a model |
| `GET /vehicle-catalogue/variants/{variantId}` | One variant in full |
| `GET`, `PUT`, `DELETE /me/vehicle` | The account vehicle, on the `profile` rate limit |

`/me/vehicle` follows the other account resources (5.5, 5.11): a strong `ETag` that is the revision, `If-Match` or
`If-None-Match: *` on `PUT`, `If-Match` on `DELETE`, `428` without a precondition and `412` on a stale revision.

**Account vehicle.** The vehicle leaves the profile document and the phone. It is encrypted on the server like the
profile ([ADR-0032](adr/0032-keep-the-drivers-profile-with-the-account-encrypted-on-the-server.md)), with the profile
key and an associated-data purpose of its own (`vehicle`), in its own table `account_vehicles` (5.11), and is erased
with
the account. It adds the catalogue variant id and the AC and DC maximum power. The first access copies the vehicle
section of the old profile into the table (5.11). A user's Euro class is a hint from the first registration year that
the user
confirms.

**Phone flow.** The Vehicle screen loads the vehicle when it opens, needs the network and keeps nothing on disk. The
user picks the make, then the model and variant from the API (or "Not in the list"), checks the prefilled energy,
battery and charging, and saves. An existing local vehicle is moved to the server once; a later release drops the
`vehicles` table. A feature that reads the vehicle may keep it in memory for the app session. `minimumAppVersion` is
raised only after the release is published.

**Delivery.** Every merge to `main` deploys, so each pull request leaves production consistent on its own.

| # | Pull request | Content |
| --- | --- | --- |
| 1 | Design | ADR-0042, this section, the Vehicle screen in `ui-design.md`, `THIRD-PARTY-NOTICES.md`; the EEA checks |
| 2a | Domain and Open EV Data | `FuelType` gains `Hydrogen` and `FlexFuel`, the text keys, `vehicle-makes.json` with its resolver, `CatalogueVariantId`, `EuroNormHint`, the Open EV Data parser and its fixture |
| 2b | EEA parser and builder | Source and job members, the EEA parser, `VehicleCatalogueBuilder`; waits for the EEA services, whose columns are not verified yet |
| 3 | Job | Migration, grants, stagers, the job, schedule, freshness, alert, memory test |
| 4 | Catalogue API | Routes, contracts, OpenAPI snapshot |
| 5 | Account vehicle API | `account_vehicles`, cipher purpose, `/me/vehicle`, legacy migration, erasure |
| 6 | Phone | API store and catalogue client, the new Vehicle flow, the one-time move, profile sync without the vehicle |
| 7 | Cleanup | After the release and the raised `minimumAppVersion`: drop the `vehicles` table and the old make list |

### 5.11 Account resources: card, places, vehicle, parking session (T7, ADR-0043)

The profile document is split into resources the phone reads and writes on their own. Each resource is one row per
account in its own table (`account_cards`, `account_places`, `account_vehicles`, `account_parking_sessions`,
migrations `AddAccountResources` and `AddAccountVehicles`), encrypted with the profile key under its own purpose: the
associated data is `pt-{purpose}|v1|{account}|{revision}|{schemaVersion}` with the purposes `card`, `places`, `vehicle`
and `parking-session`, so a
payload cannot be moved to another resource, account or revision. The columns are those of `account_profiles`
(`Revision` as the concurrency token, `SchemaVersion`, `KeyId`, `Payload`, `UpdatedOn`); the foreign key to
`user_accounts` cascades, so erasing an account removes the rows (6.1). `pt_api` has `SELECT`, `INSERT`, `UPDATE` and
`DELETE` on the four tables in `deploy/sql/grants.sql`; `pt_jobs` has no right on them.

- **The move.** `account_profiles` gains `MovedRevision` and `MovedOn`. A profile is split when `MovedRevision` is
  empty or lower than its `Revision`; it still has to be moved while its payload holds a document. The move decrypts the
  profile, writes the card and the places (the split) and copies the vehicle into `account_vehicles` (below), then
  empties
  the payload (`PayloadReducedOn` records the day); a part is
  overwritten only when the section of the profile is newer than the stored one (`UpdatedAt`), so a second split never
  replaces what the new app wrote; an empty favourites list that is newer replaces the stored favourites too. A payload
  that is damaged for good (the authentication tag does not match) marks the profile moved without rows and its payload
  is emptied, because nobody can read it. A key that is not configured (`Profile.KeyUnknown`), a payload that decrypts
  but is not a document this release reads (`Profile.DocumentUnsupported`) or any other failure leaves the profile
  unsplit and answers `500` without a
  cause, because the key can be back with the next deploy and the document would be lost. The profile, the card, the
  places and the vehicle are saved in one unit of work, so a move is all or nothing.
- **Lazy and eager.** The first access of the card, the places or the vehicle moves an unmoved profile. A maintenance
  pass in the API host (`AccountMaintenanceService`, one hour after the start and then every day; `AccountMaintenance`
  settings) moves the others, one account per scope, and then clears the forgotten parking sessions. It runs in the API
  host because only that host has the
  profile key and the rights on the account tables; the jobs host stays without account access (ADR-0043 names the jobs
  host, see the delivery notes of the ADR). One instance at a time runs a pass: it holds a PostgreSQL advisory lock
  (`pg_try_advisory_lock`) on the connection of its scope, and an instance that does not get the lock skips the pass.
  A profile that fails to move gets `MaintenanceFailedOn` set to today; the lists of that day leave it
  out and put the profiles that failed on an earlier day after the ones that never failed, so one broken profile does
  not use up the pass.
- **Revisions never restart.** A deleted card or a cleared parking session stays as a tombstone row (empty payload,
  revision raised by one). A read treats it as absent, and a create over it gets a revision above the deleted one, so an
  old `ETag` never matches a new resource.
- **The old route.** `GET` and `PUT /me/profile` no longer exist (answer `404`): the controller, its contracts, the
  problem type `profile-moved` and the OpenAPI entries were removed with the vehicle table. An old app that still calls
  the route gets a `404` and keeps its edit; `/client-config` answers `accountResources: true`, so a current app
  never calls it.
- **The vehicle.** `account_vehicles` follows `account_cards`: one row per account, the document is the
  `ProfileVehicleSection` of the contract encrypted under the purpose `vehicle`, with a revision, a strong `ETag`, a
  tombstone for a delete (the next create gets a higher revision) and a cascade with the account. `/me/vehicle` (`GET`,
  `PUT`, `DELETE`, rate limit `profile`) keeps its contract. Every access first moves an unmoved profile. **Copy.** The
  move copies the vehicle of the profile document into the table when the account has no vehicle row at all, so a
  vehicle written through the route before the copy wins, and a deleted vehicle (a tombstone is a row) does not come
  back, unless the vehicle of the profile is newer than the row (an older release wrote it after a rollback): then it
  replaces the row at a higher revision. The copied row starts at the revision of the profile plus one, so an `ETag`
  of the old profile revision gets a `412` and the phone reads again. Two moves of the same account that race end in
  one winner: the loser starts again, finds the profile moved and answers normally.
  The copy needs the profile key, which only the API host holds, so it runs there (the lazy access and the maintenance
  pass), never in a migration.
- **Clean-up.** The move empties the payload of a profile once it is copied (a profile without a vehicle ends with an
  empty payload too), so no 30-day wait and no reduction pass remain. A key that is not configured leaves the payload
  and tries again, because the document would be lost. The pass also clears the parking sessions last written more
  than 30 days ago (the age is the day of the last write, because the park time is encrypted); the row stays as a
  tombstone. The log carries counts only.
- **The table of the profile.** `account_profiles` stays as an empty, moved row per account until a later release
  drops it: that migration refuses to run while a row is unmoved or still holds a payload (ADR-0043, follow-up B), and
  it can only run after the release that moves the profiles has run its maintenance pass, because the copy needs the
  API host and the migrations run before the API starts (runbook, "Account resources").
- **Preferences.** `account_preferences` gains `Appearance`, `NavigationApp` and the five `MapLayers*` flags, all
  nullable, and `Language` becomes nullable. A previous release cannot read a row without a language; roll back only
  after the rows were checked.
- **Capability.** `GET /client-config` answers `accountResources: true`, so a phone knows the routes exist.

#### Phone side (steps 5 and 6)

The phone reads the reference data once from `GET /api/v1/reference-data` (`ApiReferenceData`: strong `ETag`, `304`,
revalidation after one hour, the copy in memory is kept when a revalidation fails; a failed first load is
`ReferenceData.Unavailable`). The stores `ApiSettingsStore`, `ApiPlacesStore` and `ApiVehicleStore` serve the card,
places, vehicle, parked car, timer, map layers, appearance and navigation app from the API behind the existing ports
and hold them in memory only; they answer from the device stores while `/client-config` does not say
`accountResources: true`. The parked car is the only edit that works offline: it is one pending write, latest wins,
retried by the next read or change, and a `412` keeps the session with the newer `parkedAt`. Every other edit without a
network is refused with "No connection - not saved". `AccountMove` runs once per device and account (section 5.8) and
`409 profile-moved` on the old profile route, which the server no longer answers (`404`), keeps the edit and shows an
error; follow-up A removes the profile rounds of the phone.

Known limit: the pending write of the parked car is held in memory only, because rule R13 allows no driver data on the
phone. A car parked while the phone is offline is lost if the app is killed before the network returns.

### 5.12 Detection state, vehicle kind and diagnostics (T9, ADR-0046)

The state of the detection is derived, not stored. `MobilityStateRule.Decide(MobilityFacts)` (Domain, pure) maps what
`ParkingDetector` knows (evidence seen, trip confirmed, in a vehicle, trip attempt), whether a car is saved and the
`VehicleKind` to `Unknown`, `Walking`, `Starting`, `Driving`, `Riding` or `Parked`; the first matching row wins.
`ParkingWatcher` evaluates it after each fix, activity transition and 15 s look and raises `StateChanged`.

`VehicleKindRule.Classify(car, origin, enteredAt)` tells the user's car from another vehicle: a trip that began within
`CarOriginRadius` (150 m, less the accuracy of the origin) of the saved car is `Car`; beyond it, `Other`; without a
saved car, an origin before the in-vehicle transition, or with a car saved after it, `Unknown`, which counts as the car.
The watcher reads the saved car at each look and latches the kind once per in-vehicle transition. For `Other` the
departure question is not asked, and a stop at the end of the ride is acknowledged and saves nothing.

`DetectionDiagnostics` (Application singleton) keeps the last 500 events as codes and distances rounded to 10 m, only
while the owner switches it on in Account, Detection diagnostics; nothing is stored, logged or sent. The view model
turns the codes into text from `DetectionDiagnosticsTexts` (English, French, Dutch). Logs of the watcher carry no
position. The thresholds stay constants in the Domain. The field-test protocol is in
[detection-field-tests.md](operations/detection-field-tests.md).

## 6. Cross-cutting concerns

### 6.1 Authentication flows

Mobile sign-in: the API issues a nonce, Credential Manager returns a Google ID token bound to it, and the API
exchanges the ID token for its own tokens.

```mermaid
sequenceDiagram
    autonumber
    participant App as ParkingTracker.App
    participant CM as Android Credential Manager
    participant G as Google Identity
    participant API as ApiService
    participant DB as PostgreSQL
    App->>API: POST /api/v1/sessions/challenges
    API-->>App: nonce (5 minutes, single use)
    App->>CM: Sign in with Google (Web client ID, nonce)
    CM->>G: account chooser, consent on first use
    G-->>CM: Google ID token (aud = Web client ID, nonce)
    CM-->>App: ID token
    App->>API: POST /api/v1/sessions (ID token)
    API->>API: validate signature (cached JWKS), issuer, audience, expiry, nonce
    API->>DB: find or create UserAccount by SubjectHash, add DeviceSession
    API-->>App: access token (15 min) and refresh token (rotating)
    App->>App: store tokens in SecureStorage, bind device_owner
    Note over App,API: later calls carry the access token; on expiry POST /sessions/refresh rotates both tokens
```

- The foreground service refreshes tokens without UI through `POST /sessions/refresh`, so the background parking alert
  keeps working.
- A refresh token is single use. Presenting a rotated token again revokes the whole family and forces a new sign-in.
- Sign-out (`DELETE /sessions/current`) revokes the family and clears Credential Manager's state on the phone.
- The login runs in Google's own UI, never inside the `BlazorWebView`, as Google requires.

Admin sign-in: the admin app runs the OpenID Connect code flow with Google, checks the allow-list, and exchanges the ID
token at the API for an admin access token that stays on the server.

```mermaid
sequenceDiagram
    autonumber
    participant B as Admin's browser
    participant W as AdminWeb
    participant G as Google Identity
    participant API as ApiService (internal network)
    B->>W: GET https://admin.domain/
    W-->>B: redirect to Google (code flow, PKCE, state, nonce)
    B->>G: sign in, 2-step verification
    G-->>B: redirect to /signin-oidc with code
    B->>W: GET /signin-oidc?code=...
    W->>G: exchange code (client secret, PKCE verifier)
    G-->>W: ID token
    W->>W: email_verified and sub on the allow-list, else 403
    W->>API: POST /api/v1/sessions (ID token, admin audience)
    API->>API: validate, sub on the allow-list, issue admin access token
    API-->>W: admin access token and refresh token
    W-->>B: HttpOnly __Host- cookie (8 h absolute, 1 h idle)
    Note over W,API: tokens stay in the admin app's server-side session store, never in the browser
```

**Account erasure** (`DELETE /api/v1/me`, the app's own endpoint): one command deletes the `UserAccount` and its
sessions (hard delete) and writes the subject hash to `ERASURE_LOG`, in one transaction. The app then wipes its local
database, the key and the tokens. The Google account itself is not touched; the privacy notice tells the user how to
remove the app's access in their Google account settings. Backups keep an erased account at most 6 months (7.5);
after a restore, the restore step of the runbook first exports `ERASURE_LOG` from the live database and applies it to
the restored one, before the API starts, with `pt-erasure-reapply` (a dry-run count first, then one transaction that
deletes the listed accounts created on or before the erasure day, merges the log and purges rows older than 6 months).
Erasing is not a ban: the same Google account can sign in again and gets a new account, which a later re-apply keeps
unless it was created on the day of the erasure. After a total loss nothing newer exists to re-apply. The erasure log is
purged after 6 months.

Inactive accounts (no sign-in or refresh for 24 months) are deleted by the cleanup job in the same way.

**Transactions on the session endpoints.** Pivot's `TransactionMiddleware` rolls back every response that is not `2xx`
or `422`. A family revocation answered with `401`, or a nonce consumed by a failed exchange, would be undone. The
`/sessions*` endpoints therefore run outside that middleware and commit through `IUnitOfWork` before they answer.

### 6.2 Authorization and admin hardening

| Control | Setting |
| --- | --- |
| API default | A fallback authorization policy requires an authenticated user on every endpoint; only the session, challenge and health endpoints allow anonymous access |
| Admin policy | `AdminOnly`: an access token with the admin role, issued only to an allow-listed `sub` in a session that the admin Web client started (the session flag and `Authentication:Google:AdminAudiences` of ADR-0038, which supersedes the shared audience of ADR-0037), and the same allow-list checked again on every `/admin` endpoint. A phone sign-in carries no admin role |
| Admin app pages | Fallback policy `AdminOnly` on every page, the Blazor hub and `/jobs`; only `/signin-oidc`, `/signout-callback-oidc` and the framework's static assets are anonymous |
| Allow-list | Google `sub` values, one per line, in the secret `admin_subjects` (`Admin:Subjects`), hashed with the subject hash key and read once at start by the API, and compared raw by the admin app, which never receives the hash key (a change needs a restart of `api` and of `admin`, runbook); e-mail kept only as a label; re-checked on every request (the `AdminOnly` handler for the API, `OnValidatePrincipal` for the admin app), so a removal blocks the next request |
| Hangfire dashboard | Mounted in the admin app at `/jobs` with `MapHangfireDashboardWithAuthorizationPolicy("AdminOnly")`, read-only (`IsReadOnlyFunc` is always true) and on its own database role `pt_admin_hangfire`: `SELECT` on the `hangfire` schema, no right on the application tables of `public` and none on the `shadow` schema, 3 connections; antiforgery on |
| Network path | Caddy routes `/api/v1/admin/*` nowhere from the internet; the admin app calls the API on the internal network (`http://parking-api:8080`) with the proxy key and the visitor's address in `X-Forwarded-For`; Caddy sends the proxy key to the admin app too |
| Admin sign-in nonce | The nonce sent to Google is the API's single-use challenge; the OpenID Connect handler's own nonce check is off and the API checks the nonce when it exchanges the ID token |
| Admin secrets | `admin_subjects`, `proxy_key`, `admin_oidc_client_id`, `admin_oidc_client_secret` and `admin_hangfire_connection`; the `admin` service never receives the subject hash key, the signing keys, the profile keys or `api_connection`; its Data Protection keys sit on the volume `admin-keys` |
| Rate limiting (API) | Per account: token bucket 120 requests per minute, burst 30, on data endpoints, and token bucket 30 requests per minute, burst 10, on `/me/preferences` and the account resources (policy `profile`); per account on every `/admin` endpoint: token bucket 60 requests per minute, burst 20 (policy `admin`); per IP: 10 per minute on `POST /sessions/challenges` and `POST /sessions`, 30 per minute on `POST /sessions/refresh` (many phones share a carrier address), 60 per minute on health, IPv6 partitioned by /64; global concurrency limit 64; `429` with `Retry-After` |
| Rate limiting (admin app) | Per IP: 20 per minute on `/signin-oidc` and anonymous requests, 300 per minute for signed-in admins |
| Security headers | HSTS (one year), `Content-Security-Policy` (`default-src 'self'`, `connect-src 'self'`, `frame-ancestors 'none'`, styles as Radzen needs, checked in a test), `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy` with everything off |
| Cookies | `__Host-` prefix, `Secure`, `HttpOnly`, `SameSite=Lax`, 8 h absolute, 1 h idle; Data Protection keys on a volume |
| Forwarded headers | Applied only when the request carries the proxy key the shared Caddy adds ([ADR-0029](adr/0029-trust-forwarded-headers-only-with-a-proxy-key-from-the-shared-caddy.md)); otherwise removed |
| Input limits | Caddy `request_body` 256 KB, Kestrel header limits, validated bounding-box size and position |

### 6.3 Security and privacy (GDPR)

| Personal data | Where | Purpose and protection | Retention |
| --- | --- | --- | --- |
| Card number, plate | Phone only, encrypted field (after S5A, ADR-0032: also in the account's encrypted profile on the server) | Card display | Until the user deletes it or the app (after S5A: until erasure) |
| Home, work, favourite places | Phone only, encrypted coordinates (after S5A: also in the account's encrypted profile) | Shortcuts (R5) | Until deleted (after S5A: until erasure) |
| Vehicle profile (S5A) | Phone, plate encrypted; server, inside the encrypted profile (ADR-0032) | Suggestions for charging and low-emission zones; follows the account | Until deleted or erasure; backups 6 months |
| Parked car position and timer | Phone only, encrypted coordinates | As today | Open session plus the last one |
| Google ID token | Phone memory and the exchange request only | Sign-in; never stored on the server | Seconds |
| Keyed hash of the Google account ID | API database | Contract (sign-in), abuse protection | Until erasure, or 24 months of inactivity |
| Created on, last seen on (day), session rows | API database | Session management, abuse protection | Same; sessions 90 days at most |
| Admin Google `sub` and e-mail label | Secret file on the VPS | Admin access | While the person is an admin |
| Bounding boxes of queries | Not stored. Caddy's access log drops query strings and keeps its default credential redaction; application logs never write a box next to an account | Data minimisation: a box plus an identity is a location | Logs 7 to 14 days |

Other rules: TLS only; PostgreSQL never reachable from the internet; secrets in files readable only by root and
mounted into the containers, never in `appsettings*.json`, images or build arguments; logs never contain e-mails,
tokens or precise coordinates (a user reference is the account ID). A privacy notice at
`https://parking.pivotsoftwares.com/privacy` and in the app states the table above, which the Google consent screen
also needs. A short data-protection note goes with ADR-0015. Upstream attribution is shown in the app's about screen.

### 6.4 Observability

| Need | Choice |
| --- | --- |
| Logs | Serilog (a Pivot `Containers.API` dependency) to the console in compact JSON; Docker's `local` log driver with rotation; read with `docker compose logs` |
| Health | `/health/live` and `/health/ready` (PostgreSQL through Pivot's `AddPostgreSqlHealthCheck`) on the API and the admin app; `/health/data` on the API (anonymous, rate limit `health`) answers `200` and `Healthy` when every dataset of every area is fresh and `503` and `Degraded` otherwise or when it cannot read the data, listing each area with the status of each source (a keyword check watches for `Healthy`); the jobs host has no HTTP endpoint, its Hangfire server heartbeat and the `heartbeat` job are in the database, read by the deploy gate and by `status` |
| Job facts | Durations, failures, row counts and freshness are domain data in PostgreSQL, shown by the admin app; they do not depend on telemetry |
| Admin alerts | `GET /admin/alerts` feeds an alert banner and list in the admin app (stale area, failed run, rejected dataset); e-mail later (decided by default, 10.2) |
| Uptime | An external monitor every 5 minutes on `/health/ready`, a keyword check on `/health/data`, and TLS expiry; alerts by e-mail and phone push |
| Dead-man switches | Pings for the nightly backup, the monthly restore test, each of the region, roadworks and Bruxelles refreshes, and one shared check that is pinged once every other municipality has a succeeded daily run for the day |
| Traces and metrics | `ServiceDefaults` and `AddPivotObservability` without an OTLP endpoint, so nothing is exported until an investigation needs it |
| Correlation | A small middleware copies `X-Correlation-Id` into Pivot's correlation context; the phone sends one per decision |

### 6.5 Resilience

Upstream: per-call timeouts as today (12 s, 30 s for documents), Hangfire retries for transient failures, no retry
inside a run. Phone to API: 12 s timeout, no automatic retry (a timeout is a failed source; the fallback decides).
Database: Npgsql connection resiliency on; migrations run before the new version starts. Outbox: `OutboxRetryOptions`
with 5 attempts. Google: the API caches Google's signing keys, so a Google outage stops new sign-ins but not requests
with the API's own tokens. The refresh pipeline of S6 pull request 7 makes one attempt per request and gives each call
12 s;
the retry belongs to Hangfire and only for a transient failure.

### 6.6 Configuration and secrets

Server hosts read non-secret defaults from `appsettings.json` and secrets from files mounted at `/run/secrets`
(`AddKeyPerFile`): the database passwords per role, the token signing keys, the subject hash key, the proxy key
(ADR-0029), the jobs host's connection string (`jobs_connection`, role `pt_jobs`), the optional dead-man URL of each
refresh job (`deadman_refresh_region_url` and `deadman_refresh_roadworks_url`, mounted as `DeadMan__Region` and
`DeadMan__Roadworks`, empty until the owner fills them), the admin client secret and the allow-list. The check of the
City documents has its own dead-man URL (`deadman_check_city_documents_url`, `DeadMan__CityDocuments`), the
municipalities
share one (`deadman_refresh_municipalities_url`, `DeadMan__Municipalities`, S7) and the shadow
comparison another (`deadman_shadow_url`, `DeadMan__Shadow`, mounted into the `shadow` service only), and the shadow
host has its own connection string (`shadow_connection`, role `pt_shadow`); the admin allow-list is `admin_subjects`
(`Admin__Subjects`, one Google `sub` per line, mounted into the `api` service, empty until the owner fills it). All of
them are created empty by `provision.sh`. The token signing
keys are two P-256 files, current and
previous (`token_signing_key_current.pem` and `token_signing_key_previous.pem`, empty until the first rotation, mounted
as `Tokens__SigningKeys__Current` and `Tokens__SigningKeys__Previous`), with the JWK thumbprint as `kid`;
`provision.sh --rotate-signing-key` moves the current key to the previous one and makes a new current key. The subject
hash key is the file `subject_hash_key` (`Accounts__SubjectHashKey`, base64 of 32 bytes). Outside Development the API
refuses to start without the current key and the subject hash key, with a key that is not usable, or with Google
settings (metadata address, issuers) that are not those of Google, so a test issuer cannot be switched on in a
deployment. After S5A (ADR-0032) a third key file, `profile_key` (current and previous, base64 of 32 bytes each),
encrypts the account profiles; `provision.sh` creates it once and the owner keeps a paper copy offline,
because losing it makes every stored profile unreadable. The subject hash key is never rotated: a new key orphans every
account and
the erasure log, so the owner keeps a paper copy offline. The Google client IDs are configuration
(`appsettings.Production.json`), not secrets. Development secrets are AppHost user secrets. The phone has the API
base URL and the Web client ID per build configuration; nothing secret ships in the APK.
`docs/reference/configuration.md` lists every configuration section with its defaults and which keys are secrets, in
the stage that adds them.

### 6.7 Test strategy: what is verified where

| Level | What it proves | Where | Runs |
| --- | --- | --- | --- |
| Domain unit | Aggregate invariants and transitions: publication guard, freshness around the limits with `FakeTimeProvider`, run state machine, session rotation and reuse revocation, card scope rules, one Home and one Work, timer bounds; existing engine tests unchanged | `test/Core/ParkingTracker.Domain.Tests` | PC and CI |
| Parity, upstream mode | The 20 recorded scenarios give the same verdicts and texts as before | existing parity tests | every commit |
| Parity, API mode | The same scenarios through the jobs' parsers, `COPY`, PostGIS, the API and the phone's adapter give the same verdicts, and the same texts except the source name in failure messages | `test/ParkingTracker.Api.E2E.Tests` (Testcontainers `postgis/postgis`) | CI |
| Application | Handlers with substituted repositories and ports; stale, unreachable and guard-rejected paths map to the right `Result`; erasure deletes everything of an account | `ParkingTracker.Backend.Application.Tests`, `ParkingTracker.Application.Tests` | PC and CI |
| Jobs | Recorded WFS pages (paging, empty answer, HTTP 500, timeout, malformed JSON): retries only on transient codes, guard rejects zero rows, rerun is idempotent, publication is atomic, abandoned runs are marked | `test/Containers/Jobs/...` with a stub `HttpMessageHandler` and Testcontainers PostgreSQL | CI |
| Persistence | Migrations apply on an empty database; the spatial query returns what WFS `bbox` returned for the fixtures; staged or superseded rows are never visible; roles cannot exceed their rights | `ParkingTracker.Persistence.EntityFrameworkCore.Tests` (no in-memory provider) | CI (Docker) |
| Authentication | Against a test issuer that replaces Google (test signing key and JWKS): valid token exchanged; wrong audience, expired, replayed nonce and unsigned tokens refused; refresh rotation and reuse revocation; erasure | API tests with `WebApplicationFactory` | PC and CI |
| API contract and hardening | OpenAPI snapshot unchanged; `503` `parking-data-stale`; `401` without token; `403` for a driver on admin routes; `429` with `Retry-After`; Scalar `200` in Development and `404` in Production; idempotent run-now | API tests | PC and CI |
| Admin app | Allow-listed account gets in; another account gets `403`; `/jobs` refuses a non-admin; removal from the allow-list takes effect on the next request; security headers present | `ParkingTracker.AdminWeb.Tests` (test authentication handler), bUnit for pages | PC and CI |
| Device persistence | Schema steps on a real SQLite file (empty and older versions, newer version refused), aggregate-to-row mapping round trip per aggregate, invalid rows give a failed `Result`, unit-of-work rollback, encryption round trip, missing key handling, settings-to-database migration, device owner binding | `ParkingTracker.Persistence.Device.Tests` | PC and CI |
| UI | Radzen components with bUnit (Radzen interop set up explicitly, `map.js` still strict); sign-in gate in the view models with a stubbed sign-in port | `ParkingTracker.Shared.Tests`, `ParkingTracker.ViewModels.Tests`, `ParkingTracker.Admin.ViewModels.Tests` | PC and CI |
| Device | Emulator test (existing checks) with a stubbed Google sign-in in the test-hooks build, one API-mode scenario against a fixture-backed fake API, API down, `429`, `5xx` and stale data giving CAN'T VERIFY or the fallback; upgrade leg of 5.8 | `test/ParkingTracker.E2E.Tests` | developer PC (ADR-0027) |
| Deployment smoke | Images start with a PostgreSQL container on the runner; migrator runs; health is green; anonymous calls to protected endpoints give `401` | `backend.yml` smoke job | CI |
| Live smoke | Jobs against the real upstream services, once by hand per stage | trait `Live` | on demand |

The existing stack stays: xUnit, FluentAssertions, NSubstitute, bUnit, `FakeTimeProvider`. Testcontainers is the one
new test tool, needed because in-memory providers are not used and the spatial query must be proven on PostGIS.

### 6.8 Languages of the answers (ADR-0044, step 3)

The API offers English, French and Dutch. The language is chosen per request and is never a field of the data answers.

- **Stored with the account.** `GET` and `PUT /me/preferences` hold `language` (`en`, `fr`, `nl`); the table
  `account_preferences` has one row per account, a foreign key to `user_accounts` that cascades, and no revision (the
  last
  write wins). `AppLanguage` in the domain reads the code, so a wrong value is `400` with
  `Account.Language.Unsupported`.
- **Choosing the culture.** `UseRequestLocalization` runs after authentication with the supported cultures `en`, `fr`
  and `nl` and English as the default. The providers, in order: the `Accept-Language` header; the language stored with
  the
  signed-in account (one lookup by primary key, only when the header gives no offered language); English.
- **Problem answers.** The result filter `ProblemTextsFilter` rewrites every `ProblemDetails` that a controller returns:
  `title` from `ProblemTexts.resx` by status (or by the problem type for the two parking data problems), `detail` from
  `ErrorTexts.resx` by the error code in `type`, and the messages of `validationErrors` whose code has an entry. A
  code without an entry gets the generic text of its status; the English `Error.Message` is never sent. A problem
  without a detail stays without one. `type` is not touched. The answer carries `Content-Language` and
  `Vary: Accept-Language`. The files live in the API host (`Resources/`), read through `IStringLocalizer<T>`; every
  error code of the domain and of the server application has an `ErrorTexts` entry, which an architecture test checks.
- **Validation messages.** The messages of the FluentValidation rules are in `ValidationTexts.resx` of the server
  application, the admin alerts in `AlertTexts.resx`; a rule without a message of its own uses the French and Dutch
  messages that FluentValidation ships.
- **Not localized.** The answers that are written outside MVC: `429` of the rate limiter, `413` and `400` of the
  rejected
  request, `401` of the bearer challenge and the `500` of Pivot's exception handler. The clients show their own text for
  them. The field messages of the automatic model-binding answer come from the framework and stay English.

### 6.9 The language on the phone (ADR-0044, step 4)

The phone shows English, French or Dutch. The account holds the choice; the phone keeps a copy so that it starts in the
right language without a network.

- **The copy.** One key of the plain preferences, `pt.language`, holds the bare code. It is written only from the
  answer of the server (or by the sign-in rule below), and read when the process starts. Android's own per-app
  language is not used: a choice made in the system settings of the app is not picked up, and the picker in Account is
  the only way to change the language.
- **Process start.** `MainApplication.OnCreate` reads the key with the platform `SharedPreferences` (the same file as
  `PreferencesValueStorage`, because MAUI `Preferences` is not ready yet), falls back to the first language of the
  phone's
  locale list that the app offers, else English, and calls `LanguageCulture.Apply` before the host is built. Every way
  into the app (the activity, the boot, alarm and activity-transition receivers, the location service) starts the
  process through this class, so each reads its texts in that language.
- **Cultures.** The UI culture is `en`, `fr` or `nl`; the formatting culture is `en-BE`, `fr-BE` or `nl-BE`, with
  `en-GB`, `fr-FR` or `nl-NL` when the data of the phone has no Belgian culture (checked at run time). Both are set as
  the default of every thread, never on one thread, so the main thread follows a change.
- **`Accept-Language`.** `LanguageHeaderHandler` adds the UI language to every request to our own API: the session,
  profile, preferences, parking data and client configuration clients. The upstream services get no header from it.
- **The rules (`LanguageViewModel`).** Before a sign-in: the kept language, else the phone's. At the end of a sign-in,
  when the owner check of a start or refresh passes (`AccountViewModel`), and on return to the front and when the
  network returns (through `ProfileSyncTrigger`): `GET /me/preferences`; an account without a language receives the
  phone's, and a different language of the account replaces the phone's (the server wins). Like the profile sync, the
  read waits until the signed-in account is verified as the phone's owner, so a session the API refuses is never ended
  by it. A failure leaves the phone as it is. A change in the sheet is `PUT` first; only on success is it kept,
  applied and the page loaded again. Offline, or when the write fails, nothing changes and the sheet says why.
- **Applying a change.** `AndroidLanguageApplier` sets the cultures, creates the three notification channels again (same
  ids, new names, which Android renames in place), shows the permanent notice again when the service runs, and plans the
  timer reminders again. `MainLayout` then loads the page again (`forceLoad`), which draws every screen in the new
  language, and sets `<html lang>`. The map starts where it starts after a cold launch. The body of a timer reminder
  is written in the new language when it is planned again (6.10).
- **Texts.** The notification texts are `NotificationTexts.resx` in the host with French and Dutch files; the language
  row and sheet use `LanguageTexts.resx` of the view models. The scanner holds the notification code of the host to the
  rule that no user text is written in code.

### 6.10 The words of a spot answer (ADR-0044, step 5)

The Domain writes no sentence. It returns a verdict, a `DecisionReason` (a `ReasonCode` and typed `ReasonArgument`s: a
place with its French and Dutch names, house numbers, a date, a moment, metres, a rule, a colour, source text kept as it
is, or another reason) and, for a timer, a `ReminderKind` with the time left. The records compare by value, so tests and
the shadow compare work on codes.

- **One formatter.** `DecisionTextFormatter` and `TimerTextFormatter` in the Application layer write the text for a
  culture from `DecisionTexts.resx` and `TimerTexts.resx` (English, French and Dutch). An entry is a format string whose
  numbered placeholders are the arguments, in order. Names are Dutch for `nl` and French for `fr` and `en`; weekday and
  zone colour names are entries of `DecisionTexts`, not culture data, so they do not vary with the platform. The English
  entries are the sentences of the first version, so the recorded parity fixtures still match.
- **Consumers.** The status block, the places, the card lines, the parking notification, the timer reminders (written
  when they are planned) and the test hooks render with the current UI culture; the test hooks render in English so that
  the emulator test reads stable text. A parked car keeps the headline in the language of the moment of parking, and a
  timer reminder that is already scheduled keeps the language of the moment it was planned: the reminders are planned
  again on a language change, but the stored headline is not rendered again.
- **Municipality notes.** `municipalities.json` holds a `noteKey` (`Etterbeek`, `SaintJosse`, `Uccle`,
  `WolSaintLambert`); the reason `MunicipalityNote` carries the key and `DecisionTexts` holds one
  `MunicipalityNote_<key>`
  entry per key. A key without an entry, or no key, writes nothing instead of failing a spot answer.
- **Diagnostics are not shown.** A source failure reads "Could not reach parking.brussels." in all three languages; the
  technical cause goes to the log through the error code.
- **Shadow compare.** It renders both decisions in English before it compares and stores them, so the
  `shadow.comparisons` columns and the classification do not change.
- **The rule.** The Domain folder is scanned since this step. A text in code that is not for a user (the parking
  detector's waiting reasons, the brand names of the vehicle makes, a time zone identifier) carries a
  `// not-user-text: <reason>` marker.

### 6.11 The phone's own texts (ADR-0044, step 6)

Every text the phone shows comes from a resource file in English, French and Dutch, read in the current UI culture.

- **Where.** One `<Feature>Texts.resx` per feature in `ParkingTracker.ViewModels/Resources` (for example `CarTabTexts`,
  `PlacesTexts`, `MapTexts`, `CardTexts`, `AccountTexts`, `ShellTexts`), with public generated classes so the Razor
  components read the same entries (`@CardTexts.X`). Texts of the host are in `ParkingTracker.App/Resources`
  (`NotificationTexts`, `CardScanTexts`), texts the Application writes for the phone in
  `ParkingTracker.Application/Resources` (`CardScanReasonTexts`, `AccountErrorTexts`, `SavedDataTexts`).
- **Formats.** An entry with values has numbered placeholders; `ResourceText.Format` fills it with the current culture.
- **No diagnostics.** A failure shows a fixed text, never the message of an exception or of the server.
- **The map script.** `map.js` holds no text; .NET passes the few texts it draws.
- **The rule.** The scanner covers the whole phone (view models, Razor, host and Application) since this step; the
  admin app follows in step 7. The fallback error line of `wwwroot/index.html` stays English, because it shows before
  the app can choose a language.

## 7. Infrastructure footprint, hosting and deployment

### 7.1 VPS and operating system

| Item | Setting |
| --- | --- |
| Plan | The owner's shared OVH VPS-1: 2 vCores, 4 GB RAM (3.7 GiB seen), 2 GB swap, 40 GB NVMe, Gravelines (D5). It also runs the `pivotsoftwares.com` website, Delivery Atlas and RaidManager's three environments, which leave Parking Tracker about 1 GB (ADR-0028) |
| Operating system | Ubuntu 24.04 as the server is; Parking Tracker changes nothing on the host. A versioned script in `deploy/` only adds its folder, its account, its Caddy sites and its timers, and can run again |
| Accounts and SSH | As the server is: `root` cannot sign in over SSH, key-only SSH. Parking Tracker adds `parking-deploy` (7.4), separate from RaidManager's `deploy` |
| Firewall | `ufw` as the server is: 22, 80 and 443 (and 8080 for another application); UDP 443 closed, so no HTTP/3; only the shared Caddy publishes container ports; Parking Tracker adds only its egress rules, which match its own bridge `pt-egress` (7.2, ADR-0036) |
| Updates | Unattended security upgrades, as the server is |
| Containers | Non-root, `read_only` where possible, `cap_drop: [ALL]`, `no-new-privileges`, hard memory limits (7.2) |

Checked once from outside after provisioning: no Parking Tracker port is published, and SSL Labs grades the three sites.

### 7.2 Compose stack, networks and roles

| Service | Image | Networks | Memory limit | Database role |
| --- | --- | --- | --- | --- |
| `api` | `ghcr.io/<owner>/parking-tracker-api` | `web` (alias `parking-api`), `data` | 224 MB | `pt_api`: reads snapshots, writes accounts, sessions, area commands and the outbox |
| `jobs` | `ghcr.io/<owner>/parking-tracker-jobs` | `data`, `egress` (`parking-tracker-egress`, no inbound) | 288 MB | `pt_jobs`: writes snapshots, runs, areas, the outbox drain state and the `hangfire` schema |
| `shadow` | `ghcr.io/<owner>/parking-tracker-shadow` | `data`, `egress` (no inbound) | 128 MB | `pt_shadow`: reads the published data, writes `shadow.comparisons` only (ADR-0037) |
| `admin` | `ghcr.io/<owner>/parking-tracker-admin` | `web` (alias `parking-admin`), `data` | 160 MB | `pt_admin_hangfire`: the `hangfire` schema only |
| `migrator` | `ghcr.io/<owner>/parking-tracker-migrator` (profile `migrate`, one-shot) | `data` | 128 MB | `pt_owner`: owns the schema |
| `postgres` | `postgis/postgis` major 17, pinned by digest; `shared_buffers` 48 MB, `max_connections` 40 | `data` (internal, never published) | 256 MB | superuser for administration only |

`web` is the server's external network to the shared Caddy. The connection budget is 40: API pool 10, jobs host
pools 4 for the domain data and 5 for Hangfire (`pt_jobs` is limited to 10), the migrator 2, the shadow job 2 and the
reserved superuser connections. `egress` is the outbound-only network of the jobs host and the shadow job; only they may
join it. `provision.sh` creates it as the Docker network `parking-tracker-egress` on the bridge `pt-egress`, without
IPv6; releases use it as an external network and cannot create another. `pt-egress-firewall` (ADR-0036) lets the bridge
send TCP 443 to public addresses and DNS to the host's upstream resolvers only: everything addressed to the host
(its services and every port another application publishes) is dropped in the raw table before Docker's DNAT, and
private, special-purpose and Docker ranges, other ports and all IPv6 are dropped. The rules match only `pt-egress`,
are applied at boot, whenever Docker starts and every 5 minutes, and a deployment is refused while they are not in
place. When `apply` fails, the unit disconnects every container still attached to the network, so a failed run fails
closed. The running total is 896 MB today (api 224, jobs 288, shadow 128, PostgreSQL 256) and 1056 MB with the admin app
of S8; the hosts use the workstation
garbage collector with `DOTNET_GCConserveMemory`, and the Jobs host runs one job at a time. Stage S6 measures each
container during a full refresh; a limit that is too small leads to an owner decision on a larger server, not a silent
raise.

Images are built multi-stage on `mcr.microsoft.com/dotnet/sdk:10.0` and run on a chiseled ASP.NET Core 10 image with
time-zone data and ICU (to verify), because the rules need `Europe/Brussels` and French text. The Pivot feed token is
passed as a BuildKit secret, never as a build argument. Data Protection keys of the admin app live on a named volume.

### 7.3 TLS, DNS and the reverse proxy

The server's shared Caddy terminates TLS with Let's Encrypt for `api.parking.pivotsoftwares.com`,
`admin.parking.pivotsoftwares.com` and `parking.pivotsoftwares.com`, with compression and HSTS. Parking Tracker adds
the three sites to the shared Caddyfile once, at provisioning, from `deploy/parking.Caddyfile`; the script validates the
file and restores the previous one when Caddy rejects it, and a deployment never edits it. HTTP/3 is off while UDP 443
stays closed. DNS: `A` (and `AAAA` when the server has IPv6) for the three names at the DNS provider of
`pivotsoftwares.com`; `parking.pivotsoftwares.com` serves a static page with the privacy notice and contact (needed by
the Google consent screen). The API host name is compiled into the APK, so it is chosen once. Caddy has no
built-in rate limiter, so rate limiting is done in ASP.NET Core (6.2). No CDN or Cloudflare proxy: it would terminate
TLS outside the owner's control and see users' coordinates.

### 7.4 CI/CD and deployment

A new workflow `.github/workflows/backend.yml`, separate from `dotnet.yml` (quality gate) and `android.yml`, follows
`github-actions-workflows`: actions pinned by SHA, least-privilege permissions per job, no event text interpolated
into scripts, no environment or `packages: write` for fork pull requests.

| Job | What it does | Permissions |
| --- | --- | --- |
| `build` | On pull requests (build only) and on `main` (build and push): four images, OCI labels, SBOM and provenance; tags `sha-<12>` and `1.<run_number>` | `contents: read`, `packages: write` only when pushing |
| `smoke` | Starts the images with a PostgreSQL container on the runner, runs the migrator, waits for `/health/ready`, checks anonymous `401` on protected endpoints and the Scalar rule | `contents: read`, `packages: read` |
| `deploy` | On `main` after `smoke`; environment `production` (holds the SSH key and `known_hosts`); `concurrency` without cancel; runs `ssh parking-deploy@<vps> deploy sha-<12>` | `contents: read` |

On the server, `~parking-deploy/.ssh/authorized_keys` restricts the key to the forced command `pt-deploy`, which
accepts only `deploy sha-<12 hex>` (with the options `force` for the job window and `drill` for the rollback proof),
`rollback` and `status`, and runs one validated root helper through a single
`sudoers` line; `parking-deploy` is not in the `docker` group (ADR-0028; RaidManager's `deploy` account is another).
The server pulls private images with a token limited to `read:packages`.

The deploy sequence: pull, roles (`roles.sql`), pre-deploy dump, migrate, grants (`grants.sql`), start, health gate,
jobs gate (a Hangfire server heartbeat of the release) and automatic rollback of the application when a gate fails.

```mermaid
sequenceDiagram
    autonumber
    participant GH as GitHub deploy job
    participant D as pt-deploy (VPS)
    participant R as GHCR
    participant DB as PostgreSQL
    participant H as api, jobs, admin
    GH->>D: deploy sha-abc123def456
    D->>R: pull the four images by tag, record digests
    D->>DB: pg_dump to the pre-deploy folder (keep the last 5)
    D->>DB: apply roles.sql, then run the migrator (migration bundle, owner role)
    D->>DB: apply grants.sql (per-table rights)
    alt migration fails
        D-->>GH: exit 1, old containers still running
    else migration succeeds
        D->>H: compose up with the new release
        D->>H: poll /health/ready through Caddy for up to 90 s
        D->>DB: wait for the jobs host's Hangfire heartbeat
        alt healthy
            D-->>GH: exit 0, append to releases.log
        else unhealthy
            D->>H: compose up with the previous release
            D-->>GH: exit 3, application rolled back, schema stays migrated
        end
    end
```

Rules: hosts never migrate at start-up (the one exception is the jobs host's `hangfire` schema, ADR-0035); migrations
follow expand and contract, so the previous release always runs on
the new schema; a schema rollback is a manual restore of the pre-deploy dump; `pt-deploy` refuses to deploy between
02:30 and 05:00 unless forced; API changes stay backward compatible with the app versions in use, because phones
update late. The release's `compose.yaml` and role SQL travel inside the migrator image (`/deploy`), so hand edits
on the server are overwritten; the root helper refuses anything but regular files in it and checks the Compose file
against an allow-list before running it (`deploy/server/pt_compose_check.py`: only the keys this project uses, a
non-root user, read-only, no capability, the project's own volume and networks, secrets from its own folder). The
programs, the timers and the Caddy block are installed only by `deploy/server/provision.sh`, never by a deployment.
The drill (`deploy sha-<12> drill`) polls a path that is never healthy, so the release must fall back to the one
before it. The runbook is [docs/operations/runbook.md](operations/runbook.md).

### 7.5 PostgreSQL operations and backups

| Layer | What | Where | Retention |
| --- | --- | --- | --- |
| Nightly, 02:00 | `pg_dump -Fc` of the application database and the roles | `/opt/apps/parking-tracker/backups` on the server | 7 days |
| Pre-deploy | `pg_dump -Fc` | `/opt/apps/parking-tracker/backups/pre-deploy` on the server | Last 5 |
| Whole server | OVH Automated Backup Standard, daily, already in place | OVH | As OVH keeps it |

There is no off-site copy (ADR-0028). The nightly dump restores one database without touching the other applications;
OVH's backup restores the whole server, dumps included. A monthly timer at 05:30, after the job window, restores the
latest dump into a throw-away container with a 256 MB limit, runs `restore-checks.sql` (every area has a current
dataset,
the newest `verifiedAt` is under 48 h) and the erasure SQL inside a transaction that is rolled back and pings a dead-man
switch. After S5A the dumps hold the
account profiles encrypted with `profile_key`, which the dumps do not contain; OVH's whole-server backup holds both, so
it is protected only as well as the server (ADR-0032). After a total loss of the
server and its backups, drivers sign in again, the owner re-enters the admin allow-list from the runbook, and the run
history starts again. A PostgreSQL major upgrade is a yearly dump and restore onto a new volume, rehearsed in the
restore test first.

### 7.6 Cost

| Item | Monthly (estimate, 2026-11-17 prices) |
| --- | --- |
| OVH VPS-1 | Nothing more: the server and its daily backup are already paid for the other applications |
| Domain name | Nothing more: subdomains of `pivotsoftwares.com` |
| Uptime monitoring | Free tier (limits not verified) |
| GitHub Actions and private GHCR images | Within the plan's free allowance (not verified); private packages count against Packages storage |
| Google sign-in | No charge |
| **Total** | **No added hosting cost**, plus 1 to 2 hours of the owner's time a month |

### 7.7 Single points of failure

| Failure | Effect on users | Detection | Recovery |
| --- | --- | --- | --- |
| VPS or datacentre down | Fallback to upstream if the mode allows it, else CAN'T VERIFY; new sign-ins and token refreshes fail | Uptime monitor | OVH restores the server from its daily backup (RTO about 4 h); without it, a rebuild from `deploy/` and the runbook, and drivers sign in again |
| PostgreSQL down or corrupt | Same as above | Monitor | Restart; restore the nightly or pre-deploy dump |
| A refresh job fails or upstream changes format | The area's data ages; after its maximum age, CAN'T VERIFY or fallback; the previous snapshot is kept | Admin alerts, `/health/data`, dead-man switch | Fix the parser, run again from the admin app |
| Google outage | New sign-ins fail; signed-in users keep working with the API's own tokens | User reports | Wait |
| Token signing key lost | At most 15 minutes of access tokens fail before phones refresh; refresh tokens are hashes in the database and do not depend on the key | Sign-in or refresh errors | Issue a new key |
| Subject hash key lost | Accounts cannot be matched and the erasure log no longer applies; this is the key that must not be lost | Sign-in creates new accounts | Restore the key from the paper copy |
| Admin Google account compromised | Admin actions possible until the ID is removed from the allow-list | Admin app audit stamps, Google alerts | Remove the ID, restart, review recent admin actions |
| GitHub or GHCR outage | No deployments; runtime unaffected | none needed | Wait |
| Domain lapses | API unreachable | Monitor | Auto-renew and registrar lock |
| Bad release | Errors | Smoke job, health gate | Automatic or manual rollback |

## 8. Decision index

The decider of every ADR below is Gihed Annabi. All have the status `Accepted` and the date 2026-11-17, except
ADR-0018, superseded by ADR-0026, and ADR-0026, dated 2026-11-18.

| ADR | Decision | Rationale |
| --- | --- | --- |
| [0009](adr/0009-add-a-parking-data-service-and-keep-the-decision-on-the-phone.md) | Add a parking data service on a VPS and keep the decision on the phone; supersedes ADR-0001, restating its surviving rules | Honesty and privacy: the parity-tested engine and the card stay on the phone |
| [0010](adr/0010-use-postgresql-with-postgis-through-pivot-persistence.md) | PostgreSQL with PostGIS through Pivot's PostgreSQL persistence package | D1; exact WFS box semantics for parity |
| [0011](adr/0011-store-upstream-data-as-versioned-snapshots-with-fail-closed-freshness.md) | Versioned snapshots per area, publication guard, fail-closed freshness | No FREE on stale, failed or empty data |
| [0012](adr/0012-drain-the-outbox-in-the-jobs-host-without-a-message-broker.md) | Outbox drained in the Jobs host only, no broker (deviation) | One service, no consumer, no double draining |
| [0013](adr/0013-run-refresh-jobs-with-hangfire-on-postgresql-outside-pivot-scheduling.md) | Hangfire on `Hangfire.PostgreSql`, outside Pivot's scheduling package (deviation) | Pivot's scheduling package is SQL Server-only |
| [0014](adr/0014-sign-in-with-google-directly-and-issue-api-tokens-without-keycloak.md) | Google sign-in directly, API-issued JWTs, no Keycloak (deviation from Pivot's authentication packages) | D2; background refresh without UI |
| [0015](adr/0015-require-sign-in-and-keep-the-drivers-data-on-the-phone.md) | Mandatory sign-in; the driver's data stays on the phone, nothing syncs | D3; data minimisation |
| [0016](adr/0016-expose-a-rest-api-versioned-by-url-segment-with-scalar-in-development.md) | REST, `/api/v1`, Swashbuckle OpenAPI, Scalar in Development only | One generator, framework controller base |
| [0017](adr/0017-build-a-public-admin-web-app-with-google-sign-in-and-an-allow-list.md) | Public admin app, Google sign-in, allow-list, hardening, dashboard behind the same policy | D4 |
| [0018](adr/0018-keep-the-drivers-data-in-an-encrypted-on-device-sqlite-database.md) | Encrypted on-device SQLite through Pivot's SQLite package; supersedes ADR-0008, restating its reading rules. Superseded by ADR-0026 | R5 with Pivot's contracts, behind a budget gate |
| [0019](adr/0019-model-aggregates-per-bounded-context-and-keep-the-decision-engine-pure.md) | Aggregates per bounded context; the engine stays value objects and pure services | R7 without touching parity |
| [0020](adr/0020-use-radzen-for-the-phone-screens-and-keep-leaflet-for-the-map.md) | Radzen for the phone screens, Leaflet kept for the map | R8; Radzen has no WMS-capable map |
| [0021](adr/0021-map-the-canonical-layout-to-two-bounded-contexts.md) | One Domain, two Application projects, two persistence projects; supersedes ADR-0006 | The APK carries no server handlers |
| [0028](adr/0028-host-on-the-shared-ovh-server-with-ovh-backups-only.md) (supersedes 0022) | The shared OVH VPS-1 as it is, Docker Compose, the shared Caddy, PostgreSQL in a container, a 1 GB budget, OVH backups and local dumps only | No new server or provider; most server data is rebuilt by the jobs |
| [0029](adr/0029-trust-forwarded-headers-only-with-a-proxy-key-from-the-shared-caddy.md) | Forwarded headers applied only with a proxy key the shared Caddy adds, compared in constant time | The shared Docker network holds other projects' containers; Caddy's IP is not ours to fix |
| [0023](adr/0023-deploy-from-github-actions-through-an-ssh-forced-command.md) | GitHub Actions, private GHCR images, SSH forced command, migration bundles, expand and contract | Feedback in CI with a single-purpose key |
| [0024](adr/0024-fall-back-to-upstream-services-when-the-api-cannot-answer.md) | Upstream fallback and honesty across the network boundary, remotely switchable | A single VPS must not reduce availability; Q1 |
| [0025](adr/0025-test-the-api-path-with-api-mode-parity-and-testcontainers.md) | API-mode parity and Testcontainers PostgreSQL, no in-memory providers | Proof that the server path changes no verdict |
| [0026](adr/0026-store-the-drivers-data-with-sqlite-net-pcl-on-the-phone.md) | Device database through sqlite-net-pcl, hand-written repositories per aggregate, `schema_version` steps; supersedes ADR-0018's storage technology, restating its other rules | EF Core missed the S3 budget (+40.09 MB, +827 ms); sqlite-net-pcl met it (+2.84 MB, +97 ms) |
| [0032](adr/0032-keep-the-drivers-profile-with-the-account-encrypted-on-the-server.md) (Accepted, 2026-11-27) | The places, the vehicle and the card follow the account: one profile per account, encrypted on the server, synchronised with revisions; supersedes in part ADR-0015 and ADR-0031 | The owner's multi-device requirement; a database-only leak exposes nothing readable |
| [0035](adr/0035-let-the-jobs-host-install-the-hangfire-schema-at-start-up.md) (Accepted, 2026-12-04) | The jobs host installs and upgrades the `hangfire` schema at start-up as `pt_jobs`, its owner; `roles.sql` creates the empty schema | Hangfire keeps its own upgrade path and `pt_jobs` needs no right on the database; the cost is a host that changes a schema at start-up, the one exception to ADR-0023 |
| [0036](adr/0036-restrict-the-egress-network-with-host-firewall-rules-on-its-own-bridge.md) (Accepted, 2026-12-04) | Host firewall rules on the `pt-egress` bridge only: HTTPS to public addresses and DNS; the host, other apps and private ranges dropped | Lateral movement from the jobs host on a shared server |
| [0037](adr/0037-read-the-published-data-in-process-for-the-shadow-comparison-and-gate-admin-by-allow-list.md) (Accepted, 2026-12-04) | The shadow comparison reads the published data in process as the read-only `pt_shadow`; S6 admin access by allow-list role with a per-request check (its shared audience is superseded by ADR-0038: an admin session starts only from the admin client) | A shadow host that needs no account and cannot change data; an admin gate before the admin app exists |
| [0040](adr/0040-answer-first-screens-with-a-tab-bar-over-one-kept-map.md) (Proposed, 2026-12-06) | Answer-first screens: a verdict banner, a bottom tab bar (Here, Car, Places, Account) over the one kept map, sheets instead of dialogs, one set of design tokens; supersedes ADR-0030's side menu | The owner's request for a more professional and easier UI; the answer read at a glance from a car |
| [0042](adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md) (Proposed, 2026-12-06) | The vehicle moves to its own encrypted `/me/vehicle` resource and is picked from a server catalogue built monthly from EEA and Open EV Data; supersedes ADR-0031 and the vehicle section of ADR-0032 | The owner's request for every make and model with its battery and plugs, and no vehicle on the phone |
| [0046](adr/0046-tell-the-users-car-from-other-vehicles-by-the-trip-origin-and-keep-detection-diagnostics-in-memory.md) (Proposed, 2026-12-12) | The vehicle is told by the trip origin against the saved car (a bus far from the car is not a departure); the mobility state is derived by a pure rule; detection diagnostics stay in memory, without positions; supersedes ADR-0033 in part | T9, R3, R8, R9, R13 |

## 9. Staged plan

Each stage is small and releasable on its own. Nothing from the back end reaches drivers before stage S9, and
API-served data reaches the public only in stage S10, after the licence question Q1 is answered.

| Stage | Content | Done when |
| --- | --- | --- |
| S0 | Done 2026-11-17: ADR-0009 to ADR-0025 accepted; upstream Pivot issues opened: AnnabiGihed/Pivot.Framework#5 (Hangfire storage and expression jobs), #6 (policy-based dashboard filter), #7 (persistence without messaging), #8 (SQL Server provider split), #9 (generic OIDC and user deletion) | Owner accepts the ADRs |
| S1 | Done 2026-11-17 in code, awaiting the emulator run and the release: `ResidentCard`, `SavedPlaces` and `ParkingSession` aggregates with the `ToParkingCard()` and `ToParkedCar()` bridges; the card dialog builds its card through `ResidentCard`; no storage change | Parity, domain and emulator tests green; APK released; the only visible change is that the card form refuses reversed dates and an unknown municipality |
| S2 | Radzen foundation in `ParkingTracker.Shared`, then one dialog per pull request (welcome, card, car, layers, status sheet). Progress: foundation (Radzen.Blazor 13.1.0, services, theme file, host page, bUnit interop), the welcome dialog, the card dialog, the car dialog (with the timer line), the layers popover and the status sheet (status block, chips, nearest spot, permission banner, search bar) are done in code, awaiting the emulator run; S2 is done | Each pull request: bUnit and emulator tests green, emulator selectors kept |
| S3 | Budget spike done 2026-11-18 (see below; EF Core over budget, ADR-0026 chooses sqlite-net-pcl), then device database on sqlite-net-pcl, field encryption, settings migration, Home and Work places; spike code removed. Progress: the device database is done in code, awaiting the CI build, the emulator run and the budget measurement of the real database: `ParkingTracker.Persistence.Device` (schema steps, unit of work, `FieldCipher`, repositories of the three aggregates), the repository ports in `ParkingTracker.Application`, `DeviceSettingsStore` (the card, car and timer now go through the repositories), the start-up gate with `SettingsToDatabaseMigration`, the backup rules and the tests; Home and Work places are done in code too (the shortcut chips, `IPlacesStore`, `DevicePlacesStore`). Done 2026-11-19: the real device database measured +3.08 MB and about +40 ms against `main` before it (see "S3 budget measurement" below), within the budget. The spike code never reached `main` | Upgrade leg green; the real device database measured within 8 MB and 300 ms |
| S4 | Provisioning on the shared OVH server (ADR-0028): DNS, the Caddy sites, PostgreSQL, nightly dumps and a restore test before any real data; back-end skeleton (AppHost, ServiceDefaults, ApiService with health, OpenAPI and Scalar, persistence with migrations, Dockerfiles, `backend.yml`, `pt-deploy`); runbook. Done 2026-11-19: DNS, the one-time setup of the runbook (protected `main`, the `production` environment, `provision.sh` on the server), the first deployment from `main` (`sha-6bb4a235d0d8`, `/health/ready` 200 through the shared Caddy; API 79 MiB, PostgreSQL 60 MiB), the second (`sha-4f72e2086b7b`), and the drill (run 44512786497: the health gate refused the release and the server fell back to `sha-6bb4a235d0d8`, exit code 3; the newer release was then rolled forward with `rollback`). The first two deploy jobs reported a failure after going live, from a `clean_up` bug fixed in the second release's helper. Moved to S6: the `Hangfire.PostgreSql` check on .NET 10, `/health/data` and the restore test's data queries; to S5: the anonymous `401` smoke check, and trusting forwarded headers only from the shared Caddy (the API trusts any sender on `web` until rate limiting uses the client address) | `/health/ready` green on the VPS through a deployment from `main`; a forced failed health check rolls back |
| S5 | Credential Manager spike; session exchange, refresh, sign-out, `/me`, erasure, rate limiting. Done 2026-11-26: the Credential Manager spike passed on 2026-11-19 (see "S5 Credential Manager spike" below); the session exchange, `/me` and rate limits (pull request 36), refresh with rotation, sign-out and erasure (pull request 37) and the app's session client with the debug-only account sheet (pull request 38) are on `main` and live, with the authentication tests green in CI. The owner signed in from a Debug build on the local API 34 emulator against the server: the account was created, `/me` was read, the session survived an app restart, the app refreshed silently after the 15-minute access token expired, and sign-out stayed signed out after a restart. The production Google project was set up on 2026-12-01 (published consent screen, the release-key Android client moved from the development project, its Web client used by release builds and added to the API audiences). The owner signed in from the release APK v1.0.149 on a physical phone on 2026-12-01, through the production project | Authentication tests green; the owner signs in from a debug build against the VPS |
| S5A | Done 2026-11-27 (`/me/profile` removed with ADR-0043 follow-up B; pull requests 45 to 50; the owner backed up `subject_hash_key` and `profile_key_current` on paper on 2026-12-01): account profile (ADR-0032): body retry in the app's authenticated handler; `AccountProfile` store, cipher, `profile_key` and erasure; `GET` and `PUT /me/profile` with the rate limit `profile`; the Account menu; device schema step 3 with the account binding and the wipes on sign-out and deletion; the phone's sync service and merge; then the new privacy notice, ADR-0032 accepted, deploy and release | A home set on one emulator appears after sign-in on a second one; concurrent edits keep the newest; sign-out and deletion leave nothing on the phone and, for deletion, on the server |
| S6 | Jobs host: region job, roadworks job and one pilot municipality (Bruxelles, chosen 2026-12-01, so the City document check moves here from S7); `RefreshRun`, snapshots, freshness, admin endpoints, alerts; a shadow job compares API answers with live upstream at sample points for two weeks. Progress: the step 0 spike passed on 2026-12-01 (Hangfire.Core 1.8.25 with Hangfire.PostgreSql 1.21.1 on .NET 10 and Npgsql 10.0.3: enqueue, a recurring job in Europe/Brussels, `DisableConcurrentExecution`, a transient-only retry filter and a `hangfire` schema owned by its own role; Newtonsoft.Json must be pinned to 13.0.4); the shared upstream parsers (ADR-0034) are in pull request 1 of S6; pull request 5 adds the dormant phone adapter `ParkingDataApiClient` (not registered, the data source mode stays Upstream) and the API-mode parity suite in `test/ParkingTracker.Api.E2E.Tests` (20 scenarios green); pull request 6 adds the jobs host (Hangfire with 2 workers, the outbox drain, abandoned runs, the seeded pilot areas, a heartbeat), its image and Compose service on `data` and `egress`, per-table grants after the migrator and the restore checks (ADR-0035); pull request 7a adds the egress firewall (ADR-0036) and one dead-man file per refresh job; pull request 7 adds the refresh pipeline with the region job, the roadworks job and the cleanup job, the publication transaction with the per-source guard, and the dead-man pings (it needs the egress firewall of pull request 7a merged and provisioned first); pull request 8a adds the municipality outlines (the `AreaOutlines` source of the region job, the `area_outlines` table, migration `AddAreaOutlines`) and the box-to-area check, so that a municipal box answer checks exactly the areas the box touches (5.5); pull request 8b adds the first municipal job, `refresh:bruxelles` (zones, spaces and address points read with a server-side `cql_filter` on the municipality attribute of each layer, no box, 5.6), makes the mailles a source of the region job (the mailles box endpoint now reads the region dataset), and adds the `deadman_refresh_bruxelles_url` secret; pull request 8c adds the City documents check, `check:city-documents` (the fingerprints of the 10 official documents, every 6 hours, 5.6), with its dead-man check left to pull request 10; pull request 9 adds the admin endpoints (areas, schedules, run now with a `requestId`, runs, datasets, source health, alerts) behind `AdminOnly`, `GET /health/data`, the dead-man files `deadman_check_city_documents_url` and `deadman_shadow_url`, the secret `admin_subjects`, and the shadow comparison (`shadow` service, ADR-0037). The two-week shadow clock starts when this pull request is deployed and the first row appears in `shadow.comparisons`. Pass rule: 14 days, at least 90 % of the pairs comparable, no Different, each Lag reviewed (query in the runbook) | API-mode parity green; no verdict difference on fresh data |
| S7 | The other 18 municipalities (the City document check moved to S6 with the Bruxelles pilot). Progress: the 18 areas are seeded with a daily refresh each, staggered every 5 minutes from 02:50 to 04:15, and they share one dead-man check, `Municipalities` | Every area fresh for 7 consecutive days |
| S8 | Admin web app: sign-in and allow-list, freshness board, runs, details, schedules, run now, rejected datasets, alerts, `/jobs`. Progress: one pull request adds the admin app. The API side (ADR-0038: the admin audience and the admin session flag, migration `AddAdminSessions`); the host `ParkingTracker.AdminWeb` (Blazor Server and Radzen; Google sign-in with the nonce of the API challenge, the raw `sub` checked against `admin_subjects` on every request, the API tokens kept server-side, the pages of 3.10 and a read-only `/jobs`); the deployment adds the fifth image `parking-tracker-admin`, the Compose service `admin` (160 MB, networks `web` and `data`, volume `admin-keys`), the Caddy site `admin.parking.pivotsoftwares.com` in place of its 503 answer, the database role `pt_admin_hangfire` (read-only on `hangfire`), the secrets `admin_oidc_client_id`, `admin_oidc_client_secret` and `admin_hangfire_connection` made by `provision.sh`, the runbook section "Admin web app" and the smoke checks of the admin host (anonymous `/` redirects to Google, `/jobs` is not served, the security headers, the read-only role) | Admin tests green; outside checks show only allow-listed access; the owner uses it for a week |
| S9 | Phone release with mandatory sign-in and the API adapter behind the data source mode (default `Upstream`); then `ApiWithUpstreamFallback` for the owner only. Progress: pull request 1 adds `GET /api/v1/client-config` with the settings `ClientConfig:*` (modes, minimum and latest app version, checked at start), the owner mode for the accounts on the admin allow-list through one shared check (ADR-0039, proposed) and the runbook section "Switch the data source mode"; pull request 2 is the phone release: mandatory sign-in, the data source mode with the fallback of 5.9, the update screen and the emulator scenarios (in review) | Emulator scenarios green; one week of owner use without a wrong answer |
| S10 | `ApiWithUpstreamFallback` for everyone. **Blocked by Q1** | Q1 answered yes; mode switched through `client-config` |
| S11 | Bundle endpoint, reference data served with versions, decision on retiring the upstream fallback (new ADR) | ADR accepted |
| S12 | Vehicle catalogue and the account vehicle ([ADR-0042](adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md), proposed), in seven pull requests: design, domain, job, catalogue API, account vehicle API, phone, cleanup (5.10). The server pull requests deploy before the phone release | Every pull request merged; the cleanup only after the release and the raised `minimumAppVersion` |

**S3 budget spike (done 2026-11-18).** The `budget-spike.yml` workflow (manual run: Actions, S3 budget spike, or
`gh workflow run budget-spike.yml --ref <branch>`) builds the Release APK three times, with `-p:IncludeDeviceDatabase=`
empty (plain), `efcore` (`true` is an alias) and `sqlitenet`, installs the three on the API 34 emulator, starts each
cold six times with `am start -W -S` (plain, efcore, sqlitenet, then again in the same order; the first start of each
run discarded, median `TotalTime`, second round reported) and writes the size and start-up differences of both
variants against plain, compared with the 8 MB and 300 ms budget of ADR-0018, to the job summary and the
`budget-spike` artifact. The `efcore` variant adds Pivot's EF Core persistence package and
`Microsoft.EntityFrameworkCore.Sqlite` (Pivot 2.1.0 has no SQLite package, so the SQL Server provider it brings is part
of the measurement, AnnabiGihed/Pivot.Framework#8); the `sqlitenet` variant adds `sqlite-net-pcl` 1.11.285 only (it
brings SQLitePCLRaw 3.0.3 and the native SQLite library). Each opens, creates and reads one temporary table at
start-up (`Features/Shared/DeviceDatabaseSpike/`). Without the switch the app is unchanged.

| Variant | Release APK | Difference | Cold start (median) | Difference | Budget (8 MB, 300 ms) |
| --- | --- | --- | --- | --- | --- |
| Plain | 68.88 MB | - | 2003 ms | - | - |
| `efcore` | 108.97 MB | +40.09 MB | 2830 ms | +827 ms | exceeded |
| `sqlitenet` | 71.73 MB | +2.84 MB | 2100 ms | +97 ms | met |

EF Core exceeded the budget, so [ADR-0026](adr/0026-store-the-drivers-data-with-sqlite-net-pcl-on-the-phone.md) moves
the device database to sqlite-net-pcl. The spike code, the `IncludeDeviceDatabase` switch, the EF Core package versions
and the workflow never reached `main`.

**S3 budget measurement (done 2026-11-19).** The real device database (sqlite-net-pcl with the schema steps, the
encryption, the settings migration and the Home and Work places) against `main` before it. The base is `c19edef`, the
first parent of the device database merge (`android.yml` run 44288295895). The head is `5c1d63c`, `main` with the
Home and Work places (run 44471822378). Both are the release-key Release APKs of those runs. The measurement ran on a
developer PC, as every run of the app now does
([ADR-0027](adr/0027-run-the-app-on-a-developer-pc-not-in-ci.md)), with the budget check of
`test/ParkingTracker.E2E.Tests/budget-check.mjs` on a local API 34 Google APIs emulator (`pixel_6`, Windows Hypervisor
Platform, software rendering). It follows the spike method, with one change: both builds share the app id, so each run
uninstalls the app, installs its APK and discards the first start, which creates the database.

| Build | Release APK | Difference | Cold start (median of 30 starts) | Difference | Budget (8 MB, 300 ms) |
| --- | --- | --- | --- | --- | --- |
| Base `c19edef` | 68.88 MB | - | 1959 ms | - | - |
| Head `5c1d63c` | 71.96 MB | +3.08 MB | 2001 ms | +42 ms | met |

The size matches the spike: the base is the spike's plain build to the hundredth of a megabyte, and the real database
adds 0.24 MB to the spike's +2.84 MB. Cold start on the PC was noisy. Three budget runs gave six rounds, and the
difference per round, head minus base, was +1683, -53, -964, -478, +258 and -1 ms. That spread is several times the
300 ms budget, so a single round cannot settle the budget on this PC. The verdict rests on the second rounds the method
reports (-53, -478, -1 ms) and on the pooled medians of all 30 starts per build (+42 ms, or -32 ms without the first
run, which started right after the emulator booted). Both are inside 300 ms and agree with the spike's +97 ms. One
limit remains: the base always runs before the head in a round, so drift within a round favours the head. The local
times are not comparable with the spike's CI times (2003 ms plain), only with each other.

**S5 Credential Manager spike (done 2026-11-19).** The spike added `Xamarin.AndroidX.Credentials` 1.6.0.1,
`Xamarin.AndroidX.Credentials.PlayServicesAuth` 1.6.0.2 and `Xamarin.GoogleAndroid.Libraries.Identity.GoogleId`
1.1.0.13 to the app. They raise no NU1608 conflict with the existing AndroidX pins. A logcat probe, started by an
`am start` extra, called `ICredentialManager.GetCredentialAsync` with `GetGoogleIdOption` (the server client ID is the
development Web client, with a random nonce). It ran from the trimmed Release APK signed with the debug key, on the
local API 34 Google APIs emulator ([ADR-0027](adr/0027-run-the-app-on-a-developer-pc-not-in-ci.md)).

| Check | Result |
| --- | --- |
| ID token returned | yes, RS256 with a `kid` |
| `iss` | `https://accounts.google.com` |
| `aud` | the Web client ID |
| `azp` | the Android client ID |
| `nonce` | equal to the one sent |
| Lifetime | 1 h |
| No Google account on the device | `NoCredentialException` |
| Back pressed on the account chooser | `GetCredentialCancellationException` |
| `ClearCredentialStateAsync` | succeeds |
| Release APK size | +1.01 MB against `main` built the same way (75.47 MB to 76.48 MB, debug-signed) |
| Cold start (median of 6 starts, two rounds) | base 1472 ms and 1557 ms, spike 1523 ms and 1520 ms: +50 ms and -37 ms, within the run-to-run noise |

The token was decoded on the PC and deleted. The spike code never reached `main`; the real adapter is written in the
app session client step. A6 holds, and the fallback in 10.1 is not needed. The owner's sign-in from a Debug build on
the emulator at the end of S5 (2026-11-26) confirmed the real adapter, and the owner's sign-in from the release APK
v1.0.149 on a physical phone (2026-12-01) confirmed it on a real device.

Rollback: back-end stages roll back by redeploying the previous image tag (migrations are additive); the phone goes
back to upstream data through `client-config` without a release. Stage S9 cannot be rolled back on phones (the
sign-in requirement ships in the APK); a fix is a new release.

## 10. Risks and open questions

### 10.1 Risks

| Risk | Likelihood and impact | Mitigation |
| --- | --- | --- |
| A day-old dataset gives a wrong answer after an intra-day upstream change | low, high | Shadow comparison in S6; roadworks hourly; the fallback remains |
| Upstream returns partial or empty data that passes the guard | low, high | Row-count guard per source plus shape checks; admin review of rejected datasets; thresholds tuned in S6 |
| The account profile (S5A) leaks or is lost | low, high | Encrypted with `profile_key` bound to the account and revision, so a database-only leak exposes nothing readable; the key's paper copy; independent review of the store, the endpoints and the phone's sync; the privacy notice states that a whole-server compromise exposes it (ADR-0032) |
| The exchange endpoint or token handling has a flaw | medium, high | Small surface, tests for every refusal path, independent review of the authentication change, key rotation procedure |
| A compromised admin Google account | low, high | Allow-list of `sub` values, re-checked per request; 2-step verification required by the owner's rule; the admin app cannot edit the allow-list |
| Credential Manager bindings do not work in MAUI (A6) | low (spike and owner sign-in passed), high | The S5 spike (2026-11-19) and the owner's sign-in from a Debug build (2026-11-26) passed on the emulator, and the owner's sign-in from the release APK on a physical phone (2026-12-01) passed too. Fallback if it ever fails: the system browser with Google's authorization code flow and PKCE through an App Link redirect on `<domain>`, handled by a new ADR |
| Mandatory sign-in loses users or blocks phones without Google Play services | medium, medium | Owner decision D3; the app already needs Play services for location (ADR-0002) |
| VPS outage or full disk | medium, medium | Upstream fallback, uptime monitor, disk alert, cleanup job |
| APK size or start-up regression from the device database and Radzen | low, medium | S3 spike measured EF Core at +40.09 MB and +827 ms, so ADR-0026 uses sqlite-net-pcl (+2.84 MB, +97 ms); the real device database measured +3.08 MB and about +40 ms (S3 budget measurement), within the budget |
| Hand-written device mapping, unit of work or schema steps lose or corrupt data | low, high | Round-trip, rollback and schema-step tests on a real SQLite file; released steps never edited; upgrade test on a developer PC before such a merge (ADR-0027) |
| Pivot deviations drift (Hangfire, outbox drain, authentication) | medium, low | Each deviation has an ADR and an upstream issue; retire when Pivot ships the fix |
| `Hangfire.PostgreSql` is a community package | low, medium | Pinned version; jobs survive a storage reset because schedules come from `CoverageArea` |
| A stale neighbouring area blocks answers near a border | medium, low | Decided by default (conservative); per-area freshness on the admin board |
| API-mode failure texts differ from upstream texts | certain, low | Parity compares verdicts and non-failure texts |
| Upstream licences forbid redistribution | unknown, high | Q1; public release of API-served data is blocked until it is answered |

### 10.2 Decided by default (the owner may change any of them)

| Topic | Default |
| --- | --- |
| API reference page | Scalar mapped in Development only; no exposure in Production (an ADR would be needed to change this) |
| Container images | Private GHCR images; the VPS pulls with a `read:packages` token |
| Freshness threshold | 36 h for daily sources (3 h for roadworks, 7 h for City documents, 7 days for map-only layers) |
| Refresh frequency | Roadworks hourly; municipality zones and the other municipality layers daily |
| Publication guard | Reject zero rows and drops of more than 20 % against the published count, per source configurable |
| Border boxes | A stale neighbouring municipality whose outline the box touches (grown by 50 m) gives CAN'T VERIFY |
| Offline answers | Answers from data cached on the phone are out of scope |
| Admin alerts | Shown in the admin app first; e-mail later, with its own decision on an SMTP provider |
| Deploy approval | Automatic deployment after the smoke job; a required reviewer can be added to the `production` environment |

### 10.3 Open questions for the owner

1. **Q1 (blocks stage S10).** Do the parking.brussels, Brussels Mobility and UrbIS licences allow redistributing their
   data through our API, with attribution? Until the answer is yes, API-served data is used only by the owner, and
   public users stay on direct upstream calls.
1. **Q2.** The domain name and registrar. The API host name is compiled into the APK, so it is chosen once.
1. **Q3 (answered 2026-12-01).** The owner, through the dead-man service already used for the dumps and the restore
   test (e-mail and push), with one check each for the region, Bruxelles, City document, roadworks and shadow jobs
   (wired in S6 pull request 9: the secret files `deadman_refresh_region_url`, `deadman_refresh_roadworks_url`,
   `deadman_refresh_bruxelles_url`, `deadman_check_city_documents_url` and `deadman_shadow_url`, each empty until the
   owner creates the check and fills the file). S7 adds one shared check, `refresh-municipalities`
   (`deadman_refresh_municipalities_url`), for all the municipalities: it is pinged by the run that completes the
   set of succeeded daily runs of the day, so the 18 new areas need no check of their own;
   `/admin/alerts` stays the in-app view for S8.

### 10.4 Validation performed

- Read the two proposals of 2026-11-17 and applied the owner decisions D1 to D7 over them.
- Read the skills `architecture-proposal` (with its Pivot reference), `docs-adr`, `docs-as-code`,
  `docs-diagrams-as-code` and `docs-root-files`, the existing [architecture.md](architecture.md), ADR-0001, ADR-0006,
  ADR-0008, the ADR index, the solution file and the project list.
- The Pivot.Framework findings (scheduling, authentication, persistence, messaging) come from the source reading
  recorded in the proposals at commit `c6c6bf0`; they were not re-read for this page.
- Not verified: every item of 1.4. No code, scaffold, infrastructure file or workflow was written.

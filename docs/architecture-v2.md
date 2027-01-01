# Parking Tracker architecture v2: parking data service, sign-in, admin app and local database

Status: Accepted (2026-11-17). Nothing on this page is built yet. Each decision is recorded in an Accepted ADR
([ADR-0009](adr/0009-add-a-parking-data-service-and-keep-the-decision-on-the-phone.md) to
[ADR-0025](adr/0025-test-the-api-path-with-api-mode-parity-and-testcontainers.md)). The
implemented design of the Android app is described in [architecture.md](architecture.md); this page describes what
changes on top of it. The two pages are kept apart because one describes a built system and the other a proposal;
they are merged when stage S10 of section 9 ships.

Status of the phone (2026-12, ADR-0043 follow-up A, accepted): the phone keeps no database and no driver data. Sections
3.8, 3.11 and 5.8 describe the on-device database and its profile sync as they were; they are retired and kept as
history. The card, places, parking session, preferences and vehicle live on the server, and the phone always reads the
API: the upstream fallback and the `dataSourceMode` switch are gone from the app and the server.

The framework selected for this design was Pivot.Framework 2.1.0. The current solution targets .NET 11 and uses
Pivot.Framework 3.2.0. See the [current build requirements](../README.md#build-test-and-docs).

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
| D6 | Hangfire with `Hangfire.PostgreSql`, first directly and since Pivot 3.0.0 through Pivot's scheduling package | ADR-0013, then ADR-0049 |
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
| Freshness | Each dataset verified against its source within its maximum age: 36 h for daily sources, 3 h for roadworks, 45 days for the City documents (ADR-0052) | 3.3, 5.3 |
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
unit of work was a small hand-written one over sqlite-net (3.11, retired), not Pivot's.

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

One exception exists since ADR-0058: the server decides for the second person of a shared car, because only the server
may read the owner's card (5.17).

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

### 3.6 Refresh jobs: Hangfire on PostgreSQL, through Pivot's scheduling package

**Decision:** Hangfire 1.8 with `Hangfire.PostgreSql` storage (schema `hangfire` in the parking database), registered
with `AddPivotHangfire` of `Pivot.Framework.Infrastructure.Scheduling`, and one Hangfire server in the Jobs host with
two workers. Recurring jobs are registered with `IRecurringJobManager.AddOrUpdate<TJob>` and expression-based method
calls, in the `Europe/Brussels` time zone. Each attempt is a `RefreshRun` aggregate (5.1, 5.6).

**Options:** A Hangfire with `Hangfire.PostgreSql`; B Pivot's older `AddHangfireWithDashboard` and
`IRecurringJobService`; C Quartz.NET; D a `BackgroundService` with a cron parser and an own run table.

**Why A:** B runs on SQL Server only and ignores the time zone, so it cannot meet D1 and D2. A keeps Hangfire, the house
scheduler, with persistent queues, retries, `DisableConcurrentExecution`, a dashboard and time-zone-aware cron. C has no
dashboard and no per-job retry policy. D re-implements a scheduler, retries and locking.

**Through Pivot since 3.0.0:** A was first configured outside Pivot's package (ADR-0013). Pivot 3.0.0 added the choice
of the storage, so both hosts now register it through the package (ADR-0049). Still ours: the recurring job catalogue
and its synchroniser, and the server options. Since Pivot 3.1.0 the package also maps the read-only dashboard behind the
policy `AdminOnly` and removes the obsolete recurring jobs (ADR-0050).

**Accepted negatives:** a community storage package; jobs take only primitive arguments; Quartz stays in the
dependency graph through Pivot's messaging package, and `Hangfire.SqlServer` through its scheduling package.

The jobs host installs and upgrades the `hangfire` schema at start-up as `pt_jobs`, its owner; `roles.sql` creates the
empty schema ([ADR-0035](adr/0035-let-the-jobs-host-install-the-hangfire-schema-at-start-up.md)).

ADR: [0013](adr/0013-run-refresh-jobs-with-hangfire-on-postgresql-outside-pivot-scheduling.md),
[0035](adr/0035-let-the-jobs-host-install-the-hangfire-schema-at-start-up.md),
[0049](adr/0049-use-pivots-packages-for-hangfire-hosting-and-the-phones-google-sign-in.md).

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

**Deviation from Pivot:** Pivot's older authentication packages are Keycloak-only (`KeycloakOptions` builds every URL as
`{BaseUrl}/realms/{Realm}/...`, roles come from `realm_access`). Not used: `Pivot.Framework.Authentication.AspNetCore`
(`AddKeycloakAuthentication`, role policies, Redis token caching and revocation), `Authentication.Blazor`
(`AddKeycloakBlazor`), `Authentication.Maui` (`AddKeycloakMaui`, `AddKeycloakHandler`), `Authentication.Hangfire`
(`AddHangfireKeycloakBrowserAuth`), `Authentication.API` (BFF) and `IIdentityProviderAdminService`. Still used: Pivot's
current-user contract, implemented from our own claims, so audit stamps carry the account ID and never an e-mail.
Since Pivot 3.0.0 the phone asks for the Google ID token through `Pivot.Framework.Authentication.Google.Android`
(ADR-0049). Since Pivot 3.1.0 the admin app signs in through `Pivot.Framework.Authentication.Google`, with our own events
and nonce rule (ADR-0050). Since Pivot 3.2.0 the API creates the nonce and verifies the Google token through the same
package, over our table `sign_in_challenges` (ADR-0051). The accounts, the admin rule and the API tokens stay ours.

**Accepted negatives:** we own a token signing key, its rotation and a refresh-token store; the exchange endpoint is
security-critical code that we test; the deviation is permanent unless Pivot gains a generic OIDC option.

ADR: [0014](adr/0014-sign-in-with-google-directly-and-issue-api-tokens-without-keycloak.md),
[0049](adr/0049-use-pivots-packages-for-hangfire-hosting-and-the-phones-google-sign-in.md),
[0050](adr/0050-use-pivots-hosting-extensions-and-google-sign-in-for-the-admin-app.md),
[0051](adr/0051-use-pivots-google-exchange-for-the-id-token-and-the-challenge.md).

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

**Changed by ADR-0043 (accepted 2026-12, built in T7):** the card, places, parking session, preferences and vehicle live
on the server as account resources, and the phone holds none of them (5.11). The phone keeps only the session tokens in
the Android keystore, the alarms it scheduled and a few device preferences (language, alerts switch, welcome mark,
permission snooze). While a home screen widget is placed (ADR-0057), Android also keeps the text that the widget
shows: the street without house number and the status. Follow-up A removed the on-device database and the profile
sync; a phone with an earlier release deletes what is left on its first start (5.8).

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
(`MapPivotHangfireDashboard`), and its database role `pt_admin_hangfire` can only read the `hangfire` schema. Hardening:
rate limiting, security headers, short cookies (6.2).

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

### 3.11 On-device database (retired)

**Decision (ADR-0043, follow-up A):** the phone has no database. `ParkingTracker.Persistence.Device`, its test projects,
`sqlite-net-pcl`, the field encryption, the schema steps, the key in `SecureStorage`, the profile sync and the
migrations of the earlier releases are removed. The account resources (5.11) replace them, and the Release APK carries
no SQLite library: the `android.yml` workflow runs `tools/ci/apk-sqlite-guard.sh` and fails when it finds one.

**History:** ADR-0018 chose EF Core with field encryption behind a budget gate; the S3 spike measured it at +40.09 MB
and +827 ms, and ADR-0026 chose sqlite-net-pcl (+2.84 MB, +97 ms). Both are superseded by ADR-0043.

ADRs: [0043](adr/0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md), superseding
[0026](adr/0026-store-the-drivers-data-with-sqlite-net-pcl-on-the-phone.md) and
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
model's `Close`), so view models stay free of Radzen; the sheets of the app (spot details, layers, timer, timer offer,
appearance, navigation app) go through `DialogService` as bottom sheets, and `DialogShell` is gone. A sheet that must
not be dismissed is opened with `Dismissible="false"`: no title bar, close button, mask click, escape key or back
button. Layers: the layers sheet and the Radzen mask 1500 and dialog 1501 (`radzen-theme.css`), Radzen's popups 2000,
the toast 2100, the map 0. The back button closes the newest open screen: `IBackNavigation` is a singleton stack that
the pushed views and the bridge register in; `MainPage.OnBackButtonPressed` dispatches `TryGoBack` into Blazor through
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
- The status bar follows the appearance through the `IStatusBarStyle` port; the parking alert's actions go through
  `LaunchRequestRouter`: "Start timer" opens the Car tab, "Choose space" the choice of the space on the Here tab.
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

### 3.15 Honesty across the network boundary

**Decision:** any non-success outcome of an API call is a failed source for the decider, never FREE and never an
earlier answer: timeout (12 s), connection or TLS failure, `401` that a refresh does not fix, `429`, `5xx`, `503`
stale, an unparseable body, or a `verifiedAt` older than the maximum age by the phone's clock. Since ADR-0043 the phone
always reads the API. The upstream fallback and the data source mode that switched it are removed from the app; the
server still answers `dataSourceMode: "Api"` in `GET /api/v1/client-config` for old apps and ignores a removed value in
its configuration (it logs a warning and answers `Api`).

**Options that were weighed (ADR-0024):** A a remote-switchable mode with an upstream fallback; B API only.

**Why B now:** the licence question (Q1) is answered, every account has read the API since the shadow pass, and two data
paths cost code and tests for a switch nobody uses.

**Accepted negatives:** a VPS outage gives CAN'T VERIFY for everyone; the phone tells "Server unavailable" (the API
answered with a failure) apart from "No connection". The maille options of the card form still come from the upstream
service, because the API endpoint needs the municipality that the port does not carry yet.

ADRs: [0024](adr/0024-fall-back-to-upstream-services-when-the-api-cannot-answer.md) (retired by
[0043](adr/0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md)).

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
    pt -->|document check monthly<br/>HTTPS| bxl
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
    end

    subgraph vps[Shared OVH VPS-1, Docker Compose project parking-tracker]
        caddy[Shared Caddy<br/>TLS, reverse proxy<br/>api, admin and apex host names]
        api[ParkingTracker.ApiService<br/>ASP.NET Core + Pivot Containers.API<br/>REST v1, token exchange, outbox writes,<br/>decision engine for a shared car]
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
    app -->|gets ID token<br/>Credential Manager| google
    app -->|token exchange, data queries<br/>HTTPS JSON, bearer JWT| caddy
    app -->|maille options of the card form,<br/>City documents on an admin phone<br/>HTTPS| upstream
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
    class app,caddy,api,jobs,web,mig,db internal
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
      Hosting/ParkingTracker.App                  MAUI host (adds sign-in)
      Hosting/ParkingTracker.AdminWeb             new  Blazor Server + Radzen, Hangfire dashboard, Dockerfile
  Core/
    ParkingTracker.Domain                         shared: decision engine (unchanged) and the aggregates of both contexts
    ParkingTracker.Application                    phone use cases (existing) and the card, places, session commands
    ParkingTracker.Backend.Application            S5   sessions (S5), refresh pipeline, data queries, admin commands (later)
    ParkingTracker.Contracts                      S5   v1 transport records, no dependencies
  Infrastructure/
    ParkingTracker.Infrastructure                 upstream clients and parsers (jobs, shadow compare),
                                                  the phone's API client, embedded reference data
    ParkingTracker.Persistence.EntityFrameworkCore  S4   ParkingDataDbContext, PostgreSQL + PostGIS, migrations,
                                                  migration bundle Dockerfile
test/                                             mirrors src/, one test project per source project, plus:
  ParkingTracker.E2E.Tests                        emulator and upgrade tests (existing), API-mode scenario added
  ParkingTracker.Api.E2E.Tests                    S4   API (jobs and admin later) against Testcontainers PostgreSQL
  fixtures/                                       parity fixtures (existing) and recorded WFS pages for the jobs
```

No `ParkingTracker.IntegrationEvents` project: nothing leaves the service as a message (3.5). The migrator is not a
project: its image is built from `ParkingTracker.Persistence.EntityFrameworkCore` with
`dotnet ef migrations bundle --self-contained`.

### 4.5 Package references

All `Pivot.Framework.*` packages stay pinned together at 3.2.0 in `Directory.Packages.props`.

| Project | Pivot packages | Other notable packages |
| --- | --- | --- |
| Domain | `Domain` | none |
| Application (phone) | `Domain`, `Application`, `Tools.DependencyInjection` | FluentValidation |
| Backend.Application | `Domain`, `Application`, `Infrastructure.Abstraction` | FluentValidation |
| Contracts | none | none |
| Infrastructure | `Application` (as today) | `Microsoft.Extensions.Http` |
| Persistence.EntityFrameworkCore | `Infrastructure.Persistence.PostgreSQL` (brings `.EntityFrameworkCore`) | `Npgsql.EntityFrameworkCore.PostgreSQL.NetTopologySuite` |
| ApiService | `Containers.API`, `Authentication.Google`, `Infrastructure.Messaging.EntityFrameworkCore`, `Tools.DependencyInjection` | `Microsoft.AspNetCore.Authentication.JwtBearer`, `Scalar.AspNetCore` |
| RefreshJobs | `Infrastructure.Messaging.EntityFrameworkCore`, `Infrastructure.Scheduling` | `Hangfire.Core`, `Hangfire.NetCore`, `Hangfire.PostgreSql` (through `Infrastructure.Scheduling`) |
| ServiceDefaults | `Containers.AspNetCore` (the proxy trust of the API and the admin app) | OpenTelemetry, `Microsoft.Extensions.Http.Resilience` |
| AdminWeb | `Domain`, `Containers.AspNetCore`, `Authentication.Google`, `Infrastructure.Scheduling` (dashboard only, no server) | `Microsoft.AspNetCore.Authentication.OpenIdConnect`, `Radzen.Blazor`, `Npgsql` |
| App (MAUI) | as today, and `Authentication.Google.Android` | `Radzen.Blazor` |

Deliberately not referenced: every `Pivot.Framework.Authentication.*` package except `Authentication.Google.Android` and
`Authentication.Google` (3.7). `Pivot.Framework.Containers.API` 3.2.0 still brings `Authentication.AspNetCore`, `Authentication.Caching`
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
| `UserAccount` (`AggregateRoot<UserAccountId>`) | `SubjectHash`, created on (day), last seen on (day), child entities `DeviceSession` (family ID, refresh token hash, created, last used day, absolute expiry, revoked) | One account per subject hash; at most 5 active sessions (the oldest is revoked); a refresh token is used once, apart from a repeat after a lost answer (ADR-0059), and any other reuse of a rotated token revokes its whole family; last seen is rounded to the day; erasure deletes the account and its sessions (hard delete, no soft delete) | none dispatched (sign-in, refresh and erasure finish in their command) |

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
| `Vehicle` (`LightweightAggregateRoot<VehicleId>`, one per device, ADR-0031) | make code (a code of the published vehicle makes, 5.10, or "other"), model, model year, `FuelType`, `EuroNorm`, `ChargingConnector` set, battery kWh, range km, optional `LicencePlate` (encrypted, apart from the card's plate) | Make not empty (the server checks it against the published vehicle makes, 5.10); model at most 60 characters; year from 1950 to the current year plus one (the caller passes the year); plugs, battery (1 to 250 kWh) and range (10 to 1,000 km) only for an electric car or a plug-in hybrid; `Create`, `Update`, `Restore`; `ToDetails()` returns the `VehicleDetails` record | new |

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
| `VehicleMakes` | constant | Only the stable code `other` of the make that is not listed; the curated makes are reference data (5.10), not a list in the code |
| `VehicleMakeEntry` | value object | A published make: stable lower-case code, brand name and aliases; a code is never renamed or removed |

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
| City of Brussels sector documents (fingerprints) | API, `bruxelles` area | monthly | 45 days (ADR-0052) | `OfficialListStatus.Unverified`; City answers stop |
| City street lists, tolerance lists, municipalities, vehicle makes (ADR-0043, step 2; R13) | API, region: the sources `Municipalities`, `CitySectors`, `ToleranceSectors`, `VehicleMakes` and `LowEmissionZoneRules` (T17), seeded from files of the persistence project at the jobs host's start and published again by a later seed, an admin or, for `CitySectors`, the monthly job `refresh:city-sectors` | on change; the City sectors monthly (ADR-0052) | none: the policy lists 3650 days so the sources never go stale; the answer carries `asOf` | `GET /reference-data` is `503` only when the municipalities or a sector list was never published; the vehicle makes are then an empty list and the low-emission zone rules null |
| Paid-now evaluation, holidays, Brussels time | Phone, computed | at every check | n/a | n/a |
| Map tiles (OpenStreetMap), zone WMS image | Phone, live (tile policies forbid proxying without agreement) | live | n/a | map without background |
| Address search (Nominatim) | Phone, live, only the typed text | live | n/a | "search unavailable" |
| Address suggestions while typing (Photon, ADR-0041) | Phone, live, only the typed text, from 3 characters after 300 ms | live | n/a | nothing shown; the search still works |
| Position, GPS accuracy, connectivity | Phone | live | ±25 m, 15 s (unchanged) | CAN'T VERIFY (unchanged) |
| Card, places, vehicle, parked car, timer | API, encrypted per account (ADR-0043); the phone holds a copy in memory | user edits, read again when the app opens | n/a | The app says that it could not load or save them |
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
    USER_ACCOUNTS ||--o| CAR_SHARES : "owns a shared car"
    USER_ACCOUNTS |o--o| CAR_SHARES : "is the second person of"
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
    CAR_SHARES {
        uuid owner_account_id PK "UserAccountId, cascade"
        uuid member_account_id UK "UserAccountId, null until joined, cascade"
        text code_hash UK "ShareCodeHash (VO), null without an open code"
        timestamptz code_expires_at "15 minutes after the code was made"
        bigint revision_base "random, set with the second person"
        date joined_on "day precision"
    }
    SIGN_IN_CHALLENGES {
        text Nonce PK "SHA-256 of the nonce, single use"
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

`DEVICE_SESSIONS` holds one row per issued refresh token. A token whose row has `RotatedOn` set has been used.
Presenting it again is a repeat after a lost answer or a reuse that revokes the family (6.1, ADR-0059). A future
clean-up of this table must delete whole families only: without the newer rows, an old token would look like the last
one. `SIGN_IN_CHALLENGES` holds the nonces of 6.1 as
hashes (ADR-0051): a nonce is consumed atomically with one `DELETE` after the Google token is verified, and expired rows
are purged when a challenge is created. The hashes are in the database, not in memory, so a restart during a sign-in
does not lose them.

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
`reference_city_sectors`, `reference_tolerance_sectors`, migration `AddReferenceData`, ADR-0043, and
`reference_vehicle_makes`, migration `AddVehicleMakesReference`, R13, and `reference_lez_rules`, migration
`AddLowEmissionZoneRules`, T17) are read by `pt_api`, and
`pt_jobs` may `INSERT` into them and also `SELECT` from `reference_city_sectors` and
`reference_tolerance_sectors`, because the City documents check reads its list of documents there.
Each row table has a deferrable snapshot key like the others; the
nested lists (documents, streets, tolerance agreements, prefixes) are `jsonb` columns of their row. `pt_jobs` owns the
empty `hangfire` schema, has `CONNECTION
LIMIT 10`, and no `CREATE` right on the database or
on `public`.

The table `city_document_uploads` (migration `AddCityDocumentUploads`, ADR-0053) holds the delivery of the admin's
phone: `Url` (key), `Content` (`bytea`), `ETag`, `LastModified`, `Sha256` and `ReceivedAtUtc`. A row is usable for 24
hours. `pt_api` may `SELECT`, `INSERT` and `UPDATE`; `pt_jobs` may `SELECT` and `DELETE`.

### 5.5 API contract outline (v1)

Base `https://api.<domain>/api/v1`. JSON, camelCase. Bounding boxes in EPSG:4326 as `minLon,minLat,maxLon,maxLat`,
validated to lie inside the Brussels box with a maximum size; geometries returned in EPSG:3857 as upstream sent them.
Errors are ProblemDetails from `ApiController`. Data responses carry `ETag` (hash of the snapshot IDs served) and
`Cache-Control: private, max-age=300`; `If-None-Match` gives `304`. Brotli and gzip on. The OpenAPI document
(`/swagger/v1/swagger.json`) is the contract; a committed snapshot `openapi.v1.json` is compared in a test.

| Method and route | Who | Answer |
| --- | --- | --- |
| `GET /me/preferences` (T8, ADR-0044) | signed-in driver, rate limit `profile` | body `{"language": ...}` with `en`, `fr`, `nl` or `null`; `null` when the account never chose one; `401` when the token names an account that no longer exists. From T7 the body also holds `appearance` (`FollowPhone`, `Light`, `Dark`), `navigationApp` (`Waze`, `GoogleMaps`) and `mapLayers` (five booleans), each `null` until chosen. From T11 it also holds the consent to show the exact space (5.16). |
| `PUT /me/preferences` (T8, ADR-0044) | signed-in driver, rate limit `profile` | body `{"language": "fr"}`; `204`; any other language is `400` with the problem type `Account.Language.Unsupported`; the last write wins (one field, no revision); erased with the account. From T7 the write is field by field: a field that is sent replaces the stored one and a field that is `null` stays; a body without any field is still `400` `Account.Language.Unsupported`; `Account.Appearance.Unsupported` and `Account.NavigationApp.Unsupported` are `400`. |
| `GET /me/card` and `PUT`, `DELETE /me/card` (T7, ADR-0043) | signed-in driver, rate limit `profile` | the decrypted card with a strong `ETag` (revision in quotes), `304` for a matching `If-None-Match`, `404` without a card. `PUT`: `If-Match` or `If-None-Match: *` (`428` without, `400` malformed, `412` stale, `413` above 40 KB). `DELETE`: `If-Match`, `204`. The first access moves an unmoved profile into its rows (5.11) |
| `GET /me/places` (T7, ADR-0043) | signed-in driver, rate limit `profile` | home, work and favourites with an `ETag`; an account without a row has empty places at revision `0` |
| `PUT`, `DELETE /me/places/home` and `/work`; `POST /me/places/favourites`; `PUT`, `DELETE /me/places/favourites/{id}` (T7) | signed-in driver, rate limit `profile` | one change applied to the current document; `If-Match` is required (`0` for an account without a row); the server creates the favourite's `id` (`201`); the 51st favourite is `400` `Places.Favourites.TooMany`; an unknown favourite is `404` |
| `GET`, `PUT`, `DELETE /me/parking-session` and `PUT`, `DELETE /me/parking-session/timer` (T7) | signed-in driver, rate limit `profile` | the parked car (`ParkedAt`, position, accuracy, label), its decision as codes (verdict, reason key, arguments; never a sentence) and its timer; the same preconditions as the card; the timer routes need the revision of the session and answer `404` without a session. From T11 the car carries `spaceConfirmed` (5.16), from T12 `placeKind` (5.12) |
| `GET /me/car-share` (ADR-0058) | signed-in driver, rate limit `profile` | `{role, joinedOn, codeExpiresAt, shareKey}`: role `None`, `Owner` or `Member`; `shareKey` is opaque and set only with a second person; nothing about the other account; while `CarSharing:Enabled` is off, only the owner still sees the share and the second person gets `None`; `Cache-Control: no-store` |
| `POST /me/car-share/code`, `POST /me/car-share/join` (ADR-0058) | signed-in driver, rate limit `car-share` (10 per hour and account, both together) | `{code, expiresAt}`, and for a join with `{code}` the new role; `404` `CarShare.SwitchedOff` or `CarShare.CodeInvalid`; `409` for the own code, an existing share or an own car that is still saved |
| `DELETE /me/car-share` (ADR-0058) | signed-in driver, rate limit `profile` | ends the share or removes the open code, `204`, also when there was none and while the setting is off |
| `GET /me/parking-session/answer` (ADR-0058) | second person of a car, rate limit `profile` | `{parkedAt, decidedAt, verdict, paidHoursVerdict, rule, cautions}` with the owner's card; `404` `CarShare.NotMember` or `ParkingSession.NotFound`; `503` `CarShare.AnswerUnavailable` when the car kept changing or the data gives no answer |
| `GET /me/vehicle` and `PUT`, `DELETE /me/vehicle` (T7, ADR-0043) | signed-in driver, rate limit `profile` | the vehicle of `account_vehicles` with a strong `ETag` (its own revision), `304`, `404` without a vehicle. `PUT`: `If-Match` or `If-None-Match: *` (`428`, `400`, `412`); a make that is neither `other` nor a published vehicle make is `400` with the problem type `Vehicle.Make.Unknown` (5.10). `DELETE`: `If-Match`, `204`, and the row stays as a tombstone (5.11). `GET` and `PUT /me/profile` of ADR-0032 no longer exist: the routes were removed with the profile document (5.11) |
| `POST /sessions/challenges` | anonymous, rate-limited per IP (one bucket of 10 per minute shared with `POST /sessions`) | a one-time nonce, valid 5 minutes |
| `POST /sessions` | anonymous, rate-limited per IP | body: Google ID token; answer: access token, refresh token, expiry; `401` when the token is invalid |
| `POST /sessions/refresh` | anonymous (holder of a refresh token), rate-limited per IP, a policy of its own: 30 per minute | body: refresh token; answer as `POST /sessions`; one generic `401` for an unknown, revoked, expired or reused token, and a reuse revokes the family; `409` when the refresh could not be saved, and the token stays valid |
| `DELETE /sessions/current` | signed-in user | sign-out: revokes the session family named in the `sid` claim of the access token (`204`, also when it is gone); access tokens already issued work until they expire |
| `GET /me` | signed-in user | account ID, created on, last seen on, active session count |
| `DELETE /me` | signed-in user | erasure (`204`, also when the account is gone), see 6.1; the old access token then fails on `GET /me` with `401` |
| `GET /client-config` (S9, ADR-0039) | signed-in user, rate limit `account` | `{dataSourceMode, minimumAppVersion, maximumAges, accountResources}`, plus `availability` (5.15), `occupiedSpaces` (5.16) and, only for an account on the admin allow-list while documents are wanted, `cityDocumentsWanted` (5.6, ADR-0053): `dataSourceMode` is always `Api` and `accountResources` always `true` (ADR-0043); the phone ignores both and old apps still read them. The minimum supported app version is dated since ADR-0043 step 7: `ClientConfig:MinimumAppVersion` takes effect on `ClientConfig:MinimumAppVersionEffectiveOn`, and until that UTC day the answer is `ClientConfig:PreviousMinimumAppVersion`. The maximum age in seconds of each source comes from the freshness policy. A configuration that still sets `ClientConfig:DataSourceMode` or `ClientConfig:OwnerDataSourceMode` to a removed mode starts the API, logs a warning and answers `Api`. `Cache-Control: private, no-cache` and `Vary: Authorization`. The phone keeps no copy of the answer: a start without a connection uses the built-in default until the next good answer |
| `GET /zones?bbox=` | signed-in user | street surfaces and `freshness`; `503` `parking-data-stale` |
| `GET /reserved-spaces?bbox=` | signed-in user | spaces and `freshness` |
| `GET /mailles?bbox=`, `GET /mailles/options?municipality=` | signed-in user | mailles and `freshness`; card-form options |
| `GET /address-points?bbox=` | signed-in user | address points and `freshness` |
| `GET /parking-rules?code=&at=` | signed-in user | rules in force at `at` (now when omitted), by code (all when omitted), and `freshness` |
| `GET /works?bbox=&at=` | signed-in user | roadworks and events active at `at` |
| `GET /car-parks?bbox=`, `GET /charging-points?bbox=` | signed-in user | map markers and `asOf` |
| `GET /official-lists/status` | signed-in user | City document status (Ok, Changed, Unverified) and checked at |
| `GET /reference-data` (ADR-0043) | signed-in user, rate limit `data` | `{municipalities, citySectors, toleranceSectors, vehicleMakes, asOf}`: the 19 municipalities, the sectors of the City and of the tolerance agreements as the phone reads them today, and the curated vehicle makes (`code`, `name`, in the order the screens show them, without the aliases and without "other", which the phone adds last), and the low-emission zone rules (`lowEmissionZone`, null while never published, T17), with `asOf` (when each source was published). Strong `ETag` = hash of the published snapshot ids, `Cache-Control: private, no-cache`; `304` for a matching `If-None-Match`; `503` `parking-data-stale` only when the municipalities or a sector list was never published, never because of age; vehicle makes never published are `200` with an empty `vehicleMakes` and a null `asOf.vehicleMakes` (stable `ETag`, which changes when they are published) |
| `GET /freshness` | signed-in user | every area by source |
| `GET /areas/snapshot?bbox=` (stage S11) | signed-in user | every decision layer of the box in one answer |
| `GET /admin/areas`, `PUT /admin/areas/{code}/schedules/{job}` | admin, rate limit `admin` | areas with schedules and freshness; change or pause a schedule |
| `POST /admin/areas/{code}/refresh-requests` | admin, rate limit `admin` | body `{requestId, job}` (`Daily`, `Roadworks`, `CityDocuments` or `CitySectors`); `202` with `Location` (the run list of the area), also for a repeat of the same `requestId`; `400` for a job the area does not run, `404` for an unknown area |
| `GET /occupied-spaces?bbox=` (ADR-0054) | signed-in user, rate limit `data` | `{spaces: [{latitude, longitude}]}`: the spaces shown by drivers who consented; empty while `OccupiedSpaces:Enabled` is off; `400` for a missing or too large box; `Cache-Control: private, max-age=30` |
| `PUT /city-documents?url=` (ADR-0053) | signed-in account on the admin allow-list, without the admin role (policy `CityDocumentsCourier`), rate limit `account` | body: the PDF (`application/pdf`, at most 2 MiB), optional headers `X-City-ETag` and `X-City-Last-Modified`; `204`; `400` `CityDocument.Address.Unknown` or `CityDocument.Content.NotAPdf`; `401`, `403`, `413`, `415`, `429`. The server never fetches the address |
| `GET /admin/refresh-runs?area=&status=&from=&to=&page=`, `GET /admin/refresh-runs/{id}` | admin | paged runs; one run with its steps |
| `GET /admin/datasets?area=&source=&status=` | admin | snapshots with counts and guard results |
| `POST /admin/datasets/{id}/approval`, `DELETE /admin/datasets/{id}` | admin | approve or discard a rejected snapshot |
| `GET /admin/sources/health?days=30` | admin | success rate and median latency per upstream source |
| `GET /admin/alerts` | admin | open problems: stale areas, the latest failed run of each area and job until it succeeds (45 days at most), rejected datasets |
| `GET /health/live`, `GET /health/ready`, `GET /health/data` | anonymous, rate limit `health` | liveness, readiness (PostgreSQL), per-area freshness summary: `200` `Healthy` when every dataset is fresh, `503` `Degraded` otherwise (6.4) |

**How the phone uses the account routes (T7 steps 5 and 6, ADR-0043).**

- **Reference data.** `ApiReferenceData` sends `GET /reference-data` once per process and holds the answer in memory. It
  revalidates after one hour with `If-None-Match` (`304` keeps the copy; a failed revalidation keeps answering the
  copy). A
  first load that fails is the failure `ReferenceData.Unavailable`, which the decision turns into CAN'T VERIFY, never
  into
  an empty list. The phone embeds no reference file; its list of vehicle makes is the `vehicleMakes` of this answer,
  with "Other" added last.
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
  days, roadworks 3 hours, the City documents 45 days. `GET /freshness` is the report and answers `200` whatever the
  statuses.
- **Cache.** `ETag` is a strong hash of the snapshot IDs, their verification moments and what else decides the rows
  (the box, the code, and the moment: the exact instant when `at` is given, the minute when it defaults to now);
  `Cache-Control: private, max-age=300`; `304` for a matching
  `If-None-Match` (weak tags, lists and `*` accepted; a malformed value gets the full answer), decided after the
  freshness check so stale data is never `304`.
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
| `check:city-documents` | fingerprints of the City sector documents | monthly, on the 1st at 06:20 (ADR-0052) |
| `refresh:city-sectors` | the City sectors, rebuilt from their documents when a document changed (5.6) | monthly, on the 1st at 04:30 (ADR-0052) |
| `availability:segments` | the street segments of spot availability, rebuilt from the published zones (5.13) | daily, 04:40 |
| `cleanup:occupied-spaces` | occupied parking spaces whose end has passed (5.16) | hourly, minute 5 |
| `cleanup:availability` | spot availability counters older than 24 hours and daily totals older than 30 days (5.14) | hourly, minute 25 |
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

- **Job.** `check:city-documents` runs the `CityDocuments` schedule of `bruxelles` (on the 1st of the month at
  06:20 by default, in Brussels time) through the same pipeline as the other jobs: one source, `CityDocuments`, fresh
  for 45 days. It is retried twice, after 5 and 15 minutes, and only on a transient failure; one run at a time.
- **What it reads.** The eleven distinct PDF addresses of the published `CitySectors` and `ToleranceSectors` sources
  (the tables `reference_city_sectors` and `reference_tolerance_sectors`, ADR-0043), in address order: ten street lists
  and the border agreement of the sector Louise. The phone confirms every source of both before it answers for a
  sector, so a document missing from the check stops the answers of that sector. The jobs host seeds both sources at
  its start from `city-sectors.json` and `tolerance-sectors.json` in `Persistence.EntityFrameworkCore/Seeding/` when it
  has none (the seed never overwrites a published source and records no run), and the check fails with a clear message
  when either is not published.
  Each document is one GET through the shared upstream client, with the 2-per-host gate, the 30 s limit of a document
  and the `MaxResponseBytes` limit enforced while the body is read. The fingerprint logic (SHA-256, size and the `%PDF`
  signature) lives in the shared `DocumentFingerprint` of the Upstream project (ADR-0034); the phone's
  document client calls the same code.
- **What it publishes.** Eleven `SourceFingerprint` rows (`Url`, `ETag`, `Length`, `LastModified`, `Sha256`; the headers
  of the GET) in `official_documents`, under the area `bruxelles`, read by `GET /official-lists/status`. An unchanged
  rerun verifies the dataset unchanged and stores nothing; a document that changed gives a new snapshot, replaces the
  dataset and raises `OfficialListChangedDomainEvent`, which is what the alert of pull request 10 will listen to.
- **Border agreement, added later.** The check read only the ten street lists until December 2026. The migration
  `RecordBorderAgreementCheck` adds the agreement to the published dataset, from a download on another network, because
  the City's site refused the server. It acts only on the dataset it was written for and keeps `VerifiedAtUtc`, so the
  45 days of ADR-0052 still count from the last succeeded check.
- **Failures.** A request that fails or times out, a non-success status (408, 429 and 5xx are `City.Unavailable`, any
  other status `City.Refused`) or a body that is not a PDF (`City.BadResponse`, for example a page of the website in
  place of the file) fails the source and stores nothing: the previous dataset stays published and goes stale after 45
  days. A body over the limit fails with `Refresh.ResponseTooLarge`.
- **Grants.** `deploy/sql/grants.sql` gives `pt_jobs` `INSERT` on `official_documents`, like the other row tables; the
  grants are applied after every migration, so no manual step follows.
- **Dead-man check.** The plan carries the key `CityDocuments`, which maps to no address yet: this pull request adds no
  server secret. The dead-man check and the alert for the City documents come with pull request 10.

**A delivery from the admin's phone (ADR-0053).** When the City's website cannot be read, the documents can come from the
admin's phone instead:

1. `GET /client-config` lists the missing documents to an account on the admin allow-list, when the last failure of
   `CityDocuments` (`bruxelles`) or `CitySectors` (`region`) is later than its last verification and its code is
   `City.Timeout`, `City.Unavailable`, `City.Refused` or `City.BadResponse`. Nothing is listed while the last failure of
   `CitySectors` is another code, a refusal by the parser or a guard.
2. The app fetches each document from `https://www.bruxelles.be` and sends it with `PUT /city-documents`.
3. The document that completes the delivery asks, in the same transaction, for a manual run of `refresh:city-sectors`.
4. The two jobs read a delivery only when all eleven documents are there and younger than 24 hours; otherwise they read
   the City's website. They never mix the two. Expired rows are deleted then.
5. A rebuild that succeeded from a delivery asks for a manual run of `check:city-documents`. A check that succeeded from
   it deletes it only when the City sectors were verified since the delivery arrived; a check that runs before the rebuild
   keeps it. After a failed run the delivery stays until it expires, and the guards report the failure as usual.

As built for ADR-0043 step 11 (the City sector builder):

- **Job.** `refresh:city-sectors` runs the `CitySectors` schedule of the region (on the 1st of the month at 04:30,
  Europe/Brussels) through the same pipeline: one source, `CitySectors`, published through the run and the
  publication transaction, retried twice (after 15 and 60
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

### 5.8 Mobile local database (retired)

The phone has no database (ADR-0043, follow-up A). What 5.8 described is gone from the code: the SQLite file, the
repositories and unit of work, the schema steps, the field encryption and its key, the device owner binding, the profile
sync with its merge, the move of the data to the server (`AccountMove`) and the migrations of the earlier releases
(`LegacyDataMigration`, `SettingsToDatabaseMigration`). The account resources of 5.11 hold the data.

The old release ran the move before this one: a phone signed in on that release uploaded its data and recorded
`pt.accountMove`. Old phones are locked out of the API from 2026-12-25 by the minimum app version, so a phone that
never moved can no longer reach the server with its old release.

**What the phone still deletes.** `LeftoverDataCleanup` (ViewModels) runs once, in the background, at the first start of
this release, through `AndroidLeftoverData` (App) for the files and the web view:

- the device database `parkingtracker.db` with its `-wal`, `-shm` and `-journal` files;
- the key `pt.dbKey` and the card `pt.card` in the secure storage;
- the old keys in the preferences: `pt.card`, `pt.car`, `pt.timer`, `pt.appearance`, `pt.navigationApp`, `pt.layers`,
  `pt.clientConfig`, the markers `pt.migration`, `pt.migrationAttempts`, `pt.dbMigration`, `pt.dbMigrationAttempts` and
  `pt.accountMove`;
- the web storage of the first version, through `WebStorage.DeleteAllData()` on the main thread.

It is idempotent. It writes the preference `pt.leftoverRemoved` after a full success and does nothing at later starts; a
failed file deletion is logged and tried again at the next start. It deletes only when `pt.accountMove` ends with
`:deleted` (the move ran); otherwise it keeps everything and tries at the next start. It never touches the language,
the alerts switch, the
welcome mark or the permission snooze. The Android backup rules exclude only the shared preferences now.

### 5.9 Fallback and offline behaviour

| Situation | Behaviour |
| --- | --- |
| No internet | CAN'T VERIFY (unchanged) |
| Not signed in | Sign-in screen; no answer is given |
| Signed in, API reachable, data fresh | API data |
| API answers stale for the box | CAN'T VERIFY with the stale reason |
| API unreachable, timeout (12 s), `429` or `5xx` | CAN'T VERIFY; the session is kept |
| Refresh token rejected (`401` from `POST /sessions/refresh`) | Sign-in screen; nothing of the account is on the phone |
| City documents changed, or not verified for 45 days | City answers stop (ADR-0052) |

Since ADR-0043 follow-up A there is one data path: the API. The first releases with sign-in started at `Upstream` and the
owner moved to `ApiWithUpstreamFallback`; both modes and the code behind them are removed. The server still reads
`ClientConfig:DataSourceMode` and `ClientConfig:OwnerDataSourceMode` so that a deployment that sets an old value keeps
starting: it logs a warning, answers `Api` and ignores the value (runbook, "Client configuration"). A VPS outage gives
CAN'T VERIFY for everyone; the phone tells "Server unavailable" (the API answered with a failure) apart from "No
connection". There are no offline answers from cached data (decided by default, 10.2).

How the phone applies this (S9, pull request 2):

- **Sign-in is mandatory.** The shell (`MainLayout`) reads only the keystore: tokens present means the app opens, with
  no call to the server, so an offline start with an expired access token still works. No tokens, or an update
  required, shows the sign-in screen or the update screen instead of the page. Signing in, signing out and a refused
  session raise the session-changed event of the token store, and the shell swaps the screens at once. A `401` that
  a refresh cannot fix (the refresh token is refused, or the retried request is refused again) deletes the tokens;
  local data is kept. The sign-in screen names a missing Google Play services, a missing network, a cancel and a
  refused sign-in in words, and links to the privacy notice.
- **The configuration.** The phone starts from a built-in default (minimum `0.0.0`, the ages of the freshness policy),
  keeps no copy of the last answer, and refreshes it from `GET /api/v1/client-config` after a sign-in, at start-up when
  signed in and when the app resumes. A refresh that fails keeps what is in force. An answer with a minimum that is not
  a version or whose major version is more than one above the app's, or an age that is not positive, is dropped whole,
  so a damaged answer cannot lock the phone out. The phone ignores the `dataSourceMode` and `accountResources` fields.
- **The minimum version.** An app older than the minimum shows the update screen, which links to the latest release
  page, also from the cached copy and without a network.
- **One source.** Each engine port has one implementation that calls the API (`ParkingDataApiClient`; the parking
  client delegates zones, spaces and mailles to it). A `ParkingApi.Stale` or `ParkingApi.Unavailable` stays the answer
  (CAN'T VERIFY); nothing is retried on the upstream services. Only the maille options of the card form are read from the
  upstream service.
- **Test hooks.** The emulator build adds `ptTest.seedSession`, `clearSession` and `setClientConfig` (it pins the
  minimum version).
  They exist only in that build; CI fails a Release build whose assemblies contain them.

### 5.10 Vehicle catalogue and the account vehicle

Decided in [ADR-0042](adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md).
The account vehicle, the curated makes and the car models are built. The EEA source is not built and is replaced by
the RDW register below. The catalogue snapshots, the builder and the catalogue routes other than the models, further
down, describe the original design and are not built; the delivery table gives the status of each part.

**Car models from the RDW register
([ADR-0048](adr/0048-pick-the-car-model-from-the-rdw-register.md)).** The EEA source and the variant model of this
section are replaced in part by a smaller design that is built: a monthly job reads the Dutch vehicle register (RDW)
and publishes the car models of the curated makes.

- **Source.** `VehicleModels` (15) on the region, in the table `reference_vehicle_models` (migration
  `AddVehicleModelsReference`; `pt_jobs` inserts and `pt_api` reads, `deploy/sql/grants.sql`; `pt_jobs` also reads the
  published makes). A row is a make code, a model name, the first and last year, and the number of cars. The maximum
  age is 62 days.
- **Job.** `refresh:vehicle-models` (job `VehicleModels`, region only), monthly on the 1st at 06:15 Brussels time,
  outside the refresh window, with the usual retry rules (two retries, 15 minutes and one hour, for a transient
  failure only). One aggregate request to `opendata.rdw.nl` (dataset `m9d7-ebf2`, passenger cars, grouped by make and
  commercial name, at least 50 cars, limit 50,000) is parsed against the published makes. A row of a make that is not
  curated is dropped and the largest dropped makes are logged. An answer that reaches the limit is refused, because
  it may be cut. The first run is queued at start-up when the region has no published models. The job never publishes
  the makes: the seeder publishes `vehicle-makes.json` (77 makes) again at every start when it changed, and a
  published make code is never removed or renamed.
- **Route.** `GET /api/v1/vehicle-catalogue/makes/{makeCode}/models` answers the models of a make, the most
  registered first, with the first and last year and the moment of the last check. It needs a sign-in, uses the `data`
  rate limit and answers `private, max-age=3600` with a strong `ETag` (the snapshot and the make code) and `304`. A
  well-formed code without models is `200` with an empty list, and a malformed code is `400` with the problem type
  `VehicleMakeCode.Invalid`.
- **Phone.** The model field of the Vehicle form is an auto-complete over the models of the chosen make, the models of
  the model year first. It keeps free text, saves the model as text and credits "Team Open Data RDW". The models are
  kept in memory for an hour and an unreachable API leaves the list empty.
- **Left for later.** The fuel, battery, plugs and the variant are not filled in; the sources 11 to 13 and the
  catalogue routes other than the models are not built. That step starts when a source with the fuel and battery of a
  model can be read, with a new ADR (ADR-0048, decision 6).

**Vehicle makes (R13).** The curated makes are server reference data, not a list in the code and not a data file of the
catalogue project. `vehicle-makes.json` (code, name, aliases; the codes of ADR-0031 are never renamed) lives in
`Persistence.EntityFrameworkCore/Seeding/` and is published by the `ReferenceDataSeeder` as the source
`VehicleMakes` (14) on the region, in the table `reference_vehicle_makes` (migration `AddVehicleMakesReference`), like
the municipalities. `GET /reference-data` answers the makes (code and name) with their `asOf`, inside the strong `ETag`;
the aliases stay on the server for the catalogue resolver. `PUT /me/vehicle` reads the published makes and refuses a
code that is not among them with `400` and `Vehicle.Make.Unknown`; `other` is always accepted. The domain `Vehicle`
only checks that a make is given. The phone lists the published makes, then "Other" in the language of the screen; when
the reference data is unavailable it shows the usual `ReferenceData.Unavailable` message and lists only "Other". While
the makes were never published (before the jobs host has seeded them after a deploy) the answer is `200` with an empty
list and a null `asOf.vehicleMakes`: the form lists only "Other" and `PUT /me/vehicle` refuses other codes. A new make
is added to `vehicle-makes.json`: the seeder publishes the changed file at the next start of the jobs host.

**Low-emission zone rules (T17).** The rules of the Brussels low-emission zone for passenger cars follow the path of the
vehicle makes: `lez-rules.json` (source, day read, one row per fuel group and standard step) is published by the seeder,
at every start, as the source `LowEmissionZoneRules` (16) on the region, in the table `reference_lez_rules` (migration
`AddLowEmissionZoneRules`). `GET /reference-data` answers them in the optional `lowEmissionZone` with their `asOf`,
inside the strong `ETag`; they are null while never published. The phone decides with the pure domain service
`LowEmissionZoneCheck` from the fuel, the emission standard and the Brussels day, and stores nothing.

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
the account. It adds the catalogue variant id and the AC and DC maximum power. The old profile is gone (5.11). A
user's Euro class is a hint from the first registration year that
the user
confirms.

**Phone flow.** The Vehicle screen loads the vehicle when it opens, needs the network and keeps nothing on disk. The
user picks the make, then the model and variant from the API (or "Not in the list"), checks the prefilled energy,
battery and charging, and saves. An existing local vehicle is moved to the server once; a later release drops the
`vehicles` table. A feature that reads the vehicle may keep it in memory for the app session. `minimumAppVersion` is
raised only after the release is published.

**Delivery.** Every merge to `main` deploys, so each pull request leaves production consistent on its own.

| # | Pull request | Status | Content |
| --- | --- | --- | --- |
| 1 | Design | Done; the EEA checks were not made (replaced by ADR-0048) | ADR-0042, this section, the Vehicle screen in `ui-design.md`, `THIRD-PARTY-NOTICES.md`; the EEA checks |
| 2a | Domain and Open EV Data | Done; nothing calls the parser yet | `FuelType` gains `Hydrogen` and `FlexFuel`, the text keys, `vehicle-makes.json` (since R13 seed data of the persistence project) with its resolver, `CatalogueVariantId`, `EuroNormHint`, the Open EV Data parser and its fixture |
| 2b | EEA parser and builder | Not built, replaced by ADR-0048 | Source and job members, the EEA parser, `VehicleCatalogueBuilder` |
| 3 | Job | Done for the models (`refresh:vehicle-models`) | Migration, grants, stagers, the job, schedule, freshness, alert, memory test |
| 4 | Catalogue API | Done for the models of a make | Routes, contracts, OpenAPI snapshot |
| 5 | Account vehicle API | Done (T7, 5.11) | `account_vehicles`, cipher purpose, `/me/vehicle`, legacy migration, erasure |
| 6 | Phone | Done with free text and model suggestions, no variant | API store and catalogue client, the new Vehicle flow, the one-time move, profile sync without the vehicle |
| 7 | Cleanup | Done: the phone database and the make list in the code are gone | After the release and the raised `minimumAppVersion`: drop the `vehicles` table and the old make list |

### 5.11 Account resources: card, places, vehicle, parking session (T7, ADR-0043)

The profile document was split into resources the phone reads and writes on their own (ADR-0043). Each resource is one
row per
account in its own table (`account_cards`, `account_places`, `account_vehicles`, `account_parking_sessions`,
migrations `AddAccountResources` and `AddAccountVehicles`), encrypted with the profile key under its own purpose: the
associated data is `pt-{purpose}|v1|{account}|{revision}|{schemaVersion}` with the purposes `card`, `places`, `vehicle`
and `parking-session`, so a
payload cannot be moved to another resource, account or revision. The columns are `Id`,
`Revision` as the concurrency token, `SchemaVersion`, `KeyId`, `Payload`, `UpdatedOn`; the foreign key to
`user_accounts` cascades, so erasing an account removes the rows (6.1). `pt_api` has `SELECT`, `INSERT`, `UPDATE` and
`DELETE` on the four tables in `deploy/sql/grants.sql`; `pt_jobs` has no right on them.

- **Maintenance.** A pass in the API host (`AccountMaintenanceService`, one hour after the start and then every day;
  `AccountMaintenance` settings) clears the forgotten parking sessions. It runs in the API host because only that host
  has the rights on the account tables; the jobs host stays without account access (ADR-0043 names the jobs host, see
  the delivery notes of the ADR). One instance at a time runs a pass: it holds a PostgreSQL advisory lock
  (`pg_try_advisory_lock`) on the connection of its scope, and an instance that does not get the lock skips the pass.
  The log carries counts only.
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
  `PUT`, `DELETE`, rate limit `profile`) reads and writes the row directly.
- **Clean-up.** The pass clears the parking sessions last written more than 30 days ago (the age is the day of the last
  write, because the park time is encrypted); the row stays as a tombstone.
- **The table of the profile.** `account_profiles` is gone: the migration `DropAccountProfiles` (ADR-0043, follow-up B,
  release 2) drops it, with the encrypted payload of an account whose profile was not yet copied into the resource
  tables. Nothing moves a profile on first access any more, and erasing an account no longer deletes a profile row.
- **Preferences.** `account_preferences` gains `Appearance`, `NavigationApp` and the five `MapLayers*` flags, all
  nullable, and `Language` becomes nullable. A previous release cannot read a row without a language; roll back only
  after the rows were checked.
- **Capability.** `GET /client-config` answers `accountResources: true`, so a phone knows the routes exist.

#### Phone side (steps 5 and 6)

The phone reads the reference data once from `GET /api/v1/reference-data` (`ApiReferenceData`: strong `ETag`, `304`,
revalidation after one hour, the copy in memory is kept when a revalidation fails; a failed first load is
`ReferenceData.Unavailable`). The stores `ApiSettingsStore`, `ApiPlacesStore` and `ApiVehicleStore` serve the card,
places, vehicle, parked car, timer, map layers, appearance and navigation app from the API behind the existing ports and
hold them in memory only; they answer from the device stores while `/client-config` does not say `accountResources:
true`. The parked car is the only edit that works offline: it is one pending write, latest wins, retried by the next
read or change, and a `412` keeps the session with the newer `parkedAt`. A change of the timer or an edit of the car
never brings back a parking that was cleared or replaced, and leaving a car never removes one parked later. A car
reminder carries the car's time only when the server held that car at planning time. When it rings, the car and the
timer are read again, and the reminder is silent only if the saved car as the app reads it, possibly a recent copy, is
gone or replaced by a later one (after a later parking, a timer reminder still shows while a timer is saved); in every
doubt it is shown. A return to the app or of the network plans the timer alarms again. Limit: a timer stopped on another
phone can still ring on this one, because a missing timer cannot be told from one that was not sent yet. Without a
connection the app may also still take an old copy of a car that another phone cleared as saved, so a reminder of a
timer set then can stay silent. Every other edit without a network is refused with "No connection - not saved".
`AccountMove` runs once per device and account (section 5.8) and `409 profile-moved` on the old profile route, which the
server no longer answers (`404`), keeps the edit and shows an error; follow-up A removes the profile rounds of the
phone.

Known limit: the pending write of the parked car is held in memory only, because rule R13 allows no driver data on the
phone. A car parked while the phone is offline is lost if the app is killed before the network returns.

### 5.12 Detection state, vehicle kind and diagnostics (T9, ADR-0046)

The state of the detection is derived, not stored. `MobilityStateRule.Decide(MobilityFacts)` (Domain, pure) maps what
`ParkingDetector` knows (evidence seen, trip confirmed, in a vehicle, trip attempt), whether a car is saved and the
`VehicleKind` to `Unknown`, `Walking`, `Starting`, `Driving`, `Riding` or `Parked`; the first matching row wins.
`ParkingWatcher` evaluates it after each fix, activity transition and 15 s look and raises `StateChanged`.

`VehicleKindRule.Classify(car, origin, enteredAt)` tells the user's car from another vehicle: a trip that began within
`CarOriginRadius` (150 m, less the accuracy of the origin) of the saved car, or within
`CarParkOriginRadius` (300 m) of a car in a car park (ADR-0055), is `Car`; beyond it, `Other`; without a saved car, an
origin before the in-vehicle transition, or with a car saved after it, `Unknown`, which counts as the car.
The watcher reads the saved car at each look and latches the kind once per in-vehicle transition. For `Other` the
departure question is not asked, and a stop at the end of the ride is acknowledged and saves nothing.

`DetectionDiagnostics` (Application singleton) keeps the last 500 events as codes and distances rounded to 10 m, only
while the owner switches it on in Account, Detection diagnostics; nothing is stored, logged or sent. The view model
turns the codes into text from `DetectionDiagnosticsTexts` (English, French, Dutch). Logs of the watcher carry no
position. The thresholds stay constants in the Domain. The field-test protocol is in
[detection-field-tests.md](operations/detection-field-tests.md).

#### Stop position and the choice of the space (T11)

When and by which path a parking is reported is unchanged (ADR-0033). `StopPositionEstimator` (Domain, pure) only
refines the place of the report: the median, weighted by accuracy, of the slow fixes (under 1 m/s) of one rest, for at
most 60 s of it. No fix is used from the first one more than 15 m from the first slow fix. A faster fix separates two
rests, such as waiting next to a space and standing in it. Only rests with at least three fixes count: the last one
before walking started when the phone reported that, otherwise the first, because a later rest may be the driver at a
door. Without such a rest, or with a result more than 15 m from the detected fix, the detected fix is kept. The
reported accuracy is the median accuracy of the fixes used; it does not improve with their number.

A phone's position is metres off and the spaces are about 5 m apart, so the app proposes a space and the driver
confirms it. `SpaceChoiceViewModel` asks `FindNearbySpacesQuery` for the parking.brussels spaces within 60 m of the
saved car, nearest first, and highlights the nearest. A tap selects the space nearest to it, within 15 m; confirming
moves the saved car and keeps `ParkedCar.Time`, because a new time would make the departure rule ignore a drive that
already began. A car that was cleared or replaced meanwhile is left alone. The request uses a fixed grid cell, never a
box centred on the car. Closing the choice changes nothing.

#### Car park or street (T12, ADR-0055)

`ParkingDetector.FindSignalLoss` gives the last fix before the signal was lost while driving, unless the car drove on
or the user left it before or right after. `ParkingWatcher` reads it when a parking is reported and passes it to
`HandleParkedCommand`. `CarParkRule` (Domain, pure) turns it into a guess when a published car park is within 150 m. The
car is then saved at the place of the loss with `ParkedCar.PlaceKind` `CarParkGuessed`; the driver confirms or corrects
it on the Car tab. A guess keeps the rules of the street in view. A car in a car park sends no stop or departure, offers
no space choice and takes no occupied space, and `VehicleKindRule` recognises it within 300 m.

`CarParkDirectory` (Application singleton) keeps the car parks of the region in memory. It reads 16 tiles once a
day while the background session runs, and again after 15 minutes when a tile failed, so the requests do not follow the
trips. Without a complete list the parking is handled as on the street.

### 5.13 Spot availability: street segments (T10, ADR-0045)

Batch 1 of T10 builds the street segments that the availability counts hang from;
5.14 describes how they are counted and published.
`SegmentBuilder` (Domain, pure) takes the published zone surfaces of one municipality and puts the surfaces of each
street in order along it. It packs them into blocks that cover about 100 to 200 m of street, measured as the longest
straight distance across the block, so the two sides of a stretch count once and belong to the same block. A last
piece under 50 m joins the block before it. Lengths are in metres on the ground: the geometry is stored in Web
Mercator (EPSG:3857), so a distance is multiplied by the cosine of the latitude, as `SurfaceShape.ClosestTo` does.
The domain holds no NetTopologySuite type (ADR-0010) and is shared with the phone, so the measures are managed code.

Each segment has a stable `segment_key`: the first 16 hexadecimal characters of the SHA-256 hash of the area code
(the municipality), the normalised French street name and the block ordinal. A block whose bounding box moved by no
more than 20 m keeps the key of the earlier segment, and a block that did not match gets the next ordinal key that no
earlier segment of the area, retired ones included, ever held.

The table `availability_segments` (`segment_key` primary key, `area_code`, `french_street`, `dutch_street`,
`geometry(MultiPolygon,3857)` with a GiST index, `enabled`, `retired_on`; migration `AddAvailabilitySegments`) is
written by the job `availability:segments`, which runs in three situations: daily at 04:40
(`RefreshJobs:AvailabilitySegmentsCron`, after the last municipality refresh at 04:15) for every area as the safety net;
for one area when its zones are published, by a refresh or by an administrator's approval (the outbox drain of the jobs
host dispatches `DatasetPublishedDomainEvent`, which `ZonesPublishedHandler` turns into a queued one-area rebuild; the
API writes the event to the shared outbox and only the jobs host drains it); and once at start-up when no segment is
stored (first deploy), queued without delaying the start. A queued run waits up to 300 s for the one-at-a-time lock
instead of failing, since many areas publish close together, and a write takes a database advisory lock, so two
overlapping rebuilds cannot insert the same key. The job is idempotent: it adds or updates the produced segments, marks
the keys no longer produced as retired for 30 days, so older apps still resolve them, then deletes them. An area without
a published zones snapshot is left as it is, and so is an area whose surfaces produce no segment while segments are
stored for it: it is counted and logged as a warning with its area code, and nothing of it is retired. A rebuild never
changes `enabled`. One snapshot area is one municipality (the refresh filters the zone layer on `mu_name_fr`), so
streets of the same name in two municipalities are never in one build; a park of another municipality that appears in
a bounding-box recording does not appear in the snapshot of the area. `pt_jobs` writes the table and reads
`zone_surfaces`; `pt_api` reads the table.

`GET /api/v1/zones` carries an additive, nullable `segment` on each surface: the key of the active segment of its
area and street that holds a point inside the surface (when several overlap, the one sharing the most area with the
surface, then the lowest key), or `null` before the segments are built. The entity tag of the answer also covers the
served keys, so a rebuild that changes a key invalidates a tag taken before it. The phone maps it
into `ZoneSurface.Segment` and treats a missing field as `null`. The key stability evidence is in
`SegmentKeyStabilityTests`, which builds the segments from the zone surfaces of the recorded parity scenarios.

### 5.14 Spot availability: counts and publication (T10, ADR-0045)

A phone that belongs to an account that consented sends `POST /api/v1/availability/events` with `{kind, segment}`
(`Parked` or `Left`) and the header `X-App-Version`. The answer is `202` without a body, also when the event is not
counted, so a driver cannot tell. It is `400` for an unknown kind or segment (a retired key still resolves for 30 days),
`403` without consent, `429` above 20 events per account per hour (policy `availability`) and `503` while
`Availability:Enabled` is off. An event is counted only when the account is at least 7 days old, the app version is not
below the minimum that `GET /client-config` serves for the current date (`ClientConfig:MinimumAppVersion`, with its dated
change `PreviousMinimumAppVersion` and `MinimumAppVersionEffectiveOn`; there is no separate availability minimum; a
missing or unreadable header is not counted) and the in-memory ledger has not seen the same account, segment and kind
in the last 30 minutes. The ledger takes the receive time the handler read once, so its 30-minute window and the bucket
share one clock reading. The ledger is asked first and the counter written after: when that write fails or is cancelled
the event stays uncounted, because the write may have been committed and releasing the ledger entry could count a driver
twice. The version travels in a header because the server
stored none; it is compared and dropped, never stored.

The ledger is a singleton that holds a keyed hash of the account identifier (a per-process random key, so a restart
forgets and at most one extra count follows) with the segment and kind and an expiry. It is bounded to 100,000 entries
and never logged or written. The only stored counter is `availability_counts` (`segment_key`, `bucket_start`, `parked`,
`left`; primary key on the first two), raised by one atomic upsert per counted event. No table holds an account next to
a segment or a bucket; `AvailabilityPrivacyModelTests` fails when an entity gets both. The bucket is the 10-minute
bucket of the receive time on the Brussels clock, which is the UTC bucket because Brussels is a whole number of hours
from UTC (checked on both clock changes of 2026). The region-wide totals of the admin page are kept in
`availability_daily_totals` (day, events received, counted, segments published) for 30 days. `segments_published` is
added once per boundary within the process: a second publication of the same boundary (start-up then the timer, or an
early timer) adds nothing, and a restart inside a boundary may add the segments once more. Counter rows live up to about
25 hours: the hourly job deletes a row once it is older than 24 hours, so it can stay until the next run.

At each 10-minute boundary and once at start-up, `AvailabilityPublisherService` runs `PublishAvailabilityCommand`. A
segment is available when, over the last three closed buckets, it has at least 3 departures and more departures than
arrivals, the newest departure lies in the last two buckets, the segment is enabled and not retired, and the region has
at least 50 opted-in accounts seen in the last 30 days (`AvailabilityEvaluator` and `AvailabilityThresholds`). The result
is held in memory and served until the next boundary; when a computation fails, nothing is served after that boundary.

`GET /api/v1/availability?bbox=` answers `{asOf, enabledAreas, available}` for every area the box touches, because a
segment that is not listed in an enabled area means not available, so the answer names each area it speaks for. It has
the same box cap as `/zones`, the rate limit `data`, `Cache-Control: private, max-age=60` and a strong entity tag of the
boundary and the content (`304` on a match). It holds no count. While the feature is off or the region is not activated
it answers `200` with empty lists. `GET /api/v1/client-config` carries `availability`, which a phone reads as `false`
when it is missing. Consent is `share_availability` (default false), `share_availability_since` and
`availability_notice_version` on `account_preferences`, next to `show_availability_layer` (the phone's layer
switch): an older phone that omits them changes nothing, withdrawing
keeps the day and the version, and erasing the account deletes the row. The hourly job `cleanup:availability` deletes
what is past its retention.

### 5.15 Spot availability: the phone (T10, ADR-0045)

The Account tab has the switch "Share when I park and leave, anonymously", off by default. It is saved through the
preferences client (`shareAvailability` with `availabilityNoticeVersion`, the date in
`AvailabilityRules.NoticeVersion`, which the privacy notice must repeat). The first time it is switched on, a sheet
says what is sent, what others see, that stored counts cannot be traced back or removed but disappear within about a
day, and how to stop; only its confirmation saves, and closing it leaves the switch off; a failed save keeps the sheet
open with a message so the driver can retry, and a second confirmation while the save runs is ignored. Switching off
drops the events that wait and stops sending at once, before the save is awaited; when that save fails the dropped
events stay dropped and the switch is redrawn at the value of the server. The switch is hidden while client-config
says `availability` is `false`, unless sharing is already on. The consent is held in memory only
(`AvailabilityConsentStore`, with a generation counter so that a read that started before a reset or a newer choice
never overwrites it) and forgotten with the account (`AccountDataResetNotice`).

`AvailabilitySender` sends an event only when the server offers the feature, parking alerts are on, the consent is on,
the driver is signed in, and the event is one of: a confirmed detected stop (`HandleParkedCommandHandler`) with a fix
of at most 20 m; a car saved by hand at a fix younger than 2 minutes and at most 20 m; a detected drive away
(`HandleDroveAwayCommandHandler`), which uses the place and the accuracy saved with the parked car, so a car saved at
a pin, at an old fix or at a fix worse than 20 m shares no departure. The manual "I left, clear my car", timers, spot
checks, searches and map moves send nothing. A run repeated at a place where the car is already saved (a retry after a
notification failure, or a hand-saved car) offers nothing a second time; the server ledger covers the rest. The
segment comes from the zone surfaces (`SegmentLocator` over `GET /zones`, field `segment`). The lookup asks for the
fixed grid cell that holds the place (0.005 by 0.008 degrees) grown by a margin, never a box centred on the car, so
the request reveals only that cell; a position is never sent, and no segment means no event. When a service starts the
process without the screen, eligibility loads the client configuration itself (10 seconds at most, signed in and after
the local switches and the consent), and again when the loaded one did not offer sharing; a failure means not
eligible. The event waits a random 30 to 180 seconds, then conditions are checked again, and is held in memory for at
most 10 minutes; nothing is written to disk. A change of consent, a sign-out or an account change drops everything
that waits. Only a failure before the request left the phone (a refused or unreachable connection, a failed name
lookup or handshake) is retried every 30 seconds inside the 10 minutes; a reset after sending, a timeout or any answer
is not. A sender fault never reaches detection, the notification or the clearing of the car, and nothing is logged. On
Android the process can end during the wait; the event is then lost, which is the safe side.

The layer "Spots freed recently" (off by default, saved with the account as `showAvailabilityLayer` in the
preferences, a column kept apart from the other layer switches, forgotten with the account on the phone, hidden when
client-config says off) draws the surfaces whose `segment` is listed by `GET /api/v1/availability?bbox=` with the
popup "A spot was freed here recently, not guaranteed". The phone cannot map a surface to an area, so "not enabled" is
an empty `enabledAreas` for the box, and "no recent spot" an empty `available`. It honours the entity tag and
`max-age=60`, reads again at the lifetime of the answer while the map is visible, stops in the background, clears when
the zoom drops below the street zoom, and arms no timer while the layer is off or not offered. The free-spot search
asks for 12 candidates, moves spots on listed segments first with the same wording, and shows 3; a failed or empty
read leaves the order as it was. The verdict of a spot check never changes.

The build fills in details that ADR-0045 leaves open or words differently; the decision itself is unchanged:

- The minimum app version is the one of `GET /client-config`; there is no separate availability setting.
- The zones are asked for a fixed grid cell that holds the car, not for a box around it.
- A count row lives 24 hours plus at most one hour, because the clean-up job runs hourly.
- The region-wide daily totals for the administrator are kept for 30 days.
- The switch of the map layer is saved with the account, because the phone keeps no data.
- How often real departures reach the threshold of 3 drivers is not measured yet; the daily totals show it once the
  feature is on.

### 5.16 Occupied parking spaces (T11, ADR-0054)

A driver confirms the marked space of the car on the map; the saved car then carries `spaceConfirmed` in
`/me/parking-session`. When the account gave the separate consent, that space is a red point for every signed-in user.

**Taking and freeing.** `OccupiedSpaceClaims` runs inside the commands that change the parked car. Saving takes the
published space (`reserved_spaces`) within 1 m of the confirmed position, when the server switch and the consent are on.
The same space saved again, for example because the timer changed, keeps its number and moves its end; another space
replaces it. Clearing the car, withdrawing
the consent, signing out and erasing the account delete it. An account can take 10 new spaces an hour; above that the
car is saved without a point. `OccupiedSpaceGate` runs the changes of one account one after the other, in the memory of
the single API instance.

**Storage.** `occupied_spaces` (migration `AddOccupiedSpaces`) holds a random number, the point and `expires_at`: 72
hours after the save, rounded up to the hour. It has no account. The number is also in the encrypted parking session,
which is the only link. `OccupiedSpacePrivacyModelTests` fails when the table gains another column. The job
`cleanup:occupied-spaces` deletes the ended rows, and the read leaves them out before that.

**Consent.** `share_occupied_space`, `share_occupied_space_since` and `occupied_space_notice_version` on
`account_preferences` are apart from the consent of 5.14. The server accepts it only with the notice version of
`OccupiedSpaceRules`. On the phone, `OccupiedSpaceConsentStore` holds the last value the server confirmed, in memory.
The switch in Account opens a sheet every time it is turned on, and needs the parking alerts with the background
location and the physical activity permission. Switching the alerts off withdraws the consent, and a failed withdrawal is
told.

**The map.** `OccupiedSpacesLayerViewModel` follows the switch of the parking spaces layer from zoom 17. It reads the
box of the view when the map stops moving and every 60 seconds while the app is on screen. A failed read, no connection
or an account change removes the points, because an old red point is worse than none. They are drawn on a canvas of their
own above the white points. The layers sheet explains that a white point means no information, not a free space.

### 5.17 Shared car (ADR-0058)

One account (the owner) lets a second account use its parked car. `car_shares` (migration `AddCarShares`) holds the
link; only `pt_api` has rights on it. `CarSharing:Enabled` switches the feature (off by default).

**Server.** For the second person, the `/me/parking-session` routes read and write the owner's car. `CarAccessResolver`
resolves the link before and again inside the lock of the car, so a change that started under another link is refused.
The second person gets the session without its stored decision, and revisions raised by a random base, so that a
revision of one car never matches another. While a car is shared, no occupied space is claimed for it (5.16). Joining
releases the space of the owner. The daily maintenance pass deletes expired codes.

**Answer.** `PublishedDecisionEngine` (project `ParkingTracker.Infrastructure.PublishedDecisions`, shared adapters with
the shadow comparison) runs the decision engine in the API over the published data, with the owner's card. It is
registered only while the setting is on. The Release image used 133 MiB after 200 answers with a small data set
(101 MiB without the engine), within its 224 MB.

```mermaid
sequenceDiagram
    participant M as Phone of the second person
    participant API as API
    participant DB as PostgreSQL
    M->>API: PUT /me/parking-session (new place)
    API->>DB: write the owner's car, inside its lock
    M->>API: GET /me/parking-session/answer
    API->>DB: read the link, the owner's car and card
    API->>API: decide with the published data
    API->>DB: read again: same link and revision
    API-->>M: verdict, hours, cautions (no card, plate or reasons)
```

**Phone.** `CarShareStore` holds the side in memory, fresh for 30 seconds. The car is another one only for a change to
or from the second person's side (the role or `shareKey` differs); the phone then forgets the former car, replaces the
reminders and drops a waiting change, which it reports. `CarDecider` asks the server for the second person and decides
on the phone for everyone else. It never uses the answer of another car, and without an answer it says that the car was
not checked, never that it is free. A phone that has not read its side works as without sharing, but never sends what it
started then to another person's car, and does not announce as free what only its own card makes free. While the car is
shared, a phone saves or clears it by itself only when the trip started at the car.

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
- A refresh token is single use, with one exception for an answer that never reached the phone
  ([ADR-0059](adr/0059-accept-the-last-refresh-token-again-after-a-lost-answer.md)): the last rotated token is accepted
  again while its successor was never used, and the unused successor is revoked. Any other rotated or replaced token
  revokes the whole family and forces a new sign-in. An admin session has no exception.
- The phone runs one refresh at a time. A refresh that has started does not stop with the request that needed it: the
  request can stop waiting, but the call (30 seconds at most) and the save of the new tokens run to their end, because
  the token on the phone may already be spent. A sign-in and a sign-out wait for it, so they have the last word.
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
sessions (hard delete) and writes the subject hash to `ERASURE_LOG`, in one transaction. Its account resources and its
rows in `car_shares`, as owner or as second person, go with it by cascade. A car that the second person saved belongs to
the owner and stays. The app then wipes its local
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
| Admin app pages | Fallback policy `AdminOnly` on every page, the Blazor hub and `/jobs`; only `/signin-oidc`, the health endpoints, the signed-out and forbidden pages and the framework's static assets are anonymous |
| Allow-list | Google `sub` values, one per line, in the secret `admin_subjects` (`Admin:Subjects`), hashed with the subject hash key and read once at start by the API, and compared raw by the admin app, which never receives the hash key (a change needs a restart of `api` and of `admin`, runbook); e-mail kept only as a label; re-checked on every request (the `AdminOnly` handler for the API, `OnValidatePrincipal` for the admin app), so a removal blocks the next request |
| Hangfire dashboard | Mounted in the admin app at `/jobs` with Pivot's `MapPivotHangfireDashboard` and the policy `AdminOnly`, read-only (the default of that method) and on its own database role `pt_admin_hangfire`: `SELECT` on the `hangfire` schema, no right on the application tables of `public` and none on the `shadow` schema, 3 connections; antiforgery on |
| Network path | Caddy routes `/api/v1/admin/*` nowhere from the internet; the admin app calls the API on the internal network (`http://parking-api:8080`) with the proxy key and the visitor's address in `X-Forwarded-For`; Caddy sends the proxy key to the admin app too |
| Admin sign-in nonce | The nonce sent to Google is the API's single-use challenge; the OpenID Connect handler's own nonce check is off and the API checks the nonce when it exchanges the ID token |
| Admin secrets | `admin_subjects`, `proxy_key`, `admin_oidc_client_id`, `admin_oidc_client_secret` and `admin_hangfire_connection`; the `admin` service never receives the subject hash key, the signing keys, the profile keys or `api_connection`; its Data Protection keys sit on the volume `admin-keys` |
| Rate limiting (API) | Per account: token bucket 120 requests per minute, burst 30, on data endpoints, and token bucket 30 requests per minute, burst 10, on `/me/preferences` and the account resources (policy `profile`); per account on every `/admin` endpoint: token bucket 60 requests per minute, burst 20 (policy `admin`); per IP: 10 per minute on `POST /sessions/challenges` and `POST /sessions`, 30 per minute on `POST /sessions/refresh` (many phones share a carrier address), 60 per minute on health, IPv6 partitioned by /64; global concurrency limit 64; `429` with `Retry-After` and `Cache-Control: no-store`; registered through Pivot's `AddPivotRateLimiting` |
| Rate limiting (admin app) | Per IP: 20 per minute on `/signin-oidc` and anonymous requests, 300 per minute for signed-in admins, 120 per minute on health, IPv6 partitioned by /64; registered through Pivot's `AddPivotRateLimiting`, so a `429` has `Retry-After`, `Cache-Control: no-store` and a problem document. `/signin-oidc` is limited by our own middleware before authentication: its `429` has `Retry-After` only |
| Security headers | HSTS (one year), `Content-Security-Policy` (`default-src 'self'`, `connect-src 'self'`, `frame-ancestors 'none'`, styles as Radzen needs, checked in a test), `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy` with everything off. The last three come from Pivot's `UsePivotBrowserSecurityHeaders`; HSTS and the two content security policies (the site, and `/jobs`) are ours |
| Cookies | `__Host-` prefix, `Secure`, `HttpOnly`, `SameSite=Lax`, 8 h absolute, 1 h idle; Data Protection keys on a volume |
| Forwarded headers | Applied only when the request carries the proxy key the shared Caddy adds ([ADR-0029](adr/0029-trust-forwarded-headers-only-with-a-proxy-key-from-the-shared-caddy.md)); otherwise removed |
| Input limits | Caddy `request_body` 256 KB, Kestrel header limits, validated bounding-box size and position |

### 6.3 Security and privacy (GDPR)

| Personal data | Where | Purpose and protection | Retention |
| --- | --- | --- | --- |
| Card number, plate | Account resource on the server, encrypted field (ADR-0043); the phone keeps no copy. "Copy plate" puts the plate on the Android clipboard, marked as sensitive, only when the user taps it | Card display; pasting the plate in a payment app; follows the account | Until the user deletes it or the account is erased; backups 6 months |
| Home, work, favourite places | Account resource on the server, encrypted coordinates (ADR-0043) | Shortcuts (R5); follow the account | Until deleted or erasure; backups 6 months |
| Vehicle profile | Account resource on the server, plate and fields encrypted (ADR-0032, ADR-0043) | Suggestions for charging and low-emission zones; follows the account | Until deleted or erasure; backups 6 months |
| Parked car position and timer | Account resource on the server, encrypted coordinates (ADR-0043) | Parked-car tab, reminders; follows the account | Until the user clears it or the account is erased; the parked car is also cleared after 30 days without a write |
| Shared car link (`car_shares`) | API database; the two account identifiers and the day of joining, or the hash and end time of an open code | The service that both people ask for (ADR-0058); the second person sees the parked car of the owner | Until one of them stops sharing or an account is erased; a code for 15 minutes, deleted by the daily pass; backups 6 months |
| Preferences: language, appearance, navigation app, map layers, the layer of recently freed spots, the consent to share availability with its day and notice version | Account preferences, plain columns (the language is read on every request, so it is not encrypted) | Answer in the user's language, restore the settings, and prove the consent (ADR-0045) | Until erasure; withdrawing the consent keeps the day and the version as its record |
| Occupied parking spaces (`occupied_spaces`) | API database; a random number, the position of a published space and an end time, with no account; the number is repeated inside the encrypted parked car | Red points for every signed-in user, only with a separate consent (ADR-0054) | Until the car is cleared, the consent withdrawn, sign-out or erasure; at the latest 72 hours after the last save, rounded up to the hour, plus at most one hour for the cleanup job; backups 6 months |
| Spot availability counters (`availability_counts`) | API database; per street segment and 10-minute bucket, with no account, no position and no time of the driver | Segments where a spot was freed recently (ADR-0045) | 24 hours plus at most one hour for the cleanup job; daily totals of events 30 days |
| Session tokens, device settings (alerts switch, welcome seen, permission snooze, language copy), Android reminders | Phone only; the tokens in the secure store | Session, behaviour of the app without a network | Until sign-out, app data removal or uninstall |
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
| Leftover data | `LeftoverDataCleanup` deletes the old keys and the platform data once, keeps the device state, tries again after a failure and does nothing afterwards; the Release APK carries no SQLite component (`tools/ci/apk-sqlite-guard.sh`, tested by `tools/ci/tests`) | `ParkingTracker.ViewModels.Tests`, `android.yml` | PC and CI |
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
- **Applying a change.** `AndroidLanguageApplier` sets the cultures, creates the five notification channels again (same
  ids, new names, which Android renames in place), shows the permanent notice again when the service runs, and plans the
  timer reminders, the alerts before the paid hours and the card expiry reminders again. `MainLayout` then loads the
  page again (`forceLoad`), which draws every screen in the new language, and sets `<html lang>`. The map starts where
  it starts after a cold launch. The body of a timer reminder is written in the new language when it is planned again
  (6.10).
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

The deploy sequence: pull, roles (`roles.sql`), pre-deploy dump, migrate, grants (`grants.sql`), start, health gate
(the API and, when the release has it, the admin web app), jobs gate (a Hangfire server heartbeat of the release) and
automatic rollback of the application when a gate fails.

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
        D->>H: poll /health/ready of the API through Caddy for up to 90 s
        D->>H: poll /health/ready of the admin web app, when the release has it, for up to 90 s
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
| [0013](adr/0013-run-refresh-jobs-with-hangfire-on-postgresql-outside-pivot-scheduling.md) (its deviation is ended by ADR-0049) | Hangfire on `Hangfire.PostgreSql`, outside Pivot's scheduling package (deviation) | Pivot's scheduling package is SQL Server-only |
| [0014](adr/0014-sign-in-with-google-directly-and-issue-api-tokens-without-keycloak.md) (the phone part is replaced by ADR-0049, the reuse rule in part by ADR-0059) | Google sign-in directly, API-issued JWTs, no Keycloak (deviation from Pivot's authentication packages) | D2; background refresh without UI |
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
| [0040](adr/0040-answer-first-screens-with-a-tab-bar-over-one-kept-map.md) (Accepted, 2026-12-06) | Answer-first screens: a verdict banner, a bottom tab bar (Here, Car, Places, Account) over the one kept map, sheets instead of dialogs, one set of design tokens; supersedes ADR-0030's side menu | The owner's request for a more professional and easier UI; the answer read at a glance from a car |
| [0042](adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md) (Accepted, 2026-12-06; its EEA source is replaced by ADR-0048) | The vehicle moves to its own encrypted `/me/vehicle` resource and is picked from a server catalogue built monthly from EEA and Open EV Data; supersedes ADR-0031 and the vehicle section of ADR-0032 | The owner's request for every make and model with its battery and plugs, and no vehicle on the phone |
| [0046](adr/0046-tell-the-users-car-from-other-vehicles-by-the-trip-origin-and-keep-detection-diagnostics-in-memory.md) (Accepted, 2026-12-12) | The vehicle is told by the trip origin against the saved car (a bus far from the car is not a departure); the mobility state is derived by a pure rule; detection diagnostics stay in memory, without positions; supersedes ADR-0033 in part | T9, R3, R8, R9, R13 |
| [0049](adr/0049-use-pivots-packages-for-hangfire-hosting-and-the-phones-google-sign-in.md) (Accepted, 2026-12-22) | The jobs host and the admin app register Hangfire through Pivot's scheduling package, and the phone gets its Google ID token through Pivot's Android package; supersedes in part ADR-0013 and ADR-0014 | Pivot 3.0.0 ships what those deviations waited for; the server validation and the admin sign-in stay ours |
| [0050](adr/0050-use-pivots-hosting-extensions-and-google-sign-in-for-the-admin-app.md) (Accepted, 2026-12-23) | The hosts use Pivot's proxy trust, rate limiter, browser headers, dashboard mapping and job pruning, and the admin app signs in through Pivot's Google package; supersedes in part ADR-0014 and ADR-0049 | Pivot 3.1.0 ships them with the hooks the admin app needs; the validation of the phone's token stays ours |
| [0051](adr/0051-use-pivots-google-exchange-for-the-id-token-and-the-challenge.md) (Accepted, 2026-12-23) | The API creates the sign-in nonce and verifies the Google ID token through Pivot's Google package, over its own table, which now holds hashes; supersedes in part ADR-0014 and ADR-0050 | Pivot 3.2.0 lets the application supply the signing keys, the one thing that kept our own validator |
| [0052](adr/0052-read-the-city-documents-once-a-month.md) (Accepted, 2026-12-23) | The server reads the City's sector documents once a month and trusts the last succeeded check for 45 days; supersedes ADR-0047, and in part ADR-0043 | About 54 downloads a day were out of proportion for documents that change a few times a year, and the City's site refuses the server |
| [0053](adr/0053-let-the-admins-phone-deliver-the-city-documents.md) (Accepted, 2026-12-23) | The phone of an account on the admin allow-list delivers the City documents when the server cannot read the City's website | The City refuses the server, and only an account we already trust may supply what decides a sector answer |
| [0054](adr/0054-show-the-exact-space-of-a-consenting-drivers-car-to-signed-in-users.md) (Accepted, 2026-12-23) | The confirmed space of a driver who gives a separate consent is shown to every signed-in user, without an account in the table; supersedes ADR-0045 in part | The owner wants the map to show exactly which space is taken, also when one driver shares |
| [0055](adr/0055-guess-a-car-park-from-a-signal-lost-while-driving-near-one.md) (Accepted, 2026-12-23) | A signal lost while driving near a published car park means that the car is probably inside; the driver can correct it; supersedes ADR-0033 and ADR-0046 in part | The owner wants the app to tell a car park from the street, and a wrong guess must not hide the rules |
| [0056](adr/0056-plan-the-alerts-before-the-paid-hours-on-the-phone.md) (Accepted, 2026-12-28) | The phone plans the alerts before the paid hours from its own decision; the server sends nothing | A car parked outside paid hours gets a fine when they start, and the server has no push messages |
| [0057](adr/0057-show-the-parked-car-in-a-home-screen-widget.md) (Accepted, 2026-12-28) | A home screen widget shows the street, the status and the time, drawn from the same decision as the app | A driver should not have to open the app, and anyone who sees the home screen can read it |
| [0058](adr/0058-share-one-parked-car-between-two-accounts-through-a-link.md) (Accepted, 2026-12-29) | A second account uses the owner's parked car through a link, and the server computes its answer with the owner's card; the setting is off | Two people use one car, and the second may not see the card or the plate |
| [0059](adr/0059-accept-the-last-refresh-token-again-after-a-lost-answer.md) (Accepted, 2026-12-29) | The last rotated refresh token of a driver is accepted again while its successor was never used, so a lost answer no longer signs the driver out | Drivers lose their connection in the places where they park, and the use of the successor tells a repeat from a theft better than a clock |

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
| S12 | Vehicle catalogue and the account vehicle ([ADR-0042](adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md) and [ADR-0048](adr/0048-pick-the-car-model-from-the-rdw-register.md), accepted; live since 2026-12-22, status per part in 5.10), in seven pull requests: design, domain, job, catalogue API, account vehicle API, phone, cleanup (5.10). The server pull requests deploy before the phone release | Every pull request merged except 2b (replaced by ADR-0048); the cleanup only after the release and the raised `minimumAppVersion` |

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
| Pivot deviations drift (outbox drain, server and admin sign-in) | medium, low | Each deviation has an ADR and an upstream issue; retire when Pivot ships the fix |
| `Hangfire.PostgreSql` is a community package | low, medium | Pinned version; jobs survive a storage reset because schedules come from `CoverageArea` |
| A stale neighbouring area blocks answers near a border | medium, low | Decided by default (conservative); per-area freshness on the admin board |
| API-mode failure texts differ from upstream texts | certain, low | Parity compares verdicts and non-failure texts |
| Upstream licences forbid redistribution | unknown, high | Q1; public release of API-served data is blocked until it is answered |

### 10.2 Decided by default (the owner may change any of them)

| Topic | Default |
| --- | --- |
| API reference page | Scalar mapped in Development only; no exposure in Production (an ADR would be needed to change this) |
| Container images | Private GHCR images; the VPS pulls with a `read:packages` token |
| Freshness threshold | 36 h for daily sources (3 h for roadworks, 45 days for City documents (ADR-0052), 7 days for map-only layers) |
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

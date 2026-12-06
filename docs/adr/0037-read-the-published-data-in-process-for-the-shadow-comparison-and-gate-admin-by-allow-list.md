# ADR-0037: Read the published data in process for the shadow comparison, and gate the S6 admin by an allow-list role

- Status: Accepted; the shared-audience part ("There is no separate admin audience in S6") is superseded by ADR-0038
- Date: 2026-12-04
- Deciders: Gihed Annabi

## Context

Stage S6 ends with two things the earlier decisions leave open.

First, the shadow comparison (architecture v2, stage S6) asks the phone's decision engine the same question twice at
sample points, once on the live upstream sources and once on the data the server published, and stores how the two
answers relate. It must answer on the server's data exactly as the API would, with the same freshness rule. The phone
adapter `ParkingDataApiClient` (S6 pull request 5) does that over HTTP, but the data endpoints need a signed-in driver:
the shadow host would need an account, a Google token it cannot get without a person, and a second hop through Caddy
or the API container, and every answer would also depend on the API's rate limit and availability.

Second, the admin endpoints of S6 (areas, schedules, run now, runs, datasets, source health, alerts) need a gate before
the admin web app of S8 exists. ADR-0017 plans an admin audience, a separate token for the admin app and an allow-list;
the app and its Google client do not exist yet.

## Decision

### The shadow comparison reads in process, as a read-only role

- The `shadow` host (`ParkingTracker.ShadowCompare`) sends the Backend.Application queries of the data endpoints
  (`GetZonesQuery` and the others) in process, through the same handlers, freshness rule and mapping the API uses, and
  does not call the HTTP API. `PublishedDataPorts` implements the five ports of the phone's engine on those queries; a
  result that is out of date becomes the stale failure of the API client (`ParkingApi.Stale`, "{what} out of date").
- It connects as its own role `pt_shadow`, with `CONNECTION LIMIT 2`: SELECT on the published-data tables it reads and
  SELECT and INSERT on `shadow.comparisons`, nothing else (`deploy/sql/grants.sql`, proven in `ServerGrantsTests`). The
  table lives in the schema `shadow`, created by the migration `AddShadowComparisons`.
- It joins the `data` and `egress` networks (the upstream side of the pair needs HTTPS), has 128 MB and no inbound port.
- It runs hourly at :35 from 07:00 to 22:00 Brussels time, ten points of a committed list in rotation plus up to three
  current roadworks sites, sequentially, with three cards each (none, Bruxelles, Ixelles), and pings its own dead-man
  check after a run that stored its rows.
- A pair is classified as Same, Lag (only the notes differ), NotComparable (either side cannot verify) or Different.
  The pass rule of the two weeks is in the runbook: 14 days, at least 90 % of the pairs comparable, no Different, each
  Lag reviewed.

### The S6 admin access is an allow-list role, checked on every request

- The admin endpoints are under `/api/v1/admin` with the policy `AdminOnly`: an access token with the admin role and a
  `sub` on the allow-list, and the rate limit `admin` (60 per minute per account, burst 20).
- The allow-list is the secret `admin_subjects` (`Admin:Subjects`): one Google `sub` per line, hashed with the subject
  hash key at start. The handler checks the allow-list again on every request, so a token issued before a removal
  stops working at the next request, not at its expiry (15 minutes).
- There is no separate admin audience in S6: the same Google client and the same access token audience serve the
  driver and the admin; the role claim comes from the allow-list at sign-in. The separate audience, with the admin
  app's own client, comes with S8 and supersedes this part of the decision.
- Run now takes a client-chosen `requestId`; a repeat answers `202` again and starts nothing a second time (Pivot's
  idempotent commands through the inbox).

## Consequences

### Positive

- The shadow comparison tests what the API serves (the same queries) without an account, a token or the HTTP stack,
  and its rows are written under a role that cannot change published data.
- A compromised shadow host can read published data and add comparison rows, nothing more.
- Admin access needs no new Google client or audience before S8, and a removal from the allow-list takes effect at
  the next request.

### Negative

- The comparison does not exercise the HTTP layer (routing, the bounding-box validator, ETag, rate limits, JSON
  mapping); the API-mode parity suite (S6 pull request 5) covers those, and S9 tests them on the phone.
- The shadow host references `ParkingTracker.Backend.Application` and the phone's `ParkingTracker.Infrastructure`, so
  its image is larger than the jobs image and changes with both.
- Until S8 the admin and the driver share one audience: a token of an allow-listed admin is accepted by the data
  endpoints too (harmless, since an admin is a driver), and the admin endpoints rely on the role claim and the
  allow-list alone.
- The memory total grows: the stack is 896 MB today (api 224, jobs 288, shadow 128, PostgreSQL 256) and 1056 MB with the
  admin app of S8, above the "about 1 GB" of ADR-0028. Section 7.2 of the architecture document is the reference for the
  total; ADR-0028 is not changed, and the budget is measured in S6 before S8 adds its container.
- The allow-list is read once at start: adding or removing a `sub` needs a restart of the `api` service (runbook).
- Accepted caveat, run now: Pivot's idempotency check is not atomic (a read of the inbox, then the handler, then the
  insert), so two concurrent requests with the same `requestId` can both pass the check and enqueue two runs. The jobs
  host runs one job at a time and a second run of the same job finds fresh data, so the effect is a wasted run, not
  wrong data; a sequential retry is always safe.

## Alternatives considered

- **The shadow host calls the HTTP API with a service account** - rejected. It needs an account the Google flow cannot
  give a machine, and adds the rate limit, TLS and the proxy to every question.
- **A database role with the API's rights** - rejected. `pt_shadow` stays read-only on published data so a defect in the
  comparison cannot change what drivers read.
- **A separate admin audience and client now** - rejected for S6. It needs the S8 admin app to be of any use; the
  allow-list with the per-request check gives the same protection for the owner alone.
- **Lock the idempotency check with an advisory lock now** - rejected. The cost is a wasted run in a rare race.

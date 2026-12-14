# ADR-0045: Share spot availability as thresholded counts per street segment, opt-in and without identities

- Status: Proposed
- Date: 2026-12-12
- Deciders: Gihed Annabi
- Related: ADR-0009, ADR-0011, ADR-0015, ADR-0033, ADR-0043 (parking session on the server), ADR-0044 (texts),
  owner rules R8 and R9 (`docs/plans/owner-rules-work-plan.md`, track T10, after T3 and T9)

## Context

On 2026-12-07 the owner set two rules for a future feature:

- **R8.** Positions and the parked, moving and driving states are precise enough to share spot availability later.
- **R9.** Spot availability never reveals which car or whose car is parked: only available or not.

The problem: a driver who looks for a spot sees which streets allow parking, but not where a spot was freed a few
minutes ago. The app already knows two moments that, put together across drivers, give that signal:

- a car parks: the phone detects a confirmed stop (ADR-0033) or the driver saves the car by hand;
- a car leaves: the phone detects the drive away (T3, `CarDeparture`, done since 2026-12-10).

Forces:

- **Privacy first.** A departure from a street, with a time and an account, says when a person leaves home or work.
  R9 allows only "available" or "not available" to leave the server. No car, no account, no exact position and no
  trace may leave it.
- **Few users.** One owner and a small number of drivers. With few contributors, even an anonymous count of one can
  point to a known person ("the only user in this street left at 08:10").
- **Honesty.** The app never says FREE without confirmed data (ADR-0009, ADR-0043). Availability is a hint from other
  drivers. It must never change the legal answer of a spot check, and "no signal" must never look like "full".
- **Detection quality.** R3 and R8 are not proven. T9 builds the state model (parked, walking, driving) and measures
  its accuracy on real trips. Shared counts built on false stops or false departures would mislead other drivers.
- **The server already holds the parked position** of each account, encrypted (ADR-0043). The new risk is mainly
  outward: what other users can learn. Inside the server, the design must not add a second, linkable history.
- **R1 and R13.** The phone keeps no data on disk; nothing is queued there.
- **Every merge ships** (server deploy and APK release); the privacy notice must change before the release that
  sends anything.
- **Abuse.** Anyone with a Google account can sign in. One account, or a few, must not be able to paint a street as
  available, or watch a single driver.

Options considered:

1. **No feature.** Keep the legal answer and the free-spot search as they are.
1. **Server-side aggregation per street segment, with k-anonymity and time buckets.** The phone sends "parked" or
   "left" with a street segment key and nothing else. The server counts per segment and per time bucket, without
   any account column, and publishes "available" only when enough distinct drivers contributed.
1. **On-device only.** The phone keeps its own history of departures and arrivals and estimates availability from
   it.
1. **Raw events with exact positions and times**, aggregated later on the server.
1. **Unlinkable contribution tokens** (blind-signed, Privacy Pass style), so the server cannot tie an event to an
   account even at receipt.

## Decision

We adopt option 2: opt-in contributions of "parked" and "left" per street segment, counted on the server in
10-minute buckets without identities, and published as "available" only above a minimum count of distinct drivers.
The work starts only after T3 (done) and T9 (state model and measured accuracy agreed with the owner).

### 1. Street segments

- A **segment** is a stretch of one street in one municipality, built from the street surfaces of the published
  zones snapshot (ADR-0011, `ZONE_SURFACES`). Surfaces of the same street and municipality are joined into blocks of
  about 100 to 200 m; a surface shorter than 50 m joins its neighbour. A short segment would narrow a count to a few
  houses.
- Each segment has a stable `segment_key`: a hash of the municipality code, the French street name and the block
  ordinal. A job rebuilds the segments after a new zones snapshot is published, and keeps the key of a block whose
  geometry did not move by more than 20 m.
- `GET /zones` gains an additive `segment` field on each surface, so the phone maps its position to a key with the
  data it already loads. The phone never sends a position.
- Evidence gap: whether `ZoneSurface.Id` is stable across snapshots is not verified. The key above does not depend on
  it; the segment job checks key stability on two recorded snapshots before the feature is switched on.

### 2. What the phone sends, and when

The phone sends one event, only when every condition holds:

- the driver switched the contribution on (section 4);
- the parking alerts are on, so detection runs (ADR-0033);
- the T9 state model confirms the transition: a confirmed stop for "parked", a confirmed drive away (T3) for "left";
- the fix is at most 20 m accurate and lies on a segment;
- the server's client configuration says the feature is on (`availability: true` in `GET /client-config`).

| Moment | Event | Notes |
| --- | --- | --- |
| A detected stop is confirmed, or the driver saves the car by hand at the car | `Parked` | The hand-saved car counts only when the fix is fresh (under 2 minutes) and accurate |
| The drive away is detected (T3) | `Left` | Sent for the segment of the parked car, not the current position |
| "I left, clear my car" pressed by hand | Nothing | The button can be pressed long after leaving, or while still parked |
| A timer, a spot check, a free-spot search, a map move | Nothing | Looking is never a contribution |

- **Body:** `{"kind": "Parked" | "Left", "segment": "<segment_key>"}`. No position, no time, no plate, no vehicle, no
  session id, no device id.
- **Timing:** the phone waits a random 30 to 180 seconds before sending, so the event does not arrive with the
  parking-session write of ADR-0043. The server takes the bucket from the time it receives the event.
- **Offline:** the event is held in memory for at most 10 minutes, then dropped. No disk queue (R1). A stale event
  would mislead more than a missing one.

### 3. Aggregation, thresholds and publication

- **Buckets.** 10-minute buckets aligned on Brussels time. The server stores only the bucket start, never the
  receive time.
- **One voice per driver.** An in-memory ledger, keyed by an HMAC of the account id under a key generated at process
  start, accepts at most one `Parked` and one `Left` per account and segment in 30 minutes. Its entries expire after
  30 minutes and are never written to disk. A restart forgets it; at most one extra count can follow.
- **Distinct contributors.** Each accepted event raises the counter of its bucket. Because of the ledger, the
  `Left` count of a 30-minute window is a count of distinct accounts.
- **Accounts that count.** An account younger than 7 days, or on an app version below the minimum, is answered
  `202` and not counted (abuse, section 6).
- **Publication.** At each bucket boundary the server computes, for each segment, from the last three closed buckets
  (30 minutes):

  | Rule | Value (owner question 1) |
  | --- | --- |
  | Minimum distinct `Left` contributors in the window (k) | 3 |
  | More departures than arrivals in the window | `Left` > `Parked` |
  | The newest `Left` is in the last two buckets | Yes, so a state lasts at most 20 minutes after the last departure |
  | Region activation: opted-in accounts seen in the last 30 days | At least 50; below it, nothing is published anywhere |

  A segment that meets every rule is **available**. Every other segment is **not available**: no signal, a count
  below k, or more arrivals than departures. The result is held in memory until the next boundary, so a state
  changes at most once every 10 minutes and never reveals the moment of one departure.
- **No counts leave the server.** The published value is the state only. The admin app shows daily totals for the
  whole region (events received, events counted, segments published), never per segment.

### 4. Opt-in, GDPR basis and the privacy notice

- **Opt-in.** A switch in Account, off by default: "Share when I park and leave, anonymously". The first time it is
  switched on, a sheet explains what is sent and what others see, in the three languages from resources
  (ADR-0044). Switching it off stops sending at once.
- **Reading.** Every signed-in driver may read the availability layer (owner question 3 asks whether only
  contributors may).
- **Lawful basis.** Consent, Article 6(1)(a) of the General Data Protection Regulation (GDPR), for the contribution.
  It is location data that the driver's own service does not need, so neither the contract nor legitimate interest
  fits. Consent also covers reading the location on the phone for this purpose (ePrivacy Directive, Article 5(3)).
- **Record of consent.** `account_preferences` gains `share_availability` (boolean, default `false`),
  `share_availability_since` (day) and `availability_notice_version` (text). They are erased with the account. The
  server refuses an event with `403` when the flag is off, so an old or modified app cannot contribute without
  consent.
- **Withdrawal.** Switching off stops future events. Counts already stored carry no account and cannot be found
  again; the notice says so. They disappear within 24 hours (section 5).
- **Data protection impact.** A short Data Protection Impact Assessment (DPIA) screening (GDPR Article 35) is written
  in `docs/` before release, because the feature processes location data of several people.
- **Privacy notice change, before the release that sends.** A new section "Sharing spot availability (only if you
  switch it on)" at `https://parking.pivotsoftwares.com/privacy` states:
  - what is sent: the street segment and "parked" or "left", after a random delay, with no position, plate or time;
  - that the server counts it without keeping your account next to it, and forgets the link within 30 minutes;
  - what others see: only "available" or "not available" per street segment, and only when at least three drivers
    left that segment in the last 30 minutes;
  - the basis (consent), how to withdraw it, and that stored counts cannot be traced back to you;
  - the retention of section 5.

  The notice date changes, and the Google Play data safety form lists the optional sharing of approximate location.
  The server switch `Availability:Enabled` stays off until the notice is live.

### 5. Data model and retention

| Data | Where | Content | Retention |
| --- | --- | --- | --- |
| `availability_segments` | API database, rebuilt by a job | `segment_key` (PK), `area_code`, French and Dutch street names, `geometry(MultiPolygon,3857)` with a GiST index, `enabled` | Replaced with each zones snapshot; old keys kept 30 days for old apps |
| `availability_counts` | API database | `segment_key`, `bucket_start` (PK together), `parked`, `left`; no account, device, position or receive time | 24 hours, deleted by an hourly job |
| Contribution ledger | API process memory | HMAC of the account under a per-process key, segment, kind | 30 minutes; never on disk |
| Published states | API process memory | Available segment keys for the current window | Until the next bucket boundary |
| Consent fields | `account_preferences` | Flag, day, notice version | Until erasure or withdrawal (the day and version stay as the record) |
| Logs | Application and Caddy logs | No body, no segment next to an account; the route and the status only | 7 to 14 days, as today |
| Backups | OVH backups (ADR-0028) | Hold at most 24 hours of counts each | As the backups, 6 months |

- No table ever holds an account id next to a segment or a bucket.
- Counts below k are still treated as personal data: that is why they live 24 hours only.
- No long-term profile ("usually free on Tuesdays at 18:00") is kept; owner question 5 asks whether one is wanted.

### 6. Abuse and false data

- **Sign-in required** for sending and reading; the rate limit `availability` allows 20 events per account and hour.
  Above it the server answers `429` and counts nothing.
- **One account cannot make a street available**: k distinct accounts are needed, and the ledger counts each
  account once per segment and 30 minutes.
- **New accounts do not count** for 7 days, so a batch of fresh Google accounts cannot reach k at once.
- **Plausibility on the phone**: only T9-confirmed transitions, an accurate fix, a fresh hand-saved car. The server
  cannot check the position, by design, and does not join the event to the parking session.
- **The answer is a hint**: the map shows "A spot was freed here recently, not guaranteed". It never changes the
  spot check verdict, never makes a street FREE, and fades after 20 minutes.
- **Watching a driver**: thresholds, 10-minute publication and the 50-account activation stop a reader from seeing
  one departure. The read route uses the `data` rate limit and the same box cap as `/zones`.
- **Kill switches**: `Availability:Enabled` (server, stops receiving and publishing) and `availability` in
  `GET /client-config` (the phone stops sending and hides the layer).

### 7. API shape

| Route (`/api/v1`) | Caller | Answer |
| --- | --- | --- |
| `POST /availability/events` | Signed-in driver with consent, rate limit `availability` | Body `{"kind", "segment"}`; `202` without a body, also when the event is not counted (ledger, young account); `400` for an unknown kind or segment; `403` without consent; `429`; `503` when the feature is off |
| `GET /availability?bbox=` | Signed-in user, rate limit `data` | `{"asOf": "<bucket boundary>", "enabledAreas": ["<area>"], "available": ["<segment_key>"]}`; a segment of an enabled area that is not listed is not available; `Cache-Control: private, max-age=60`, strong `ETag` per boundary, `304` |

The answer holds no count, no time finer than the bucket boundary, no account and no vehicle. The phone shows the
layer on the map and may rank the free-spot search with it; texts come from resources in the three languages.

### 8. Order of work

1. T9 delivers the state model and the measured accuracy the owner agrees with (R3, R8). Nothing below starts
   before.
1. Owner answers to the open questions; this ADR moves to Accepted.
1. DPIA screening and the privacy notice text, reviewed.
1. Server: segments job and key stability check, `segment` in `/zones`, counts table, ledger, publication, routes,
   consent fields, clean-up job, kill switch off.
1. Phone: opt-in switch and sheet, sending rules of section 2, map layer, free-spot ranking; emulator scenarios.
1. Release with the switch off; publish the notice; then the owner switches `Availability:Enabled` on.

## Consequences

### Positive

- Drivers get a hint where a spot was freed, built from data the app already detects.
- Only a state per segment leaves the server; no car, account, position or time finer than 10 minutes.
- No table links an account to a street or a time; counts live 24 hours.
- Consent, a recorded notice version and a server-side check keep contributions lawful and switchable.
- Kill switches on both sides let the owner stop it without a release.

### Negative

- With few users the layer stays empty: k = 3 in 30 minutes on one segment, plus 50 opted-in accounts, will rarely
  be met at first. The feature may show nothing for a long time.
- A 10-minute publication and a 30-minute window make the hint late; a freed spot is often taken within minutes.
- At receipt the server sees the account and the segment together, and it already holds the parked position.
  An operator with full access could correlate request times; the design limits this (no stored link, random delay)
  but does not prevent it. Option 5 would.
- New moving parts: a segment job, two tables, an in-memory ledger lost at restart, a publication cycle on one
  instance only, more texts in three languages.
- The privacy notice, the Play data safety form and a DPIA screening must change before release.
- Detection errors that pass T9 still produce false counts; thresholds dampen them but do not remove them.

## Alternatives considered

- **No feature** (option 1). Rejected for now: R8 and R9 ask that the design start; the owner may still choose it in
  answer to the open questions, and it remains the default until then.
- **On-device only** (option 3). Rejected: one phone sees only its own departures, so it cannot know where others
  left; it would also need a history on the phone, which R1 forbids.
- **Raw events with positions and times** (option 4). Rejected: an exact trace on the server, against R9's intent,
  with a retention problem and no benefit over segment keys.
- **Unlinkable contribution tokens** (option 5). Rejected for this step: blind signatures, token issuance and
  double-spend checks are a large build for a few users, while the server already holds the parked position. It can
  be reopened if the user base grows.
- **Cells of a fixed grid instead of street segments.** Rejected: a cell mixes streets and private car parks, and the
  map and the free-spot search already work per street.
- **Publishing counts or a probability.** Rejected by R9: only available or not available.
- **Legitimate interest as the basis.** Rejected: location data that the driver's own service does not need; the
  driver would not expect it without being asked.

## Open questions for the owner

1. Thresholds: k = 3 distinct drivers in 30 minutes, and 50 opted-in accounts before anything is published?
1. Freshness: 10-minute buckets, a 30-minute window and a state that fades 20 minutes after the last departure?
1. Reading: may every signed-in driver read the layer, or only those who share?
1. Hand-saved cars: may they count as `Parked`, with the fresh-fix rule of section 2?
1. History: no long-term profile per street and hour, as proposed, or one kept above k for a longer period?
1. New accounts: wait 7 days before an account counts?
1. Display: a map layer and a ranking in the free-spot search, or the map layer only?
1. Inside the server: is the limit of section 6 (no stored link, but the account is seen at receipt) acceptable, or
   should option 5 be built first?

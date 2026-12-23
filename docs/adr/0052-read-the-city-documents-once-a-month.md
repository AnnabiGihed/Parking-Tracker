# ADR-0052: Read the City documents once a month

- Status: Accepted
- Date: 2026-12-23
- Deciders: Gihed Annabi
- Supersedes: ADR-0047; ADR-0043 (in part: the daily schedule of `refresh:city-sectors`)

## Context

Two jobs on the server download the sector documents of the City of Brussels. `check:city-documents` read eleven
documents every 6 hours, and `refresh:city-sectors` read ten of them every night: about 54 downloads a day, of documents
that change a few times a year. Since 17 December 2026 the City's site accepts no connection from the server. We do not
know why; the number of requests may be a reason. We asked the City for access and have no answer.

ADR-0047 trusts the last succeeded check for 14 days. That limit cannot stay with a check that runs once a month.

No other official source publishes the resident sectors of the City. The sector areas of parking.brussels leave the City
out, and its open data portal has no such dataset.

Options considered:

1. Keep the schedules and wait for the City.
1. Read the documents once a month.
1. Read the documents once a month, and move the server to another IP address.

## Decision

We read the City documents once a month and trust the last succeeded check for 45 days.

- `refresh:city-sectors` runs on the 1st at 04:30 and `check:city-documents` on the 1st at 06:20, Brussels time. The
  sectors come first, so that a changed document meets rebuilt sectors.
- Each job keeps its two retries, on a transient failure only.
- 45 days are the month and two weeks. In those two weeks a person can act on a failed check, with "Run now" in the
  admin app, before the City answers stop.
- The admin alerts list the latest failed run of each area and job until it succeeds, for 45 days at most. They listed
  it for 24 hours, too short for a monthly job.
- A check that finds a changed document still stops the City answers until the sectors are rebuilt.
- After 45 days without a succeeded check, the API answers `503` and the phone answers CAN'T VERIFY.
- A migration changes the stored schedules, but only where they still hold the former default.

## Consequences

### Positive

- The City's site gets 21 requests a month instead of about 1,600.
- The City answers of December 2026 continue until 30 January 2027 without a succeeded check, instead of 30 December.

### Negative

- A changed document stays unnoticed for up to a month, and up to 45 days when the check fails. The app can then give a
  wrong answer, FREE included, in the affected streets.
- One failed monthly run needs a person: the next run comes after the 45 days have passed.
- A failed rebuild followed by a succeeded check stops the City answers when a document changed, until a person runs the
  rebuild again.
- Fewer requests do not lift the City's refusal. Only the City can.

## Alternatives considered

- **Keep the schedules** - rejected. The requests are out of proportion to how often the documents change.
- **Another IP address** - rejected. It works around what may be a deliberate refusal, and the next address can be
  refused as well.

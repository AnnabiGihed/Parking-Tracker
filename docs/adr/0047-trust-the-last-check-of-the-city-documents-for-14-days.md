# ADR-0047: Trust the last check of the City documents for 14 days

- Status: Superseded by ADR-0052
- Date: 2026-12-19
- Deciders: Gihed Annabi
- Supersedes: ADR-0011 (in part: the maximum age of the City documents)

## Context

The street lists of the City of Brussels sectors come from ten PDF documents on the City's website. A job on the server
checks every 6 hours that they are unchanged. ADR-0011 set the maximum age of that check to 7 hours, so two failed
checks in a row stop every answer in the City.

The last succeeded check was on 16 December 2026. Every check since then has failed: the City's site accepts no
connection from the server, while it answers from another network and the server reaches the other sources. The app has
answered "Can't check right now" in the City sectors since 17 December. The repair depends on the City.

The documents change rarely, and reference data built from the same documents has no practical maximum age (ADR-0043).

Options considered:

1. Keep 7 hours and wait for the City.
1. Trust the last succeeded check for 14 days.
1. Stop checking the documents.
1. Check the documents from another network.

## Decision

We trust the last succeeded check of the City documents for 14 days, measured from the moment of that check.

- The job keeps its schedule of every 6 hours and its two retries, so a succeeded check is at most 6 hours away once
  the site answers again.
- A check that finds a changed document still stops the City answers at once; only a check that cannot be made is
  tolerated.
- After 14 days without a succeeded check the rule of ADR-0011 applies: the API answers `503` and the phone answers
  CAN'T VERIFY.
- The other maximum ages of ADR-0011 do not change.

## Consequences

### Positive

- The City answers come back without a new app version, because the phone reads the maximum ages from
  `GET /client-config`.
- A short outage of the City's site no longer stops the answers of a whole municipality.

### Negative

- A document that changes while the site cannot be reached stays unnoticed for up to 14 days, and the app can then
  give a wrong answer, FREE included, in the affected streets.
- The admin page shows the source as fresh while its checks fail. The alert "run failed" remains the signal to act on.
- For the outage of December 2026 the answers stop again on 30 December unless a check succeeds first.

## Alternatives considered

- **Keep 7 hours and wait** - rejected. The City stays without answers for an unknown time, for a change that is
  unlikely.
- **Stop checking** - rejected. A changed document would never be noticed, and the street lists would be wrong without
  a limit.
- **Check from another network** - rejected for now. It works around what may be a deliberate refusal by the City; the
  server's access is to be settled with the City first.

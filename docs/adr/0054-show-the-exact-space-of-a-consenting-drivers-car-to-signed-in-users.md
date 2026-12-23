# ADR-0054: Show the exact space of a consenting driver's car to signed-in users

- Status: Accepted
- Date: 2026-12-23
- Deciders: Gihed Annabi
- Supersedes: ADR-0045 (in part: that an exact position never leaves the server and that nothing is shown below three
  drivers, for drivers who give the separate consent described here)
- Related: ADR-0009, ADR-0033, ADR-0039, ADR-0043; owner rules R8 and R9 (`docs/plans/owner-rules-work-plan.md`)

## Context

ADR-0045 shares spot availability as counts per street segment. A segment appears only after three drivers left it
within 30 minutes, and only when 50 accounts share. The map therefore stays empty, and it never says which space is
taken.

On 2026-12-23 the owner changed the aim: the white points of the parking spaces turn red when a car stands there, and
every signed-in user sees it, also when a single driver shares. That contradicts rule R9 ("only available or not") and
the thresholds of ADR-0045.

Forces:

- **GPS cannot tell the space.** A phone is off by several metres. The median distance between neighbouring
  parking.brussels spaces is 5.2 m, and one in ten is closer than 3.2 m.
- **One driver is enough to be recognised.** Someone who knows where a person parks sees when that car leaves.
- **Few cars are known.** The app knows only the cars of drivers who share. A space without a car in the app is not a
  free space (ADR-0009).
- **Departures can be missed**: a phone that is off, or without a connection, reports nothing.
- **The parked car is already on the server**, encrypted and per account (ADR-0043).

Options considered:

1. Keep only the counts of ADR-0045.
1. Colour the space that is nearest to the GPS position, without asking.
1. Let the driver confirm the space, and show confirmed spaces of drivers who gave a separate consent.
1. Option 3, with the account stored next to the space.

## Decision

We adopt option 3.

1. **The driver confirms the space.** The app proposes the nearest spaces and the driver taps one. A space that was not
   confirmed is never shown to others, however accurate the GPS was.
1. **The consent is separate and off by default.** `account_preferences` keeps the consent, its day and the version of
   the privacy notice, apart from the consent of ADR-0045, which promises anonymity. Nobody is moved over. The app
   shows what others can see every time the switch is turned on.
1. **The switch needs the parking alerts.** Without them the app does not notice a departure. Switching the alerts off
   withdraws the consent.
1. **The server decides.** Saving the parked car takes the space when the feature is on, the account consents, the
   space is confirmed and a published space lies within 1 m. The position that is stored is the published one. In every
   other case the car is saved and nothing is shown.
1. **The table holds no account.** `occupied_spaces` holds a random number, the position and an end time. The random
   number is also kept inside the encrypted parked car of the account, never sent to a phone and never accepted from
   one. An account holds at most one space.
1. **A space ends** when the car is cleared or replaced, the consent is withdrawn, the driver signs out or the account is
   erased. It ends at the latest 72 hours after the last save of the car, rounded up to the hour, so that the end does
   not tell the minute of parking. The app saves the car again when its timer changes, so that starts the 72 hours again,
   and it also shows a car whose space was confirmed before the consent.
1. **Signed-in users read positions only**: `GET /api/v1/occupied-spaces?bbox=` answers no account, time, end or count.
   Two cars in one space are one point. An account may take a new space at most 10 times an hour.
1. **White means "no information".** The legend says so, and no text calls a white point free.
1. **`OccupiedSpaces:Enabled` is the kill switch**: off, no space is taken and the read is empty. The app then hides the
   points; it shows the consent switch only to an account whose consent is on.

ADR-0045 stays in force for the anonymous counts: its thresholds, its consent and its table do not change.

## Consequences

### Positive

- The map shows exactly which space is taken, from the first driver who shares.
- A copy of the `occupied_spaces` table alone, or a backup without the key, does not tell whose car is where.
- The driver's confirmation removes the GPS error instead of hiding it.

### Negative

- **Any signed-in user can see when a consenting driver's car leaves its space.** With few users, or in front of a
  house, that can point to a person. Consent and the plain sheet inform the driver; they do not remove the risk.
- A reader who asks again every minute can build a history of the points. The rate limit slows this down but does not
  prevent it.
- A missed departure leaves a space red for up to 72 hours, or until the next parking.
- The server, with the database and the encryption key, can link a space to an account. Someone with direct access to the
  running database, or to a copy of its files, can do so without the key: PostgreSQL marks both rows with the same
  transaction number, because they are saved together. The backups are logical dumps and do not hold that number.
- Without a connection the phone cannot tell the server about a sign-out or a withdrawal; the space then stays until its
  end.
- The driver must tap once per parking. Drivers who do not tap contribute nothing.
- Streets without marked spaces in the parking.brussels data cannot be coloured.
- The locks that keep one space per account live in the memory of the API, so the API stays on one instance.

## Alternatives considered

- **Only the counts of ADR-0045** (option 1). Rejected by the owner: they never show a space and need many drivers.
- **The nearest space from GPS alone** (option 2). Rejected: it would often colour the neighbouring space, and show it as
  a fact.
- **The account next to the space** (option 4). Rejected: any copy of the table would be a map of who parks where.
- **A minimum number of drivers before a space is shown.** Rejected by the owner: a single driver's car must show.
- **Showing the spaces to sharing drivers only.** Rejected by the owner: every signed-in user sees them.
- **24 hours instead of 72.** Rejected: the car of a resident who does not drive every day would turn white while it is
  still there.

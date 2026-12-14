# ADR-0046: Tell the user's car from other vehicles by the trip origin, and keep detection diagnostics in memory

- Status: Proposed
- Date: 2026-12-12
- Deciders: Gihed Annabi
- Related: ADR-0033 (detection), ADR-0043 (data on the server, R1 and R13), ADR-0044 (texts), ADR-0045 (spot
  availability, which needs this accuracy), owner rules R3, R8, R9 and R13
  (`docs/plans/owner-rules-work-plan.md`, track T9; design in `docs/plans/t9-detection-design.md`)

## Context

T3 ends the parked state when the phone goes at vehicle speed, or far from the car, after an in-vehicle transition
(`CarDeparture`). ADR-0033 accepted one limit: a bus or the car of someone else counts as a vehicle too. In practice
the user boards a bus far from the car, the rule fires, and the app says "You drove away" while the car stands where it
was. A stop at the end of that ride could also be reported as a new parking.

R3 and R8 ask for a state model and measured accuracy before spot availability (ADR-0045) can rely on detection. The
owner needs to see what the detector decides while testing on real trips, without a position leaving the phone (R9) and
without driver data kept on it (R1, R13).

Forces:

- Android has no "bus" activity; the signals are activity transitions, fused fixes, the saved car and the trip origin.
- Brussels car traffic stops often, so stops, speed profile and fix gaps do not separate a bus from a car yet.
- The detector is pure and parity-tested (ADR-0019); a second state machine would drift from it.
- Thresholds are algorithm parameters, not data; an offline cold start must behave like an online one (ADR-0043).

## Decision

### 1. The state is derived, not stored

A pure `MobilityStateRule.Decide(MobilityFacts)` in the Domain derives a `MobilityState` (`Unknown`, `Walking`,
`Starting`, `Driving`, `Riding`, `Parked`) from what `ParkingDetector` already knows, whether a car is saved and the
`VehicleKind`. `ParkingWatcher` evaluates it after each fix, activity transition and 15 s look, and raises
`StateChanged(from, to, trigger)` when the value changes. The detector only gains two read-only properties,
`TripOrigin` and `HasTripAttempt`; none of its rules change.

### 2. The vehicle is told by the trip origin

A pure `VehicleKindRule.Classify(car, origin, enteredAt)` returns `Car` when the trip began within 150 m of the saved
car (less the accuracy of the origin fix), `Other` beyond that, and `Unknown` when no car is saved, the origin is later
than the in-vehicle transition (a late anchor) or the car was saved after it. `Unknown` is treated as the car, which is
the behaviour before this decision. The watcher reads the saved car at each look and latches the kind once per
in-vehicle transition.

For `Other`: the departure question is not put (no false "You drove away"), and a stop at the end of the ride is
acknowledged, so the cooldown applies, but saves nothing; the car saved before stays. This supersedes the passenger
limit that ADR-0033 accepted, in part: a passenger who boards where the car is not is recognised. A car moved by
someone else, a wrong saved position, a taxi taken with no car saved and a bus boarded within 150 m of the car are
still misread; the diagnostics show the decision.

### 3. Diagnostics are memory only

`DetectionDiagnostics`, an Application singleton, keeps a ring of the last 500 events: state changes, activity
transitions, mode changes, trip confirmed, the vehicle kind with the origin-to-car distance rounded to 10 m, parking
found, ride ended, departure suppressed and answered. Events hold codes and that rounded distance only: no position,
speed or accuracy. It records nothing while switched off, is emptied when switched off, and ends with the process. The
switch is on the diagnostics view that the Account tab opens and is not stored anywhere, not even in
`/me/preferences`: it is off after every start. Nothing is uploaded, so no server resource and no consent text are
needed, and the field-test results are kept on a paper or manual log sheet
(`docs/operations/detection-field-tests.md`).

### 4. Logs carry no position

`LogTripConfirmed` and `LogParkedFound` stop writing latitude and longitude; they write the accuracy. No log, event or
diagnostics line carries a coordinate.

### 5. Thresholds stay constants in the Domain

`StillFor`, `LeftCarAfter`, `WalkAwayDistance`, `MinimumStop`, `DepartureDistance`, `CarOriginRadius`, `TripDistance`,
`ActivityTripDrivingTime` and `Cooldown` stay constants, unit-tested on those values. A server value would make
detection differ with the network state, and every merge already ships an APK, so a tuning pull request reaches the
phone as fast as a configuration change, with its evidence in Git. These are algorithm parameters, not data, so R13
does not apply.

## Consequences

- The false "You drove away" of a bus boarded far from the car is gone; the ride no longer saves a parking.
- A driver whose first activity fix is more than 150 m from the saved car (a wrong saved position) is misread as
  `Other` until "I left" clears the car; the diagnostics show the reason.
- Recall and place accuracy are measured by hand in the field tests; the targets below need the owner's agreement.
- No schema, contract or permission changes. The Account tab gains one row; texts exist in English, French and Dutch.
- Left for later, with evidence from the field tests: stops per kilometre, the longest stop, the top speed and the fix
  gaps as extra bus signals; a Bluetooth link to the car (a new permission and an ADR).

## Accuracy targets proposed for the owner

| Measure | Definition | Target |
| --- | --- | --- |
| Recall | Correct reports / real parkings | At least 95 % |
| False alarms | Reports with no parking (rides, jams) | At most 1 per week |
| Place | Correct reports within 30 m of the car | At least 90 % |
| Delay | Exit to report | Median 3 min or less, 95th percentile 6 min |
| Departures | "You drove away" correct; none during a ride | At least 95 %, zero false |

Minimum sample: 30 real parkings and 5 transit rides over 14 consecutive days.

## Alternatives considered

- **Upload labelled trips to the server.** Rejected by the owner: behavioural data on the server for a measure that a
  log sheet gives; no consent flow to build.
- **Persist the switch in `/me/preferences`.** Not needed: diagnostics are used during a field test, and an off switch
  after a restart is the safe default.
- **Server-side thresholds.** Rejected: see decision 5.
- **A second state machine in the watcher.** Rejected: it would duplicate the detector.

## Open for the owner before the merge

Accept this ADR (status `Accepted`), accept or change the accuracy targets above, and confirm the reading of R13 in
decision 5.

# T9 detection accuracy: design

Proposed (owner defaults of 2026-12-12 applied). T9 of [the work plan](./owner-rules-work-plan.md) (R3, R8);
Pivot.Framework; builds on ADR-0033, 0043, 0044.

## 1. State model

The state is derived, not stored: a pure `MobilityStateRule.Decide(MobilityFacts)` in
`Domain/Features/ParkingDetection/Services` reads what `ParkingDetector` already knows, whether a car is saved and the
vehicle kind of section 2. `ParkingWatcher` evaluates it after each fix, transition and 15 s look, and raises
`StateChanged(from, to, reason)` when the value changes. No second state machine duplicates the detector.

| State | Meaning | Derived when (first match wins) |
| --- | --- | --- |
| `Unknown` | No evidence since the service started (`Reset`) | No fix, no transition and no saved car |
| `Riding` | In a vehicle that is not the user's car | Trip confirmed and vehicle kind `Other` |
| `Driving` | In the user's car | Trip confirmed (`IsTripConfirmed`), kind `Car` or `Unknown` |
| `Starting` | A vehicle trip may be starting | `IsInVehicle`, or a trip attempt in progress (new `HasTripAttempt`) |
| `Parked` | The car is saved and the user is out of it | A saved car (`ISettingsStore.GetCarAsync`, an in-memory read since T7, taken at each 15 s look) |
| `Walking` | Not in a motor vehicle: walking, still or cycling | Otherwise |

The diagram shows the transitions and the input that triggers each one.

```mermaid
stateDiagram-v2
    [*] --> Unknown
    Unknown --> Walking: walking or still transition, slow fix
    Unknown --> Parked: saved car read
    Walking --> Starting: IN_VEHICLE enter, or 2 fixes above 2.5 m/s
    Parked --> Starting: IN_VEHICLE enter, or 2 fixes above 2.5 m/s
    Starting --> Driving: trip confirmed, kind Car or Unknown
    Starting --> Riding: trip confirmed, kind Other
    Starting --> Walking: exit before confirmation, 3 min gap, bicycle
    Starting --> Parked: same, with a saved car
    Driving --> Riding: kind becomes Other during the trip
    Driving --> Parked: GetParkedFix found, HandleParkedCommand saved the car
    Riding --> Walking: stop found, nothing saved
    Riding --> Parked: stop found, the car saved before stays
```

Mapping onto the code:

- `ParkingDetector` keeps every rule it has; it gains read-only `TripOrigin` (the trip anchor) and `HasTripAttempt`.
- `ParkingWatcher` holds the latched vehicle kind per trip (keyed by the in-vehicle transition) and the last state. It sends
  `HandleParkedCommand` and `HandleDroveAwayCommand` only when the kind is not `Other`. A stop at the end of a ride
  is acknowledged (`AcknowledgeParked`) so the cooldown applies, and recorded in the diagnostics; nothing is saved.
- `CarDeparture` stays as it is: the departure of `Parked` to `Driving` is still `HasLeft`. The watcher gate removes
  the false "You drove away" of a bus boarded far from the car.

## 2. Bus versus car

Available signals: activity transitions (`IN_VEHICLE`, `ON_BICYCLE`, `WALKING`, `RUNNING`, `STILL`), fused fixes
(position, speed, accuracy), the saved car and the trip origin. Android has no "bus" activity. A pure
`VehicleKindRule.Classify(car, origin, enteredAt)` returns `Car`, `Other` or `Unknown` with a reason code.

1. **Origin against the saved car (decides).** With a saved car and a known origin (a good fix at most 10 minutes
   before the `IN_VEHICLE` enter, ADR-0033 anchor): distance minus origin accuracy at most `CarOriginRadius` (150 m)
   gives `Car`, beyond it `Other`. A driver gets in at the car; a passenger boards where the car is not.
2. **No saved car, or an origin fixed only after the enter (late anchor):** `Unknown`, treated as `Car`, which is
   today's behaviour. The diagnostics count how often this happens; if often, a candidate change is one balanced fix
   on each `WALKING` or `STILL` enter, so that an origin exists.
3. **Recorded, not used yet:** stops per km (speed below 1 m/s for 10 s or more), longest stop, top speed, fix gaps
   (metro, tunnels), still time before the first movement. Brussels car traffic also stops often, so none of these
   decides until the field data shows a separation. Enabling one is a later pull request with the measured evidence.

Known limits: a car moved by someone else, or a wrong saved position, makes the next real drive `Other`; the
diagnostics show the reason and "I left" clears it. A taxi or a lift taken with no car saved still counts as `Car`.
A Bluetooth link to the car would be a real car signal; it needs a new permission and an ADR, and is out of scope.

## 3. Diagnostics

**Decision (owner, 2026-12-12): memory only, shown on a screen the owner turns on; nothing is uploaded.** The
server-side trials of the first draft (a `/me/detection-trials` resource, consent text, 60-day retention and labels) are
dropped. Field results are kept on a paper or manual log sheet (`docs/operations/detection-field-tests.md`).

- **In memory** (`DetectionDiagnostics`, Application singleton): a ring of the last 500 events: activity transitions,
  state changes, mode changes, trip confirmed, the vehicle kind with the origin-to-car distance, parking found, ride
  ended, departure suppressed and answered. Events hold codes and a distance rounded to 10 m; no coordinate, speed or
  accuracy is kept. It records nothing while switched off, is cleared when switched off, and ends with the process.
- **Switch:** the Account tab has a "Detection diagnostics" row that opens a pushed view with the switch, the state now
  and the events, newest first. The switch is not stored, not even in `/me/preferences` (R13 and the simplest option):
  it is off after every start. There is no `client-config` flag and no allow-list: the view shows no position and
  sends nothing.
- **Texts:** `ViewModels/Resources/DetectionDiagnosticsTexts.resx` with `.fr` and `.nl`. Domain and Application expose
  codes only (ADR-0044); the view model turns them into words.
- **Logs:** `LogTripConfirmed` and `LogParkedFound` stop writing latitude and longitude (accuracy instead).
  Diagnostics are never written to the log.
- **Not built:** the live distance check, the labels, the trip summaries and the `WaitingReason` code on the snapshot,
  which belonged to the upload design. The `ptTest` hooks inject transitions only, so the emulator scenario of a bus
  ride far from the car (it needs injected fixes) is left until a fix hook exists.

## 4. Thresholds

They stay constants in the Domain (`ParkingDetector`, `CarDeparture`, `ParkingModeRule`, new `VehicleKindRule`),
not server client-config. The detector is pure and unit-tested on these values (ADR-0019); an offline cold start
would run on built-in defaults anyway (ADR-0043), so a server value would make detection differ by network state;
every merge already ships an APK, so a tuning pull request reaches the phone as fast as a configuration change, with
its evidence in Git. These are algorithm parameters, not data, so R13 does not apply; the owner confirms this reading.
Field tuning targets: `StillFor`, `LeftCarAfter`, `WalkAwayDistance`, `MinimumStop`, `DepartureDistance`,
`CarOriginRadius`, `TripDistance`, `ActivityTripDrivingTime`, `Cooldown`.

## 5. Field-test protocol and measure

The protocol lives in `docs/operations/detection-field-tests.md`: 14 consecutive days of normal use on one app version
with diagnostics on, a log sheet filled at each trip, the scripted trips, a weekly review, and a threshold change as a
pull request that restarts the 14 days.

| Measure | Definition | Proposed target |
| --- | --- | --- |
| Recall | Correct reports / real parkings | At least 95 % |
| False alarms | Reports with no parking (rides, jams) | At most 1 per week |
| Place | Correct reports within 30 m of the car | At least 90 % |
| Delay | Exit to report | Median 3 min or less, 95th percentile 6 min |
| Departures | "You drove away" correct; none during a ride | At least 95 %, zero false |

Minimum sample: 30 real parkings and 5 transit rides. The owner computes the figures from the log sheet.

## 6. Delivery

One pull request: ADR-0046 (Proposed); Domain (`MobilityState`, `MobilityStateRule`, `VehicleKind`, `VehicleKindRule`,
detector properties) with unit tests; watcher state, gates and `DetectionDiagnostics` with unit tests; the diagnostics
view and its view model with texts in three languages; the protocol, `architecture-v2.md`, the work plan and the
changelog.

Left to the owner: the 14 days and the scripted scenarios, the log sheet, the weekly reviews, threshold pull requests,
enabling any recorded cue of section 2 if the data supports it, and accepting ADR-0046 and the measure.

## 7. ADR

Yes: ADR-0046, "Tell the user's car from other vehicles by the trip origin, and keep detection diagnostics in memory".
It supersedes ADR-0033 in part (its accepted passenger limit). Status Proposed; the owner accepts it and the targets
of section 5 before the merge.

Decided by the owner on 2026-12-12: diagnostics in memory only with no upload, thresholds as Domain constants, and the
ADR as Proposed. Still open: the targets of section 5 and the R13 reading of section 4.

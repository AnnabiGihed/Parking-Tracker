# ADR-0033: Detect parking from activity transitions and a confirmed drive, with GPS only while driving

- Status: Proposed
- Date: 2026-11-27
- Deciders: Gihed Annabi
- Supersedes in part: ADR-0002

## Context

ADR-0002 runs the parking alerts in a location foreground service that asks for high-accuracy fused locations every
second, all day, while the alerts are on, and feeds every fix to the pure `ParkingDetector`. On real phones this has
two faults.

- **False parkings.** `ParkingDetector` marks "drove" from one fix at 5.5 m/s or more, and derives the speed from
  distance over time when the device gives none. Indoors, a 30 m jump in 1 s reads as 30 m/s, so a phone on a desk
  "drives" and, two minutes later, "parks": the car position is overwritten and an alert is posted. After the
  acknowledgement the next jump arms it again. The walk-away rule (no faster than walking for 3 minutes after a 20 s
  stop) also matches a traffic jam.
- **Battery.** GPS at 1 Hz with a 5 m minimum distance and a 15 s check loop run all day, whether the car moves or not.

Forces:

- Android 10 to 15 on the owner's phone and on the few users' phones; target SDK 36, minimum SDK 24
  (`ParkingTracker.App.csproj`). Google Play services are present (ADR-0002).
- Android throttles location for background apps; only a foreground service of type `location`, started while the
  app holds background location, keeps receiving fixes when the app is off screen.
- Google Play services offer the Activity Transition API (`IN_VEHICLE`, `ON_BICYCLE`, `WALKING`, `RUNNING` and `STILL`
  enter and exit), computed from the motion sensors at low power and also available underground. On Android 10+ it
  needs the runtime permission "Physical activity" (`android.permission.ACTIVITY_RECOGNITION`). The binding
  `Xamarin.GooglePlayServices.Location` 121.4.0.1 exposes `ActivityRecognition.GetClient`,
  `RequestActivityTransitionUpdates` and `RemoveActivityTransitionUpdates` (each returns an `Android.Gms.Tasks.Task`,
  with no `...Async` wrapper), `ActivityTransitionRequest`, `ActivityTransition.Builder`, `ActivityTransitionResult`
  (`HasResult`, `ExtractResult`, `TransitionEvents`) and `ActivityTransitionEvent` (`ActivityType`, `TransitionType`,
  `ElapsedRealTimeNanos`). Transition events arrive late (tens of seconds to minutes) and in batches.
- Brussels has long road tunnels and underground car parks: GPS disappears for minutes, both while driving and once
  parked.
- On 2026-11-27 the owner chose to ask for "Physical activity" and to fall back to low-power location when it is
  refused.

Options considered:

1. Keep GPS on all day and harden only the detector thresholds.
1. GPS only while driving, woken by activity transitions, with a low-power location fallback when the activity
   permission is refused; the detector requires a confirmed drive and good fixes.
1. Activity recognition only, with no GPS while driving; the parking position from one fix at the moment of parking.
1. Geofence or significant-motion wake-ups without activity recognition.

## Decision

We use option 2. The detector stays a pure, clock-free domain service (ADR-0019); the Android host decides when GPS
runs and passes both fixes and activity transitions to it.

### Session modes (`BackgroundLocationSession`)

- **Idle with the activity permission.** No location request. The session registers the activity transitions listed
  below. `IN_VEHICLE` enter switches to Active.
- **Idle without the activity permission** (refused, revoked, or the registration failed). A balanced-power request
  every 60 s with a 100 m minimum distance. Two fixes within 3 minutes switch to Active when their distance minus the
  sum of their accuracies is 250 m or more, so a cell-tower jump does not count.
- **Active.** High accuracy, 2 s interval, no minimum distance, so a parked phone keeps producing fixes that prove it is
  still and that wake the process. The detector is evaluated on every fix and every transition, and by the 15 s loop.
- **Active to Idle** after a parking is reported, or after 10 minutes without driving evidence (a driving fix or an
  in-vehicle transition, so also 10 minutes after the exit). While an `IN_VEHICLE` enter has no matching exit, the
  session stays Active, so a long jam does not switch GPS off before the parking; a state with no driving evidence for
  30 minutes stops counting, so that a missed exit cannot keep the GPS on. The rule is the pure `ParkingModeRule`; the
  watcher answers `DecideMode`. The last known position is handed to the watcher when Active starts, so the trip anchor
  exists.
- A mode change re-requests updates with the same callback, which replaces the previous request.
- The foreground service, its type `location` and its low-importance notice stay as in ADR-0002 in both modes. The
  service keeps the process alive, and Active can start GPS from the background without a new foreground start.

### Activity transitions (Android host)

- Registered transitions: `IN_VEHICLE` enter and exit, `ON_BICYCLE` enter, `WALKING` enter, `RUNNING` enter and
  `STILL` enter. `ON_FOOT` is not a supported transition activity, so walking is `WALKING` or `RUNNING`.
- The `PendingIntent` targets the receiver class explicitly, with a fixed request code and `FLAG_UPDATE_CURRENT`, plus
  `FLAG_MUTABLE` on Android 12+. Google Play services add the result to the intent, so an immutable intent arrives
  without it, and Android 14+ rejects a mutable intent that is implicit.
- The receiver is declared by attribute, not exported, with no intent filter. It reads
  `ActivityTransitionResult.HasResult` and `ExtractResult`, converts each `ElapsedRealTimeNanos` to the session's time
  base, and passes the events to `ParkingWatcher`. When no session runs (the process was restarted), it asks
  `IParkingAlertCoordinator.ApplyAsync` to start the service under `GoAsync`; an activity transition is one of the
  Android 12 exemptions for starting a foreground service from the background.
- The session registers the transitions each time it starts and removes them when it ends, awaiting the Play services
  task through `AsAsync()` from `Xamarin.GooglePlayServices.Tasks`. A registration does not survive a reboot or an app
  update: `BootReceiver` already starts the service after a boot, and it also handles `MY_PACKAGE_REPLACED`.
  A `SecurityException` or an `ApiException` on registration falls back to Idle without the activity permission.

### Activity permission

- The manifest declares `android.permission.ACTIVITY_RECOGNITION` and, for Android 9 and earlier, the install-time
  `com.google.android.gms.permission.ACTIVITY_RECOGNITION` (with `maxSdkVersion` 28).
- MAUI Essentials has no permission for it, so the App project adds a `Permissions.BasePlatformPermission` subclass,
  behind a new Application port next to `ILocationPermissions`, so that the view models stay platform-free.
- The app asks when the user switches parking alerts on (`CarViewModel.SetAlertsAsync`), after the notification
  permission and before `ApplyAsync`; not in the location banner or the welcome dialog, which serve the spot check.
  A refusal is not an error: the alerts still run, a message tells that "Physical activity" can be allowed in the app
  settings for less battery use, and the app never asks again by itself (Android hides the dialog after two refusals
  anyway). `ShouldRunAsync` does not
  require the permission. The session reads the grant at each start.

### Detection rules (`ParkingDetector`)

- **Time.** Fixes and transitions use one time base: the elapsed-realtime clock, converted once to UTC. A fix older
  than 30 s when it arrives (a cached fix) is ignored by `ParkingWatcher.Observe`; the last known position is passed
  through `ObserveCached`, only to tell where a trip began.
- **Good fix.** Accuracy 25 m or better. A derived speed is computed only between a fix and the newest earlier good fix
  that is 10 s back, or 50 m away and at least 3 s back, and at most 30 s back, from their distance less the larger of
  the two accuracies, so that the scatter of a parked phone is no movement and a drive at 30 km/h still derives driving
  speed. A vehicle moves faster than walking pace for two fixes in a row; one fast reading (the fused provider derives a
  speed from the scatter) does not restart the still time.
  A speed above 55 m/s is a glitch and is ignored. A gap without good fixes is never treated as stillness.
- **Confirmed trip**, with activity: an `IN_VEHICLE` enter, then a good fix 300 m or more from the trip anchor, the
  last known position at or before that enter (else the first good fix). Without activity: 30 s of driving-speed time
  (the sum of the intervals between consecutive driving fixes of 5 s or less; a longer interval counts nothing, so
  scattered readings of a jittering position never add up) and 300 m from the first driving fix. An `ON_BICYCLE` enter
  cancels the trip and blocks driving evidence until another activity is entered.
- **Parked**, only after a confirmed trip, with driving evidence less than 20 minutes old and no report in the last 10
  minutes:
  - activity path: a `WALKING` or `RUNNING` enter after an `IN_VEHICLE` exit or after a car stop of 20 s or more. An
    `IN_VEHICLE` exit or a `STILL` enter alone never reports: both happen at long red lights and in jams;
  - still path: 3 minutes within 25 m of the still anchor, with at least one good fix in each minute;
  - walk-away path: a car stop of 20 s or more, then 3 minutes at walking pace or slower and 40 m or more from it;
  - the still and walk-away paths are blocked while an `IN_VEHICLE` enter has no exit.
- **Reported position:** the car stop when known, else the still anchor, else the last good fix of the trip (an
  underground car park found through the activity path).
- After a report the trip and the car stop are cleared; another report needs a new confirmed trip and, from the report,
  10 minutes (the cooldown). `AcknowledgeParked` therefore takes the current time.
- The parked alert uses one fixed notification id, so a new alert replaces the previous one.
- A report ends the "in a vehicle" state and ignores transitions that happened before it, so a missed or late exit
  cannot block the next parking or keep the GPS on. The cooldown survives a restart of the service, not of the process.
- The low-power wake-up compares the newest fix with every low-power fix of the last 3 minutes, not only with the
  previous one: at driving speed neighbours are about 100 m apart and never show 250 m (found on the emulator).
- A Debug build logs to logcat under the tag `ParkingTracker` (mode changes with the reason, wake-up decisions, trip
  confirmation, each look with what the detector waits for, each parking found); the test hooks `injectTransition` and
  `parkingState` of a build with `-p:EnableTestHooks=true` inject a transition and dump the detector state.
- A failed mode change is tried again after 30 seconds, up to three times. A cached last-known position is the trip
  start only when it is at most 10 minutes older than the in-vehicle transition.
- A user who has alerts on by default and was never asked is asked once for "Physical activity" when the app is on
  screen and the alerts run (`ActivityPermissionPrompter`); the grant is read when the service next starts.
- The still radius is 25 m for both the still path and the car stop (the earlier 15 m radius of the car stop is gone),
  and the loop of the watcher no longer cancels a command that is on its way when the session goes back to Idle.

### Tests

- Domain unit tests: sitting still with jitter (30 to 60 m jumps, no device speed); a cached old fix; walking; a short
  trip with an `IN_VEHICLE` enter and 500 m; drive then park on each path; a 60 to 90 s red light; jam creep; a
  4-minute GPS gap while driving (tunnel) with no report; an underground car park (GPS lost, then `WALKING` enter);
  `IN_VEHICLE` exit alone; late and out-of-order transitions; a bicycle; no repeat after a report.
- Host checks on the developer PC (ADR-0027): mode switches and the permission flow on Android 10 and 14 or later,
  with a debug-only test hook that injects transitions, since the emulator produces none. The hook is not built yet.

This supersedes in part ADR-0002: its "about 1 s interval, 5 m minimum distance" high-accuracy request for as long as
the alerts are on. The foreground service, the notifications and the permission ports of ADR-0002 remain. When this
ADR is accepted, ADR-0002 gets a note pointing here.

## Consequences

### Positive

- With the activity permission, GPS runs only while driving and for a few minutes after; a phone that does not move
  uses no location at all.
- A still phone indoors no longer produces a parking: a trip needs good fixes and 300 m, or an in-vehicle transition.
- Underground car parks are detected through the walking transition, and tunnels no longer look like a parking.
- Short trips are detected with the activity permission, because the trip is anchored before GPS starts.
- The rules stay in a pure domain class with explicit times, so every case above is a unit test.

### Negative

- The fallback without the activity permission may miss a drive of only a few minutes: its low-power fixes come about every
  minute with an accuracy of 100 m or worse, so the 250 m wake-up needs a minute or two, and the trip anchor is late.
- A new runtime permission, a receiver, a `PendingIntent` and a second location mode: more Android code that only the
  developer PC can run, and transitions that the emulator cannot produce.
- Transitions arrive late: an alert can come one or two minutes after the driver walks away.
- Without the activity permission, trips shorter than about 2 to 3 minutes are missed, because balanced fixes need
  time to show the movement, and a stop of more than 3 minutes (a fuel station, a level crossing) can still report.
- A passenger in a bus, tram or taxi who gets off and walks looks like a driver who parked: the saved car position is
  overwritten. Nothing short of a car signal (for example a Bluetooth connection) tells them apart; this is accepted
  for now.
- Detection depends more on Google Play services; a phone without them has no transitions and uses the fallback.

## Alternatives considered

- **Harden the thresholds, keep GPS on all day** - rejected. It addresses the false parkings but not the battery,
  which was the other half of the complaint.
- **Activity recognition only** - rejected. A position taken at the moment of the walking transition is late and often
  inaccurate; the car stop needs the fixes of the last minutes of the drive.
- **Geofence or significant-motion wake-ups** - rejected. A geofence exit around the last position is coarse (hundreds
  of metres, minutes late) and still needs GPS to find the stop; the significant-motion sensor cannot tell walking from
  driving.
- **Stop the foreground service in Idle and start it on an `IN_VEHICLE` enter** - rejected for now. It would remove
  the permanent notice, but phone makers that kill background processes would then also drop the drives, and a late
  start loses the beginning of the trip.

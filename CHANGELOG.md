# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog 1.1.0](https://keepachangelog.com/en/1.1.0/), and this project adheres to
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

Releases 1.0.1 to 1.0.11 (the Capacitor app) are listed on the
[GitHub Releases page](https://github.com/AnnabiGihed/Parking-Tracker/releases); this file starts with the .NET app.

## [Unreleased]

### Breaking changes

- An app older than `1.0.330` must be updated from 31 December 2026: `GET /client-config` answers this minimum from
  that day (UTC) and `1.0.203` until then. The shared car needs it, because an older app doesn't know sharing (T23).

### Added

- "Copy plate" next to the payment buttons copies the plate of your vehicle, or of your card when the vehicle has none.
  Without a saved plate the button isn't shown (T24).
- When you come back after opening a payment app, the app offers the parking timer. It never starts by itself: you pick
  the length and start it (T24).

### Changed

- The payment buttons open the EasyPark or Seety app itself when it is installed, and otherwise its store page or
  website. A message says so when nothing can be opened (T24).

### Removed

- The 4411 payment button, because 4411 is moving its users to EasyPark city by city (T24).

## [1.0.330] - 2026-12-29

This section covers every release after 1.0.21, up to and including 1.0.330.

### Breaking changes

- The data source modes `Upstream` and `ApiWithUpstreamFallback` are removed (ADR-0043, follow-up A). Every phone reads
  the API, and `GET /api/v1/client-config` always answers `dataSourceMode: "Api"`. A deployment that still sets
  `ClientConfig:DataSourceMode` or `ClientConfig:OwnerDataSourceMode` keeps starting: the server ignores the value and
  logs a warning, and the runbook ("Client configuration: removed data source mode settings") says to delete it.
  The setting is gone from `appsettings.json` and `appsettings.Production.json`.
- `GET /api/v1/client-config` keeps the fields `dataSourceMode` (always `Api`) and `accountResources` (always `true`)
  only for earlier app versions; the current app ignores both. The shape of the answer is unchanged, and the OpenAPI
  description says so.
- Signing in is now required (stage S9, pull request 2). A phone that has version 1.0.x shows the sign-in screen after
  the upgrade; the places, vehicle, card, car and timer on the phone are kept and are still there after signing in.
  Without a Google account or Google Play services the app cannot be used. The "Sign in" entry of the account sheet and
  the "Developer build" line are gone.
- A request that the server refuses with `401` after a token refresh now ends the session (the tokens are deleted and
  the sign-in screen is shown), where it used to keep them.
- With the data source mode `ApiWithUpstreamFallback`, the worst case before an answer from upstream is the 12 s
  timeout of the API call plus the upstream decision. The default mode is still `Upstream`.
- Every account reads the parking data from the API (ADR-0043, step 7): `ClientConfig:DataSourceMode` and
  `ClientConfig:OwnerDataSourceMode` are `Api` in production. The upstream fallback stays in the app, dormant, and comes
  back by setting `dataSourceMode` again. While the server is down every phone answers CAN'T VERIFY.
- A phone older than the release of this change is locked out of the app from 2026-12-25: the minimum app version of
  `GET /client-config` becomes `1.0.203` on that day (`1.0.0` until then, so a phone has a week to update).

### Added

- The shared car for the second person and in detection (T20): their phone asks the server whether the car may stand
  there and shows "could not check" without an answer. While a car is shared, a phone saves or clears it by itself only
  after a trip that started at the car, asks "Did you park the shared car?" when it cannot tell, and says nothing about
  a stop the other phone already saved. A phone that does not yet know its side behaves as without sharing, except that
  a place only its own card makes free is not announced as free. What it saves, times or clears then never reaches
  another person's car, and a lost car or timer is reported.
- Sharing a car in the app (T20): Account gets the section "Shared car" to show a code, enter one and stop sharing,
  with a confirmation that says what the other person can see and do. The Car tab shows "Shared car", and the switch
  for the exact parking space says it is paused. Joining, leaving and the end of a share replace the second person's
  reminders, and a change that had not reached the server by then is reported as not saved. The section appears only
  when the server offers sharing or a share is known to the running app.
- Server side of the shared car (T20): the endpoints `GET` and `DELETE /api/v1/me/car-share`,
  `POST /api/v1/me/car-share/code` and `/join`, the setting `CarSharing:Enabled` (off by default) and the optional
  `carSharing` field of `GET /api/v1/client-config`. While it is on, a second account that enters the code reads and
  changes the owner's parked car, without the decision; no occupied space is shown for a shared car.
  Off again, each account works on its own car.
- The answer for a shared car (T20): `GET /api/v1/me/parking-session/answer` tells the second person whether the car
  may stand where it is, decided on the server with the owner's card, without any reason or card detail. It gives no
  answer while a data source the verdict needs is missing. The server loads the decision engine only while
  `CarSharing:Enabled` is on.
- A home screen widget for the parked car (T18, ADR-0057): the street without the house number, whether it is free
  there, and until when the timer runs or when the paid hours start. A tap opens the Car tab. It shows clock times,
  is redrawn about every 30 minutes, and is visible to anyone who sees your home screen.
- Whether your vehicle may drive in the Brussels low-emission zone (LEZ), in the vehicle form and on the vehicle row of
  the Account tab (T17): allowed (with the last day when one is set), not allowed, depends on details of the
  registration certificate, or cannot tell, with the day the rules were read and a link to lez.brussels. Passenger cars
  only; it is information, not a legal statement, and nothing is stored on the phone. English, French and Dutch texts.
- `GET /api/v1/reference-data` has the new optional fields `lowEmissionZone` and `asOf.lowEmissionZone` with the rules,
  which the server seeds from a file. Deployments apply the migration `AddLowEmissionZoneRules` and `grants.sql`.
- A notification that your resident card expires: 30 days before its last valid day, 7 days before and on that day,
  at 10:00 (T16). It names the last valid day and asks you to renew the card and enter the new dates; it shows no card
  number, plate or sector. It has its own notification category, "Resident card". English, French and Dutch texts.
- An alert, "Paid hours start soon", 30 minutes before the paid hours start where your car is parked, every paid day
  until you move or clear the car (T15, ADR-0056). In a blue zone it asks for the parking disc, and where the app
  cannot tell it asks you to check your card. No alert when your card covers the place, in a free zone or in a car
  park. The Car tab says when the paid hours start and when you are warned. The alerts have their own notification
  category, "Paid hours". English, French and Dutch texts.
- The app tells a car park from the street (T12, ADR-0055). When the phone loses its position while you drive near a
  public car park, the car is saved at that place as "Probably in a car park", with the name when only one can be meant.
  The rules of the street stay visible as "If you are on the street: ...". The Car tab has the buttons "The car is in a
  car park" and "The car is on the street". Nothing is shared with other users for a car in a car park.
  `/me/parking-session` has the new optional field `placeKind`. English, French and Dutch texts.
- See which parking spaces are taken (T11, ADR-0054). A driver can switch on "Show my exact parking space to other users"
  in Account: a space confirmed on the map then turns red for every signed-in user, and is white again after the app
  notices that the car left, or after about 72 hours. It is off by default, separate from the anonymous sharing, and
  needs the parking alerts; a sheet says what others can see. A white point means "no information", never "free", and the
  legend says so. English, French and Dutch texts.
- Server side of the same: `GET /api/v1/occupied-spaces?bbox=`, the field `occupiedSpaces` of `GET /api/v1/client-config`,
  `spaceConfirmed` of `/me/parking-session`, the consent fields `shareOccupiedSpace`, `occupiedSpaceNoticeVersion` and
  `shareOccupiedSpaceSince` of `/me/preferences`, and the hourly job `cleanup:occupied-spaces`. New settings
  `OccupiedSpaces:Enabled` and `RefreshJobs:OccupiedSpacesCleanupCron`. Deployments apply the migration
  `AddOccupiedSpaces` and `grants.sql`. The changed privacy notice needs `provision.sh` **before** this is deployed.
- Choose the exact parking space of your car (T11). When the app notices that you parked, or after "My car is here" or
  "I parked here", the map shows the parking.brussels spaces within 60 m with the nearest one highlighted: tap the right
  one and confirm, or choose "Not in a marked space". The alert has a "Choose space" action and the Car tab a "Choose the
  exact space" button. The saved car moves to that space and keeps its parking time and timer. Nothing new is shared
  with other users. English, French and Dutch texts.
- While the City's website refuses the server, the phone of an account on the admin allow-list now brings the City
  documents to it (ADR-0053): `GET /api/v1/client-config` can list `cityDocumentsWanted`, the app sends each PDF with
  the new `PUT /api/v1/city-documents`, and the server rebuilds the City sectors and checks the documents. Deployments
  apply the migration `AddCityDocumentUploads` and `grants.sql`; the new request limit of the proxy needs
  `provision.sh` once.
- Car models from the Dutch vehicle register (RDW) (ADR-0048). After the make is chosen, the model field of the My
  vehicle form suggests the models of that make, the ones on the road in the model year first, and still accepts any
  text. A monthly job `refresh:vehicle-models` (the 1st at 06:15, region, first run queued at start-up when no models
  are published) reads the register and publishes the models of the curated makes as the source `VehicleModels` (15,
  62 days of freshness, table `reference_vehicle_models`). New route `GET /api/v1/vehicle-catalogue/makes/{makeCode}/models`
  (sign-in, `data` rate limit, `ETag`, `private, max-age=3600`; a well-formed code without models is `200` with an
  empty list, a malformed code is `400` with the problem type `VehicleMakeCode.Invalid`). The curated makes grow from
  39 to 77 and a changed `vehicle-makes.json` is now published again at the next start of the jobs host. New settings
  `RefreshJobs:Rdw:AppToken`, `RefreshJobs:Rdw:Timeout` and `DeadMan:VehicleModels`. The form credits "Team Open Data
  RDW" in English, French and Dutch. Fuel, battery and plugs are not filled in.
- Spot availability on the phone (ADR-0045, T10 batch 3), shown only while client-config says `availability` is on: the
  Account switch "Share when I park and leave, anonymously" with its first-time sheet, an anonymous sender for a
  confirmed stop, a car saved by hand at a fresh accurate fix, and a detected drive away (random 30 to 180 s wait, 10
  minutes in memory at most, retried only when the request did not leave the phone), the map layer "Spots freed
  recently", and a ranking of available segments first in the free-spot search. English, French and Dutch texts. The
  layer switch is saved with the account (`showAvailabilityLayer` of `/me/preferences`, below) and forgotten with it.
  The segment lookup asks for a fixed grid cell, never a box centred on the car. Switching sharing off stops sending at
  once. A background start loads the client configuration itself before it decides. A run repeated at the same place
  offers a stop once. The accuracy of the fix is now saved with the parked car (`accuracyMeters` of
  `/me/parking-session`, until now always empty), and a departure is shared only when it was 20 m or better.
- Spot availability, server side (ADR-0045, T10 batch 2), off until `Availability:Enabled` is set: `POST
  /api/v1/availability/events` (`202` also when not counted, `400`, `403`, `429` above 20 per account per hour, `503`
  while off), `GET /api/v1/availability?bbox=` with a strong entity tag and no count, the field `availability` of
  `GET /api/v1/client-config`, the additive consent fields `shareAvailability`, `availabilityNoticeVersion` and
  `shareAvailabilitySince` and `showAvailabilityLayer` (the layer switch of the phone, a boolean column apart
  from the layer settings, `null` changes nothing) of `/me/preferences`, the tables
  `availability_counts` and `availability_daily_totals`, the
  hourly job `cleanup:availability` (`RefreshJobs:AvailabilityCleanupCron`), and the admin page and
  `GET /api/v1/admin/availability/totals` with region-wide daily totals. The event route needs the header
  `X-App-Version`. An event counts for an app at or above the minimum that
  `GET /api/v1/client-config` serves for the day (`ClientConfig:MinimumAppVersion` with its dated change); there is no
  `Availability:MinimumAppVersion` setting. The daily total of segments published is added once per boundary within the
  process, and a failed counter write leaves the event uncounted rather than risk counting a driver twice.
- `GET /api/v1/zones` gains an additive, nullable `segment` field on each surface (ADR-0045, T10 batch 1): the key of
  the street segment of spot availability that holds the surface, built by the new job `availability:segments` (daily,
  04:40, `RefreshJobs:AvailabilitySegmentsCron`) into the table `availability_segments`, and also for one area when its
  zones are published and once at start-up when no segment is stored. The entity tag of `/zones` changes with the
  served keys. The field is `null` until the segments are built, and an app that does not know it ignores it.
  Nothing is counted from this field alone.
- `PUT /api/v1/me/vehicle` answers `400` with the problem type `Vehicle.Make.Unknown` (texts in English, French and
  Dutch) for a make that is not among the published vehicle makes; `other` is always accepted.
- The Release APK is checked for the SQLite stack (ADR-0043, follow-up A): `tools/ci/apk-sqlite-guard.sh` runs in
  `android.yml`, fails when the APK or the built assemblies hold `sqlite-net`, `SQLitePCLRaw` or the native SQLite
  library, and prints the APK size. `tools/ci/tests/test_apk_sqlite_guard.py` tests it.
- Detection accuracy (T9, ADR-0046). The detection derives a mobility state (unknown, walking, starting,
  driving, riding, parked) with a pure rule, and tells the user's car from another vehicle by where the trip began
  compared with the saved car. Boarding a bus or a tram more than 150 m from the car no longer says "You drove away",
  and a stop at the end of that ride no longer saves a parking. Account has a "Detection diagnostics" row, in English,
  French and Dutch, that records the last 500 detection events in memory only, without any position; nothing is stored
  or sent, and it is off after every start. The field-test protocol and the accuracy measure are in
  `docs/operations/detection-field-tests.md`.

- The APK release waits for a successful server deploy of the same commit (ADR-0043, step 13), so a new app
  never meets an old server; a deploy refused in the 02:30 to 05:00 window holds the release until it is re-run.
- The City sectors are rebuilt by a job (ADR-0043, step 11). The recurring job `refresh:city-sectors`
  (monthly, on the 1st at 04:30, Europe/Brussels) downloads the ten official City documents, passes on a sector whose
  document did not change, and reads a
  changed document as text and publishes the sector again. It replaces the Python builder `tools/build_city_sectors.py`,
  which is deleted. A document
  that cannot be read, that is not a PDF or that lists more than 20 % fewer streets than the published sector fails the
  source
  and leaves the published sectors in place. The job is also an admin job (`CitySectors`) that can be run now. The PDFs
  are
  read in managed code (PdfPig, Apache-2.0), because the jobs image has no command line tools.
- The minimum app version can be dated (ADR-0043, step 7). `ClientConfig:MinimumAppVersionEffectiveOn` (a UTC day) with
  `ClientConfig:PreviousMinimumAppVersion`: `GET /client-config` answers the previous minimum until that day and the new
  one from its first moment. The start-up check refuses a date without a newer minimum.
- The phone takes the reference data from the API (ADR-0043, step 5). `IReferenceData` is asynchronous and
  `ApiReferenceData`
  reads `GET /api/v1/reference-data` with `ETag` revalidation and holds it in memory; the sector, municipality and
  tolerance files are no longer embedded in the phone. When the data cannot be loaded the answer is the failure
  `ReferenceData.Unavailable`, never an empty list.
- The phone keeps the card, the places, the parked car with its timer, the vehicle, the map layers, the appearance and
  the
  navigation app on the server (ADR-0043, step 6, phone release A). The stores hold a copy in memory only; the parked
  car
  has one pending write that is retried; a card, place, vehicle or preference change without a network is refused with
  "No connection - not saved". Once per device and account the old local data is moved to the server, read back, and
  only
  then deleted (marker `pt.accountMove`), including the web storage of the first version; a section the phone cleared on
  purpose is deleted on the server too. A `409 profile-moved` answer keeps the edit and shows an error. "Server
  unavailable" is told apart from "No connection" (English, French, Dutch). When the network returns, the pending write
  of the parked car is written, and the parked place is checked again, so the headline of a car restored from the server
  is rebuilt and a changed answer updates the notification. A car parked while offline is kept in memory only (nothing
  of the driver's data is stored on the phone): it is lost if the app is killed before the network returns. All of this
  applies only when `GET /client-config` says `accountResources: true` or the move already ran; without it the phone
  behaves as before.
- The server holds the card, the saved places and the parked car with its timer (ADR-0043, steps 3 and 4). New routes
  `/api/v1/me/card`, `/me/places` (home, work and favourites one change at a time), `/me/parking-session` with its
  timer and `/me/vehicle`, each encrypted (the card, the places and the session in their own table, migration
  `AddAccountResources`; the vehicle in the kept payload of the profile) with a strong `ETag` and conditional writes.
  A deleted card or a cleared session keeps its row as a tombstone, so a revision never repeats. `/me/preferences` also
  keeps the appearance, the navigation app and the map layers, field by field. The old profile is split into the card
  and the places on first access and by a daily maintenance pass in the API host, which runs on one instance at a time
  and skips a profile that failed today. The pass also reduces the kept payload to the vehicle after 30 days (the
  vehicle is never dropped) and clears parking sessions not written for 30 days. A key that is not configured leaves
  the profile unsplit to be tried again. `PUT /me/profile` of a split profile is `409` with the problem type
  `profile-moved`, and `GET /me/profile` takes a hash of the revisions as its `ETag`. `GET /client-config` answers
  `accountResources: true`.
- The test that fails on a user text written in code now scans all of `src/`, and its list of folders is gone (rule R11,
  track T8, step 8 of ADR-0044). The texts it found outside the earlier folders were SQL statements, column types and
  diagnostics of the infrastructure, jobs and comparison hosts, now marked `not-user-text`.
- A roadworks site or event that the source gives no title is no longer stored with the English title `Roadworks` or
  `Event`: the `title` of the work item in the parking data API is empty, and the map popup and the roadworks note of
  the spot answer write `Roadworks` or `Event` in the language of the account. Snapshots stored before this change keep
  the English word until the next daily refresh. The parking data API answers a title by kind in the language of the
  request (`Accept-Language`) instead of an empty one, so a phone older than this change shows no empty title.
- The status line of the map layers and the failed nearby search give the reason of a failure (out of date, timed out,
  unexpected answer, unavailable) in the language of the account, from the error code; they no longer show the English
  message of the source. The card and vehicle forms write the rules they refuse (the period, the areas, the make, the
  model year and the others) from the error code in the three languages, and a failed source shows a general text with
  its reason. The tag of a parking data answer now carries the language of the request and the answer says `Vary:
  Accept-Language`, because the title of an untitled roadworks site is written in it.
  The refusals of the saved places (name, number of favourites, unknown place) and a municipality missing from the lists
  are written the same way.
- The admin app is in English, French and Dutch (rule R10, track T8, step 7 of ADR-0044). It reads the language stored
  with the account at sign-in, then the browser's `Accept-Language`, then English. A language menu in the header saves
  the
  choice with the account and reloads the page in it; when the API does not accept the language, the page stays as it
  was, and a return address outside the site is ignored.
- Reference data (municipalities, city sectors and tolerance sectors) is held on the server (ADR-0043, step 2). The jobs
  host seeds it at start-up when no snapshot is published, and `GET /api/v1/reference-data` serves it to signed-in
  users with the date of the data. The files that held it moved to the persistence project as seed data.
- Language setting in the Account tab (rule R10, track T8, step 4 of ADR-0044): a "Language" row, shown when you are
  signed in, opens a sheet with English, Français and Nederlands. The choice is saved with your account first and then
  applied, so it needs a connection; the app reloads in the new language. The phone starts in the language of its
  settings until you choose, follows a language chosen on another phone, keeps the language when it starts without a
  network, sends it to the server as `Accept-Language`, and shows the names of the notification channels and the
  permanent notice in it. The Car tab, Places, the spot check and the server's error texts already have the three
  languages; the other screens and the text of the alerts and reminders stay English until the next steps.
- `GET` and `PUT /api/v1/me/preferences` keep the account's language (`en`, `fr` or `nl`) on the server, erased with
  the account (rule R10, track T8, step 3 of ADR-0044). The phone does not use it yet; any other language is refused
  with `400` and the problem type `Account.Language.Unsupported`.
- The API answers in French, English or Dutch (rule R10, track T8, step 3 of ADR-0044): the `title` and the `detail` of
  every problem answer of a controller, and the messages of the validators, follow `Accept-Language`, then the language
  stored with the account, then English. The `type` (the error code) is unchanged, English answers read as before, and
  the
  answers carry `Content-Language`. The rate limiter, the rejected request, the bearer challenge and the exception
  handler
  still answer in English. The API host and the server application are now scanned for user texts written in code.
- French and Dutch texts for the Car tab, the places and the spot check (rules R10 and R11, track T8, step 2 of
  ADR-0044),
  and a test project that guards the resource files and scans the source for user texts written in code (no folder is
  scanned yet).
- The parked car ends by itself when you drive away (rule R7, track T3): after an "in vehicle" transition that came
  after
  the car was saved, a position at vehicle speed or more than 150 m from the car clears the car, its timer and the timer
  reminders, and the app says "You drove away" once (a notification, or a message when the app is open). A bus or
  another
  person's car counts as a vehicle too; with the parking alerts off nothing is detected, and "I left" still works. New
  emulator step "drove away".
- Address suggestions while you type in the search box and in the place picker: from three characters, after a pause of
  300 ms, the app asks the Photon service of komoot and lists the matches. A failed suggestion shows nothing; the search
  you submit still goes to Nominatim (ADR-0041).
- The answer-first screens (ADR-0040, [the UI design specification](docs/reference/ui-design.md)):
  - A verdict banner at the top of the map, coloured by the answer (green, red, amber or grey), with an icon, a short
    title ("Free with your card", "Pay here", "Don't park here"...), the reason, the paid hours or the time limit, and
    when the answer was read. A tap opens the details: why, the tariff for others, what to watch out for and how it was
    checked.
  - A bottom tab bar with Here, Car, Places and Account replaces the side menu; the map stays in place under the other
    tabs.
  - The Car tab: the parked car, a ring with the time left (amber under 15 minutes, red once over), "Walk to my car",
    "+30 min", "I left", "Show on map" and the parking alerts. The tab carries a badge with the time left.
  - The Places tab: Home, Work and the favourites, each with a live verdict chip (at most 10 places, kept 2 minutes;
    "Can't check" on failure, never free).
  - The Account tab: the residents' card and the vehicle as views inside the tab, Appearance (follow phone, light or
    dark), Notifications, Navigation app (Waze or Google Maps, used by "Go there" on the nearest free spot), privacy,
    sign out and delete account.
  - A first-run flow after the sign-in (what the app does, location, residents' card) replaces the welcome dialog;
    people who already saw the welcome do not see it.
  - The parking alert has a "Start timer" action that opens the Car tab with the timer sheet.
- The sign-in screen (stage S9, pull request 2): Google sign-in, the reason for it, a message for a missing Google Play
  services, no network, a cancel, no Google account or a refused sign-in, and a link to the privacy notice. The app
  reads
  only the keystore at start, so it also opens offline with an expired access token.
- The data source mode on the phone: `Upstream` (as before), `Api` and `ApiWithUpstreamFallback`, from
  `GET /api/v1/client-config`, kept on the phone and refreshed after a sign-in, at start-up and on resume. A decision
  runs on one source only: in the fallback mode a `ParkingApi.Stale` or `ParkingApi.Unavailable` answer from the API
  runs the whole check again on upstream. The API data older than the maximum age of its source on the phone's clock is
  refused. The mailles options always come from upstream.
- The update screen: an app older than the minimum version of the configuration shows it, with a link to the latest
  release, also offline from the kept copy.
- Emulator scenarios for the sign-in screen, the update screen and the fallback to upstream with a refused session,
  the test hooks `seedSession`, `clearSession`, `setClientConfig` and `dataSourceLog` (test-hooks build only), and a CI
  guard that fails a Release build that contains them.
- `GET /api/v1/client-config` (stage S9, pull request 1), the configuration of the phone for a signed-in user: the data
  source mode (`Upstream`, `ApiWithUpstreamFallback` or `Api`), the minimum app version and the maximum age in seconds
  of
  each source, from the freshness policy. An account on the admin allow-list gets `ClientConfig:OwnerDataSourceMode`,
  every
  other account, also an unknown one, gets `ClientConfig:DataSourceMode`; both are `Upstream`, so no phone changes yet.
  The settings `ClientConfig:*` are checked at start (a wrong mode, an unparseable version or a minimum above the latest
  version stops the API), the answer is `Cache-Control: private, no-cache` with `Vary: Authorization`, and the
  allow-list rules are now one shared check. ADR-0039 (proposed), the configuration reference and the runbook section
  "Switch the data source mode" describe it.
- The admin web app (stage S8), `ParkingTracker.AdminWeb`, a Blazor Server site with Radzen at
  `admin.parking.pivotsoftwares.com`. The owner signs in with Google; only an account on the allow-list gets in, and the
  session lives on the server for at most 8 hours. It shows the data freshness of every area, the open alerts (also as a
  banner on every page), the refresh runs with their source fetches, the schedules of the refresh jobs (cron and enabled
  flag, with Run now), the rejected datasets to approve or delete, and the health of the upstream sources. The read-only
  Hangfire dashboard is at `/jobs` behind the same sign-in. Sign-in is rate-limited, the pages carry security headers
  and a content security policy, and every call to the API sends the visitor's address along.
- The deployment of the admin web app (stage S8): a fifth image, `parking-tracker-admin`, built, smoke-tested and
  published by `backend.yml`; the Compose service `admin` (160 MB, read-only, networks `web` and `data`, the volume
  `admin-keys` for its Data Protection keys); the Caddy site `admin.parking.pivotsoftwares.com` now forwards to it
  instead of answering 503; and the database role `pt_admin_hangfire`, which can only read the `hangfire` schema, for
  the read-only dashboard at `/jobs`. The Compose check lets only `postgres` and `admin` mount a volume. The smoke test
  checks that the app sends anonymous visitors to Google, never serves `/jobs` to them, sends its security headers and
  that the role cannot write. Before the merge, the owner creates the Google Web client, runs `provision.sh` from the
  branch (new secrets: `pt_admin_hangfire_password`, `admin_hangfire_connection`, and the empty `admin_oidc_client_id`
  and `admin_oidc_client_secret` to fill), puts the client ID into `Authentication:Google:AdminAudiences` and fills
  `admin_subjects`; the runbook section "Admin web app" has the steps. Adding an admin now needs a restart of `api` and
  `admin`, and a restart of `admin` signs the admins out.

- The server's jobs host now refreshes the other 18 Brussels municipalities (stage S7). Each gets a daily refresh of
  its zones, spaces and address points, one after the other every 5 minutes from 02:50 to 04:15 (Brussels time); the
  start-up adds the missing areas, so the next start of the jobs host registers them without a migration. The 18 share
  one dead-man check, `refresh-municipalities` (the new secret file `deadman_refresh_municipalities_url`, mounted as
  `DeadMan__Municipalities`): it is pinged when every municipality with an enabled daily schedule has a succeeded run
  for the day. Run `provision.sh` from the branch on the server and write the URL of the check into the new file
  before the release is merged. The phone app does not change.

- The server now has admin endpoints, a data health check and a shadow comparison (stage S6, pull request 9). An admin
  on the allow-list (the new secret file `admin_subjects`, one Google `sub` per line, empty until filled) can list the
  areas and their schedules, change or pause a schedule, ask for a refresh job to run now with a `requestId` (a repeat
  of the same `requestId` starts nothing a second time), read the runs, the datasets, the source health and the alerts,
  and approve a rejected dataset (refused with `409` when it is older than the published one) or discard it, all under
  `/api/v1/admin` with a limit of 60 requests a minute. A schedule needs a five-field numeric cron
  expression with runs at least 5 minutes apart; anything else is refused with `400`. The
  anonymous `GET /health/data` answers `200` when every dataset is fresh and `503` otherwise. The City documents check
  and the new `shadow` service have their own dead-man files, `deadman_check_city_documents_url` and
  `deadman_shadow_url`: run `provision.sh` from the branch on the server before the release. The `shadow` service
  (128 MB, the read-only role `pt_shadow`) asks the phone's engine the same question hourly from 07:00 to 22:00 on
  the live upstream and on the published data, and stores how the answers relate in the new table
  `shadow.comparisons` (migration `AddShadowComparisons`); the two-week check starts at the deployment (ADR-0037, the
  runbook has the report). The phone app does not change.

- The server's jobs host now checks the official documents of the City of Brussels (stage S6, pull request 8c). Every 6
  hours at :20 it downloads the 10 PDF documents the street lists come from and publishes their fingerprints (address,
  `ETag`, size, last-modified date and SHA-256) for `GET /official-documents`. A download that fails, an error status or
  a body that is not a PDF keeps the previous fingerprints; a document that changed publishes new ones and raises the
  official-list event. The check has no dead-man ping or alert yet (pull request 10), so this release adds no server
  secret. The phone app does not change: it checks the documents as before.

- The server's jobs host now also refreshes the City of Brussels on its own (stage S6, pull request 8b). Every day at
  02:45 it reads the street surfaces, the reserved spaces and the address points of the City, each from its layer with a
  filter on the municipality instead of a map box, and publishes them as the other datasets are published. The mailles
  move to the daily region job, because their codes cross the borders of the municipalities, so the mailles box answer
  and the card-form options now come from the region dataset. The City has its own dead-man check, the new secret file
  `deadman_refresh_bruxelles_url`: run `provision.sh` from the branch on the server before the release. The phone app
  does
  not change yet, because it does not read the server data before stage S9.

- The server now knows which municipalities a map box touches (stage S6, pull request 8a). The daily region job also
  reads the outlines of the 19 municipalities from UrbIS, and the answers for street surfaces, reserved spaces, mailles
  and address points check the data of exactly the municipalities whose outline the box touches (grown by 50 metres):
  when one of them has no fresh data, or the outlines are older than seven days, the answer is `503` stale, and a stale
  municipality that the box does not touch no longer counts. A box outside the region is answered without rows. The
  freshness report lists the new `AreaOutlines` source. The first region run after the release publishes the outlines;
  until then these answers are `503`. The phone app does not change yet, because it does not read the server data
  before stage S9.

- The server's jobs host now refreshes the parking data on its own (stage S6, pull request 7). Once a day it reads the
  parking rules, the car parks and the charging points of the Brussels region, every hour it reads the roadworks and
  the traffic events, and every day it deletes snapshots and runs that are past their retention. A new dataset replaces
  the previous one in a single step, a dataset that shrinks too much is kept aside for review, and a failed read leaves
  the previous data in place. The refresh needs the outbound firewall of pull request 7a. The phone app does not change
  yet, because the server data is not served to it before stage S9.

- The app now asks for Android's "Physical activity" permission when you switch the parking alerts on. With it the
  phone's activity recognition tells the app when you start driving, so the GPS stays off until then; without it the
  alerts still work, with a low-power position every minute, and the app tells you what that costs in battery
  (ADR-0033). The permission is also declared in the manifest, and the parking alert service starts again after an
  app update.

- The privacy notice at <https://parking.pivotsoftwares.com/privacy> now says that your places, vehicle and card
  follow your account in one encrypted document on the server, what that encryption protects, and that sign-out saves
  and then removes them from the phone (ADR-0032, now accepted).
- The phone now keeps the home and work places, the favourite places, the vehicle and the residents' card with your
  account (ADR-0032). After sign-in, when the app starts or comes back, when the network returns and two seconds after
  a change, the app reads and writes `/api/v1/me/profile`: a new phone gets the saved data after sign-in, and when
  both sides hold data the newer change of each section wins (the favourites count as one section; a clear counts as a
  change). The menu shows "Saved to your account", "Saving…", "Waiting for network" or "Not saved, try later" under
  the account line. Signing out first saves the changes and then removes the places, vehicle and card from the phone;
  when they could not be saved the account sheet asks "Sign out anyway" (they are removed) or "Stay signed in". A
  phone with no saved data binds a second account without asking. The parked car, the timer and the card photos are
  not synced. A section you clear on one phone also wins over an older edit made offline on another phone: the profile
  document now carries the time of each clear (an optional `cleared` field; the schema version stays 1).
- The phone now remembers which account its saved data belongs to (a hash of the account ID, never the ID itself).
  The first account to sign in keeps the places, vehicle and card already on the phone; signing in with another
  account asks "Remove and continue" or "Cancel" (which signs that account out and keeps the data). Deleting the
  account now also removes its data from the phone, and the account sheet shows a retry when that fails.
- Step 3 of the phone database schema adds the `sync_state` table that the profile sync uses.
- The server's jobs host, with its own container image: it runs Hangfire with two workers on PostgreSQL, drains the
  outbox, marks runs left running as abandoned, seeds the pilot areas (the region and Bruxelles) with their schedules
  and
  runs a heartbeat job that the deployment waits for. It refreshes nothing yet, so the app sees no change. Each database
  role now gets rights per table after every migration, and the monthly restore test runs real checks (ADR-0035).
- The API's read-only parking data endpoints, which the app will use from S9: `GET /api/v1/zones`,
  `/reserved-spaces`, `/mailles` (and `/mailles/options`), `/address-points`, `/parking-rules` (`code`, `at`), `/works`
  (`bbox`, `at`), `/car-parks`, `/charging-points`, `/official-lists/status` and `/freshness`. Every answer says how
  fresh each dataset is, a stale or missing dataset answers `503`, and unchanged answers are `304` through a strong
  `ETag`. Signed-in drivers only, limited per account to 120 requests per minute with a burst of 30.
- The API's profile endpoints, which the app will use to sync the places, vehicle and residents' card: `GET
  /api/v1/me/profile` (the decrypted document with the revision as a strong `ETag`, `304` for a matching
  `If-None-Match`, `404` when there is none) and `PUT /api/v1/me/profile` (`If-Match` with the revision, or
  `If-None-Match: *` to create; `428` without either, `412` for a stale revision or a lost race, `413` above 40 KB).
  The document is validated (schema version 1, coordinates inside Brussels, field lengths) before it is encrypted.
  Limited per account to 30 requests per minute with a burst of 10.
- The server can store one encrypted profile per account (table `account_profiles`, AES-256-GCM under a new secret
  profile key, deleted with the account and by the erasure re-apply). The provisioning script creates the secrets
  `profile_key_current` and an empty `profile_key_previous`.
- The S5 account sheet in builds with a Google Web client ID: sign in with Google, view the account, sign out,
  or confirm account deletion. Session tokens stay in encrypted storage and refresh automatically. Default Release
  builds keep this entry hidden until production sign-in is configured.
- The API's sign-in endpoints, used by the S5 account sheet: `POST /api/v1/sessions/challenges` (a one-time nonce),
  `POST /api/v1/sessions` (a Google ID token for an access token and a refresh token) and `GET /api/v1/me`. The server
  keeps only keyed hashes of the Google subject and of the refresh token. The provisioning script creates three new
  secrets and `--rotate-signing-key` rotates the signing key.
- The API's refresh, sign-out and account deletion endpoints, used by the S5 account sheet: `POST
  /api/v1/sessions/refresh`
  (a single-use refresh token for new tokens; reusing a rotated token revokes the device's whole family),
  `DELETE /api/v1/sessions/current` (signs out this device; access tokens already issued work until they expire, 15
  minutes at most) and `DELETE /api/v1/me` (deletes the account and its sessions and records its hash in the erasure
  log). Access tokens now carry the device session in a `sid` claim. The new server tool `pt-erasure-reapply` applies
  the erasure log again after a backup restore.
- The privacy notice is published at <https://parking.pivotsoftwares.com/privacy>.
- Home and Work shortcut chips under the search bar: tap one to see that place on the map and check it, or set it
  from an address or your position. The places stay on the phone, encrypted.
- A side menu, opened from the button at the start of the search bar, with Home, Work and your parking card and what
  is saved under each.
- Favourite places in the side menu, saved with the same pin-and-confirm picker (with a name you choose, up to 40
  characters, and at most 20 places) and shown as shortcuts under the search bar.
- "My vehicle" in the side menu: make, model, year, fuel, emission norm and, for electric and plug-in cars, connectors,
  battery and range; stored only on the phone.

### Changed

- The privacy notice explains the home screen widget and the shared car (T23). It applies once it is published.
- The app has a new icon (T13): a map pin with the P and a green check, in place of the plain P. On Android 13 and later
  it follows the colours of the phone when themed icons are on.
- The saved place of a detected parking is now worked out from several position readings taken while the car stood
  still, instead of one, so it is closer to the car. When a parking is noticed is unchanged (T11).
- Several building blocks now come from Pivot.Framework 3.0.0 instead of copies in this repository: the rate limiter,
  the `If-None-Match` decision, the sign-in marks of the OpenAPI document and the tagged database check of the API, and
  (ADR-0049) the Hangfire storage of the jobs host and the admin app and the Google account chooser of the phone.
  Limits, stored jobs and sign-in behave as before. Four small differences: a `429` also carries
  `Cache-Control: no-store`, the OpenAPI document says that the three session operations need no sign-in
  (`security: []`), and a read always gets the full answer for a malformed `If-None-Match` list or for an `If-Match`
  that does not match.
- More building blocks come from Pivot.Framework (ADR-0050): the trust in the reverse proxy, the answer to a
  refused request body, the removal of obsolete recurring jobs and, in the admin app, the Google sign-in, the rate
  limiter, three security headers and the read-only job dashboard. Settings, limits and who may sign in do not change.
  Small differences: a `413` or `400` for a refused body has the type `about:blank`, the standard title (such as
  `Payload Too Large`) and a `traceId`; a `429` of the admin app has a problem document and `Cache-Control: no-store`,
  except on the sign-in callback `/signin-oidc`; the API and the admin app refuse to start with
  `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`; and in Development the admin app starts without the Google client settings.
- The API creates the sign-in nonce and verifies the Google ID token through Pivot.Framework, now 3.2.0 (ADR-0051), for
  the phone and the admin app. Who may sign in does not change. Small differences: the nonce of
  `POST /api/v1/sessions/challenges` has 64 hexadecimal characters instead of 43 in base64url; the database holds only
  its hash; an ID token that names several clients is refused; and the log names the failed check as
  `Google.TokenRefused.<check>`, next to `Sign-in refused: token.refused`. A sign-in that is under way during the
  deployment has to be started again.
- Spot availability is switched on in production (ADR-0045, T10): `Availability:Enabled` is `true` in
  `appsettings.Production.json`. Drivers can now choose to share; sharing stays off until a driver switches it on.
  The map shows a street segment only once 50 accounts share and three distinct drivers left it within 30 minutes.
- The curated vehicle makes come from the server's reference data (R13, ADR-0042, ADR-0043). `vehicle-makes.json`
  moved from the upstream project to the seed folder of the persistence project and is published once as the source
  `VehicleMakes` (migration `AddVehicleMakesReference`, grants for `pt_api` and `pt_jobs`).
  `GET /api/v1/reference-data` also answers `vehicleMakes` (code and name) and `asOf.vehicleMakes`, inside the `ETag`;
  the phone lists them, with "Other" last, and the hard-coded list of the domain and the embedded data file are gone.
  Until the jobs host has seeded the makes after a deploy the answer is `200` with an empty `vehicleMakes` and a null
  `asOf.vehicleMakes` instead of `503`.
- The vehicle has its own table on the server (ADR-0043, follow-up B, release 1). `account_vehicles` is encrypted
  under its own purpose, with revisions, an `ETag` and a tombstone, like the card and the places, and `/me/vehicle`
  keeps
  its contract and is served from it. Each vehicle is copied out of the old profile the first time the account is used
  and by the daily pass, which then empties the old payload (a vehicle written first is never overwritten, a deleted one
  does not come back). The copied vehicle starts one revision above the profile's, so an app that holds an older
  `ETag` reads the vehicle again after a `412`. The table `account_profiles` is dropped by release 2 without a check
  (see "Removed").
- The shadow comparison reads its points from the seed file `shadow-points.json` of the persistence project, like the
  other
  seeds (ADR-0043, step 12; rule R13). It moved there from the shadow tool, and the comparison is the same.
- The move also sends the appearance, the navigation app and the map layers that the phone kept (`pt.appearance`,
  `pt.navigationApp`, `pt.layers`) to the server preferences, where the server holds no value, reads them back and then
  deletes them; once the server holds the data the phone never reads those values from its own preferences, and a
  value the server does not hold shows the default (ADR-0043, step 8, rule R13).
- The phone also deletes the cached client configuration (`pt.clientConfig`) that the earlier release kept in its
  preferences, when it deletes the moved data (ADR-0043, step 8). The code that reads the old data stays until the
  follow-up that removes it.
- Every screen of the app follows the chosen language (rule R10, track T8, step 6 of ADR-0044): the spot check, Car,
  Places, the map, the card, the vehicle, the welcome screens, Account, sign-in, the tabs and the update screen read
  French, English or Dutch. A failed card scan or area load shows a fixed text instead of the technical message. The
  admin app got its three languages in a later step (see "Added").
- Spot answers, municipality notes, tariffs, card messages and timer reminders follow the chosen language (rule R10,
  track
  T8, step 5 of ADR-0044). The answer no longer shows the technical cause of a failed source: it reads "Could not reach
  parking.brussels." in all three languages and the cause goes to the log.
- The Car tab was rebuilt: the address is one button that shows the car on the map, the timer has its own card with
  the end time and the reminder time, "+30 min" appears only while a timer exists (it no longer starts a timer by
  surprise), the timer sheet has a stepper of 15 minutes instead of a minutes field, and "I left, clear my car" can be
  undone for 8 seconds.
- Upgrade the Android app, server, and development tooling to .NET 11 and Pivot.Framework 3.0.0. The Android app
  still supports Android 7.0 (API 24) and later.
- Places suggests where to park near each saved place: when the place itself is not free for your card, the chip shows
  the nearest free spot ("Free · 60 m") and the line under the address names its street, or says that no free spot is
  within the search area. You save the exact address again: the picker no longer asks you to drag the pin onto the
  street, and "Set spot" is gone.
- When your card is not valid or your street list cannot be confirmed, "Find free parking" and Places say why and
  Places offers "Retry", where both used to say that no spot was found without searching.
- The whole phone UI follows one set of design tokens (colours, type, spacing, radii) in light and dark, with touch
  targets of at least 48 px. The map layers, the timer and the address results open as bottom sheets; the location
  prompts are a row under the banner. The sign-in and update screens follow the new design.
- When there is no network, the banner says "Can't check right now. No connection. The app never guesses free." with
  "Try again".
- The parking alert starts with the verdict word, and the timer reminder says the time left and the street.
- The Android status bar follows the appearance.
- Release builds of the app now sign in with the Web client of the production Google project, whose consent screen is
  published and which holds the release key's Android client. Debug builds keep the development project. The API
  accepts ID tokens for both Web clients. Releases before this one can no longer sign in, because the release key's
  Android client moved to the production project; update the app.
- The parking card moved from the map screen to the connected account: the round card button next to the search bar and
  the card line in the bottom sheet are gone, and the card is now reached from Menu > Account > Parking card, which
  reads "No card yet — add it" until a card is saved. A card that expires soon shows its warning under that entry, and
  the card dialog shows it with a Renew link.
- The side menu is one Account section in builds that can sign in: an account line at the top (Sign in, or Account with
  the start of your account id), a label that says whether the entries are on this phone only or saved with your
  account, and Sign out and Delete account at the bottom while signed in. Delete account opens the confirmation.
- Release builds now offer the Account entry and Google sign-in (at first through the development Google project, which
  held an Android client for the release key). The entry is called "Account".
- The card, car and welcome screens open as the same bottom sheets as the other screens, with the Android back button
  closing them (the welcome screen still cannot be dismissed).
- Form fields (text, drop-down, number and date) share one look in the app colours, in light and dark.
- Setting Home or Work shows the place on the map with a pin you can drag, and saves only when you confirm. The
  Home and Work chips and the side menu open this map view; a saved place can be moved or removed there.
- Searching an address shows all the matching places to choose from; one match still goes straight to the map.
- The welcome screen is built with the Radzen component library, the first screen of the move to Radzen. Its texts
  and colours stay the same; buttons and text spacing may look slightly different.
- The card form is built with Radzen components too: drop-downs for the municipality and sector, check-box lists for
  the areas and tolerance codes, and date pickers. Texts and checks stay the same; the dates now open a calendar and
  show in the format of the phone's language.
- The car dialog is built with Radzen components: buttons, a switch for the parking alerts, preset buttons and a
  number field for the timer. Texts and behaviour stay the same; the minutes field now has up and down arrows.
- The layers popover is built with Radzen components: a switch for each map layer, a close button and the line that
  says what the map shows. Texts and behaviour stay the same; the switches look like Radzen switches.
- The status sheet is built with Radzen components: the answer card, the chips, the nearest free spot with its Waze and
  Google Maps buttons, the location banner and the search box. Texts and behaviour stay the same; buttons and spacing
  may look slightly different. This completes the move of the screens to Radzen.
- "Valid until" on the card form defaults to one year after "Valid from" unless you or a scan chose another date.
- The plate is written in capitals as you type.
- Home and Work are edited from the menu; the pencil buttons on the chips are gone. A chip for a place that is not set
  still opens its dialog.
- The back button closes the menu or the open dialog instead of leaving the app.

### Removed

- The two old APKs in the folder `apk` of the repository (T23): the GitHub releases hold the published ones.
- The setting `Authentication:Google:ValidIssuers` of the API: only the two issuer names of Google are accepted, and a
  configured value is ignored (ADR-0051).
- The `account_profiles` table and the copy of a profile on first access are removed (ADR-0043, follow-up B, release 2).
  The migration `DropAccountProfiles` drops the table without a check, so a profile that was not yet copied into the
  card, places and vehicle tables is dropped with it. The splitter, its daily pass, the profile cipher port and the
  profile grants are gone; the profile key stays and encrypts the account resources.
- `GET` and `PUT /me/profile` of the server (ADR-0043, follow-up B): the profile document is split into the card, the
  places and the vehicle, so the route, its `profile-moved` answer and the pass that reduced the kept payload to the
  vehicle are gone. A current app never calls the route (`accountResources` is on); an old one gets `404`.
- The reader code and the on-device database (ADR-0043, follow-up A, T7): the phone no longer contains the SQLite
  database, `sqlite-net-pcl`, the field encryption and its key, the profile sync, the device owner binding, the move of
  the data to the server, the migrations of the Capacitor and settings data, the start-up gate and the upstream
  fallback. The `ParkingTracker.Persistence.Device` project and its test projects are deleted, and the Android backup
  rules no longer name the database files. A start of the new release deletes the old database files, the key, the old
  keys and the web storage of the first version once (`LeftoverDataCleanup`). It deletes only after the earlier release
  recorded that the move to the server ran (`pt.accountMove` ends with `:deleted`); without that record it keeps
  everything, so an older build can still recover the data, and it tries again at the next start. A failure is logged
  and never stops the app.
- The account screen no longer asks what to do with another account's data, shows a sync line or confirms a sign-out
  because nothing is saved on the phone to keep or remove; signing out or deleting the account only makes the screens
  forget the account and cancels the alarms.
- The phone no longer keeps the client configuration on the device (ADR-0043). An offline start uses the built-in
  default
  until the first answer; once the move ran, the stores stay on the server whatever the default says.
- The side menu, the welcome dialog and the car, favourites, card and vehicle dialogs, replaced by the tabs, the views
  and the first-run flow.

### Security

- `YamlDotNet` is pinned to 18.1.2 for the Aspire AppHost (development only): 18.1.0, which `Aspire.Hosting` brings,
  has a high-severity advisory (GHSA-r5w3-c3gf-w53h, recursive node hashing can exhaust the stack) that made the
  restore fail.
- The detection logs "Trip confirmed" and "Parking found" no longer write the latitude and longitude of the phone; they
  write the accuracy of the fix (T9, ADR-0046).

- `Microsoft.Bcl.Cryptography` is pinned to 10.0.16 for every project. `Microsoft.Data.SqlClient` 7.1.2 brings 10.0.2,
  which is open to a denial of service (CVE-2026-128145, GHSA-jhxf-6qff-p2jg), and the build fails on that advisory.
  The pin goes once SqlClient depends on a patched version.

- A phone sign-in no longer carries the admin role, even for an account on the admin allow-list. Only a sign-in with an
  ID token issued to the admin web client (the new setting `Authentication:Google:AdminAudiences`, empty until the
  admin app exists) starts an admin session, and every refresh of that session keeps it (ADR-0038). Until the setting
  is filled nobody can use the admin endpoints; the allow-list is still checked on every request. The setting may not
  repeat an identifier of `Audiences`; the API refuses to start outside Development when it does. A new column,
  `device_sessions.AdminSession`, is added by the migration `AddAdminSessions`; existing sessions stay non-admin.

- The server's jobs host now reaches only HTTPS services on the internet. Firewall rules on its own outbound network
  keep it away from the server itself, the other applications on it and private addresses (ADR-0036). Each refresh job
  gets its own dead-man file (`deadman_refresh_region_url`, `deadman_refresh_roadworks_url`) in place of
  `deadman_refresh_url`.
- The API trusts a client's address only when it comes from the shared proxy, and limits health checks to 60 a
  minute per address, so nobody can fake an address to get around the limits. The API also refuses new requests
  while 64 are already being handled.
- The residents' card (number and plate), the parked car's position and the saved places are kept in a local database on
  the phone, and their personal fields are encrypted one by one with a key that stays on the phone. The database, the
  key and the app's preferences are excluded from Android backup, so a restore on a new phone asks for the card
  again. Your saved card, car and timer are moved into the database once when you update; the old copies are kept for
  this release. This protects the stored values against a copied or backed-up file; it does not protect against someone
  who unlocks the phone.
- When the phone's protected storage loses the key of the saved data, the app no longer replaces the key silently and
  no longer treats the card as missing: the spot check answers "can't verify" with "Your saved card could not be read.
  Please enter it again.", the card line asks for the card, and entering it again makes a new key and replaces the
  unreadable data. A card or car that you delete or replace before the one-time move has finished is not brought back
  by the move at the next launch.

### Fixed

- The app stays signed in when the answer of a token refresh gets lost, for example in a car park (T23, ADR-0059): the
  server accepts the last refresh token again while the one it sent was never used. Any other reuse still ends the
  session, and an admin session keeps the strict rule.
- `POST /api/v1/sessions/refresh` answers `409` instead of `401` when a valid refresh could not be saved, so the app
  keeps its tokens and tries again (T23).
- The admin site no longer signs the admin out when a page is closed while its tokens are being renewed, or when the
  server could not save the renewal or limits the requests (T23).
- The round buttons on the map no longer animate a press when the phone asks for reduced motion (T23).
- The home screen widget gives a busy phone up to 1 second, instead of 100 ms, to work out the street before it shows
  that there is no answer (T22).
- The app no longer signs you out because a request was cancelled, or reached its own time limit, while it was renewing
  the sign-in. The renewal now finishes and saves the new tokens even when that request has stopped waiting; before, the
  phone could keep a refresh token that the server had already replaced and no longer accepted (T21).
- "I left" and drive-away detection no longer remove a car that was parked again since from another phone of the same
  account, and a timer or a change of the car's space or kind of place made on a phone with an old screen no longer
  brings back a car that was cleared (T20).
- A timer or paid-hours reminder stays silent when the saved car as the app reads it, possibly a recent copy, is gone or
  replaced by a later one. After a later parking, a timer reminder still rings while a timer is saved. A return to the
  app plans the reminders of the saved timer again. A timer stopped on another phone can still ring (T20).
- A request that was running while another account signed in on the phone could be sent again as that account, for
  example with the previous account's profile. A request now stays with the session that started it, and a late token
  refresh of the previous session no longer replaces the new one (T14).
- A late answer of the address search no longer moves the pin, opens the list or shows an error after you changed the
  text, picked another address or place, or started another action on the map (T14).
- A deployment or a rollback no longer reports success when the admin site did not start: `pt-deploy-root` checks its
  image and `/health/ready` like those of the API, and `status` shows an `admin:` line. The server uses the new check
  after `provision.sh` ran once (T14).
- The server reads the City of Brussels sector documents once a month instead of about 54 downloads a day, and trusts
  the last succeeded check for 45 days instead of 14 (ADR-0052). The City's website has refused the server since
  17 December 2026; the answers in the City now continue until 30 January 2027 without a new check. A changed document
  can stay unnoticed for up to a month, or 45 days when the check fails.
- `GET /admin/alerts` lists the latest failed run of each area and job until it succeeds, for 45 days at most. A failed
  run left the list after 24 hours, which hid the failure of a monthly job.
- The app answers again in the sector Louise of the City of Brussels, which is also the sector used when no card is
  saved. The server never checked the border agreement between Louise and Ixelles, so the app showed "Can't check right
  now" there since it stopped asking the City itself. `check:city-documents` now reads every document a sector needs,
  and a migration records the check of the agreement made on 19 December 2026.
- The app answers again in the City of Brussels while the City's website does not answer the server: the last check of
  the City's sector documents is trusted for longer than 7 hours (first 14 days,
  now 45: ADR-0052). It showed "Can't check right now"
  there since 17 December 2026. A document that changes while the site is unreachable is noticed only after the next
  succeeded check.
- The privacy notice (`deploy/site/privacy-notice.html`) now describes the data kept on the server since ADR-0043 (the
  parked car, the timer, the card, the places, the vehicle and the settings), the direct map services the app calls,
  and has a new section on sharing where a spot was freed (ADR-0045).
- The daily rebuild of the availability segments no longer reports an area as kept every day when its only stored
  segments are retired.
- The Car tab shows the time the car was parked, the reminder time and the end of the timer in the phone's time zone
  (track T5). A car or timer read back from the phone's store showed them in UTC, one hour behind in Brussels in
  winter; the end of a timer that crosses the change to or from summer time is shown in the new local time too.

- The main screen no longer says "Lost the GPS signal" or "No GPS position right now" when fixes pause (track T4, rule
  R2): the answer stays and its time chip shows its age, and before the first fix the screen keeps "Finding your
  position…". The "Watching where you park" notice alerts only once and is not posted again at each activity change,
  and "You drove away" no longer has the "Start timer" action.
- The line under a saved place takes the colour of its chip: green for a nearby free spot, red for "No free spot";
  only a place without an answer keeps the warning colour.
- The "Retry" chip on Places shows as a coloured pill again, like the other verdict chips; the button style had cleared
  its background.
- Places shows a real answer or a reason for every saved place instead of "Can't check" (track T1): an address point
  on a building, away from the street, was decided as "not on a street". A place whose answer could not be read shows
  the reason and "Retry". Failed checks are now logged, without positions or addresses.
- Profile sync no longer stops when the synced vehicle cannot be read; only the vehicle is skipped.
- The text of a button, a tab, a chip or a list row can no longer be selected by a long press or a drag; text boxes stay
  selectable.
- The Car tab shows the address of a car saved by the first version as plain text ("Avenue louise 218"), not as
  `<b>Avenue louise 218</b>`; phones that were migrated already are repaired when the car is read.
- A short gap of the location (indoors, between fixes) no longer replaces a valid answer with "Can't verify: no GPS";
  the
  message only shows while no position has arrived since the following started.
- The admin web app uses the theme font instead of the browser default, and `admin.parking.pivotsoftwares.com` sends one
  `Strict-Transport-Security` header instead of two: the shared Caddy block now replaces the header the app sends. The
  Caddy change takes effect when `provision.sh` runs again on the server.
- The admin web app shows its pages after the sign-in again. Its container image shipped without
  `_framework/blazor.web.js`, because the image restores the project before its `.razor` files are copied and the SDK
  then skips the package that carries the script; every page stayed blank. The project now sets
  `RequiresAspNetWebAssets`, and the CI smoke test checks that the script is served.
- The shadow comparison counts a question both engines cannot verify for the same reason in the question itself (no
  residents' card) as `Same`; only a side whose source failed or is not fresh makes a pair `NotComparable`. Before,
  every no-card question was `NotComparable`, so the two-week check could never reach 90 % comparable. Rows stored on
  2026-12-04 keep their old class (runbook, "The shadow comparison").
- Parking alerts no longer fire while you sit at home or walk: a trip now counts only after 30 seconds at driving speed
  and 300 m from where it began (or an "in a vehicle" signal from the phone, 15 seconds and 300 m), positions worse than
  25 m and impossible speeds are ignored, a stop in a tunnel or an underground car park is no parking, and one stop is
  reported once, with 10 minutes before the next report (ADR-0033). A parking alert replaces the previous one instead of
  piling up.
- The phone no longer vibrates again and again while you stand near the edge of a zone: a change between covered and
  not covered is announced only when two accurate checks in a row show it, at most once a minute and never while the
  app is off screen, and a move smaller than the accuracy of the position no longer starts a new check.
- Without the "Physical activity" permission the app now notices that you started driving (250 m in 3 minutes), where it
  never did before, so parking alerts work in that case too; very short drives may still be missed.
- A parked phone whose position wobbles by a few metres is no longer taken for moving, so the parking is found three
  minutes after you stop; a single wrong speed reading no longer counts as a moving car, and drives without a speed
  reading are still recognised.
- Battery: the background service asks for the GPS only while a trip is likely (from an "in a vehicle" signal until the
  stop is reported) instead of every second all day, and the live position on the screen stops when the app goes to
  the background and asks for a position every 2 seconds instead of every second.
- The map is faster on phones: following your position no longer pans, reloads and redraws the layers on every fix,
  panning inside the area already loaded no longer fetches the layers again, unchanged layers are not redrawn, and the
  map tiles redraw only when the map stops.
- A signed-in request with a body, such as a JSON `PUT`, is sent again once after the server refuses an expired access
  token, like requests without a body already were. Bodies over 64 KB, or streams that cannot be read twice, are sent
  once and the refusal is returned as before.
- The Home and Work shortcuts on the map no longer sit on a dark rectangle: their shadow is smaller and no longer cut
  off
  by the edge of the scrolling row.
- The parking alert no longer fires in slow traffic or at a red light. The phone now counts as parked only when it
  stays within 15 m of the place where it stopped for 2 minutes, or when it stood still and then went no faster than
  walking for 3 minutes; in that case the alert names the place where the car stopped, not where you walked to.
- The card form refuses a card whose "valid from" date is after its "valid until" date, and a card whose municipality
  is not known, with a message, instead of saving a card that could never cover a spot.
- The "valid from" and "valid until" dates of the card form can be picked again: the calendar opened behind the form,
  so no date could be chosen. A picked date now shows as a short date in the phone's language, without a time, and
  picking it no longer brings up the keyboard; tap the calendar button to change it.
- The Home and Work chips under the search bar use the colours of the app, light or dark, like the car chip, instead of
  a light grey fill whose text could not be read in the dark theme. The other light buttons (car dialog, place dialog,
  "pay" button) follow the dark theme too.
- The Home and Work buttons are readable in light and dark mode; a place that is not set reads "Set home" or "Set work".
- The search bar no longer slides under the status bar on phones with an older system web view.

## [1.0.21] - 2026-11-17

No issue tracker entry exists for this work; it ships in pull request #1.

### Breaking changes

- Android 6.0 is no longer supported: the app needs Android 7.0 or later.

### Changed

- The app was rebuilt on a new technology (.NET MAUI) and gives the same answers as before: they were compared with
  the earlier version at 17 recorded places. The screen, the map, the card, the car, the parking alerts and the timer
  look and work as before.
- The parking alerts take your position from Google Play services and run as a foreground location service with a
  small notification.
- The first launch after the update brings your saved card, car, timer, alerts switch, map layers and location-banner
  snooze over from the earlier version, so updating keeps them.

### Added

- The parking timer survives a restart of the phone and uses exact alarms when allowed.
- Card scan on the phone: "Scan my card" takes a photo (or picks one), reads it with ML Kit on the device and fills only
  the fields it found; the photo never leaves the phone and is deleted after reading.
- Android emulator test and upgrade test of the saved data in CI, and a quality gate workflow for the .NET solution.

### Removed

- The web version (browser, GitHub Pages, service worker) and its development server and CORS proxy. The app calls the
  data services directly.

### Security

- The saved card is stored encrypted on the phone.

# Owner rules: gap analysis and work plan

- Date: 2026-12-07
- Owner: Gihed Annabi
- Status: Done. Every rule below is met (last update 2026-12-22).

The owner set the rules below for the phone app on 2026-12-07. This document records the
status of each rule, answers whether the phone still needs a database, and lists the work in the order it was planned:
smallest and easiest first.

## Rules and their status

| # | Rule | Met? | What is wrong today |
| --- | --- | --- | --- |
| R1 | The phone holds no data; everything comes from the API. | Done (T7) | Since ADR-0043 follow-up A (PR 100) the phone has no database: the encrypted SQLite store, `sqlite-net-pcl`, the profile sync, the device owner and the upstream fallback are removed, and a CI guard fails a Release APK that contains SQLite. The card, places, vehicle, parking session, timer and preferences are account resources on the server, and the phone reads the reference data from the API. It keeps only the session tokens and a few local settings. |
| R2 | Position tracking is consistent and accurate, with no flood of notifications about losing the position. | Done (T4) | On the owner's phone (2026-12-10) the app posts only the quiet "Watching where you park" notice; the noise is the on-screen "Lost the GPS signal" message, shown when fixes pause indoors or at rest. T4 removes it (a stale fix keeps the answer and its time chip), keeps "Finding your position…" before the first fix, makes the notice alert once, starts the service once and sends "You drove away" without "Start timer". The emulator run passed (37 of 37) and the owner confirmed it on the phone after the release. |
| R3 | Detecting that the user stopped and parked is very accurate and consistent. | Done (T9) | The owner confirmed the detection accuracy on 2026-12-18. The state rule and the bus-versus-car rule are in ADR-0046. |
| R4 | The Car tab is usable and user friendly. | Done (T5) | The owner approved it on 2026-12-18. Before T5 the owner found it buggy and confusing. T5 rebuilds the tab to the approved screens: the address as one map button, a timer card, one primary button, and "I left, clear my car" with Undo. |
| R5 | Every screen is user friendly and clear. | Done (T6) | The owner walked the screens and signed off T6 on 2026-12-11. |
| R6 | Places shows a clear answer per saved place. | Done (T1) | The owner approved it on 2026-12-18. Before T1 every saved place showed "Can't check". Cause found on the owner's phone on 2026-12-07: Home and Work keep the point of the address search, which lies on the building, more than 8 m from a street with parking rules, so the decision is "not on a street". The chip hid that reason. The first fix (pull request 89) asked the user to drag the pin onto the street; after seeing it, the owner chose instead to keep the exact address and have the app suggest the nearest free spot for the card. |
| R7 | The app notices when the parked car moves away. | Done (T3) | The parked state ends by itself after a drive (`CarDeparture`, `HandleDroveAwayCommand`); it was cleared only by the "I left" button before. Known limit: a bus or another person's car counts as a vehicle too; with the alerts off nothing is detected. The emulator scenario "drove away" passed on the owner's PC (2026-12-10, 37 of 37 checks). |
| R8 | Positions and the parked, moving and driving states are precise enough to share spot availability later. | Done (T9) | The owner confirmed the accuracy on 2026-12-18. T10 shares only a confirmed stop or drive away with a position on a street segment. |
| R9 | Spot availability never reveals which car or whose car is parked: only available or not. | Done (T10); replaced in part (T11) | For drivers who give a separate consent, ADR-0054 shows the exact space to every signed-in user, by the owner's decision of 2026-12-23. For everyone else, ADR-0045: counters per street segment without an account, shown only from three distinct drivers. The privacy notice was published on 2026-12-19, then `Availability:Enabled` was set for production. |
| R10 | The app offers French, English and Dutch; the language choice is kept on the server and the API answers in it. | Done (T8) | Steps 1 and 2 of ADR-0044 are done (resources of the Car tab, places and spot check; `AppLanguage`). Step 3, the server, is built: `GET` and `PUT /me/preferences`, request localization (the header, then the stored language, then English), `ProblemTexts` and `ErrorTexts` and a filter on every problem answer. Step 4, the phone, is built: the language is kept in `pt.language` and read when the process starts, `Accept-Language` goes to every request to our API, the sign-in, the start and the return to the front settle the phone against the account (the server wins), Account has a language row and sheet, and the notification channel names and notice follow the language. Step 5 is built: the Domain returns codes with typed arguments and one formatter in the Application writes spot answers, notes, tariffs, card messages and timer reminders in the chosen language; the municipality notes are keys in `municipalities.json`; source diagnostics are no longer shown. Step 6 is built: every phone screen reads its texts from resources in the three languages. Step 7 is built: the admin app is in the three languages, with a language menu that saves the account's language. Step 8 is built: the scanner reads all of `src/`. The owner validated the French and Dutch texts on 2026-12-11. |
| R11 | No constant strings in the code; texts live in resources. | Done (T8) | The API host and the server application are scanned since step 3 of ADR-0044 and hold no user text in code (their validator messages and alerts are resources). The notification code of the host (`Features/ParkingDetection`, `Features/Localization`) is scanned since step 4 and its texts are resources. The Domain is scanned since step 5; the decision texts and timer texts are resources (`DecisionTexts`, `TimerTexts`). Since step 6 the whole phone is scanned: view models, Razor components, the host and the Application. The admin app has its texts in resources since step 7. Since step 8 the scanner reads all of `src/` and the folder list is gone; the findings outside the earlier folders were SQL, column types and diagnostics, now marked `not-user-text`. The fallback titles of roadworks and events are no longer stored in English: the parser stores an empty title and the map popup, the spot note and the parking data API (in the request's language) write one by kind; old stored titles go away with the daily refresh. The map status line and the nearby search write failure reasons from the error code in the three languages. |
| R12 | The solution is well organised; large folders use subfolders. | Done (T2) | The folders above 15 files in `src` are split into subfolders by concept and the namespaces follow: the dataset rows of the persistence project, the admin and API authentication, the parking data contracts, the spot check view models, the account persistence, the refresh jobs and the shared view models. The four Hangfire job classes stay in `Features.Refresh` because Hangfire stores the job class name. The architecture test `FolderSizeTests` fails when a folder under `src` or `test` holds more than 15 files; generated migrations and `Resources` folders are exempt. |
| R13 | No data in files of the solution or as raw data in the code, except seeding. | Done (T7) | `Persistence.EntityFrameworkCore/Seeding/city-sectors.json`, `municipalities.json`, `tolerance-sectors.json`, `vehicle-makes.json` and `shadow-points.json` (seed data of the reference data tables, ADR-0043 step 2; no longer embedded in the phone since step 5; `vehicle-makes.json` moved here from `Infrastructure.Upstream/Data/` and is the source `VehicleMakes`, table `reference_vehicle_makes`). The hard-coded `VehicleMakes` list is gone: only the constant `other` remains, and the server and the phone read the makes from the reference data. Nothing remains. |

Rules R1, R10 and R13 contradict accepted decisions: ADR-0009 (the decision stays on the phone), ADR-0015 and
ADR-0018 (the driver's data stays on the phone), ADR-0024 (fall back to the public sources) and ADR-0026. Each track
below starts with a new ADR that supersedes them.

## Does the phone still need a database?

No. Under R1 and R13 the phone keeps nothing that needs a database:

- the card, the places, the favourites, the vehicle, the parking session and the timer move to the API;
- the reference data (sectors, municipalities, tolerances, makes) comes from the API;
- the decision comes from the API (`Api` data mode), so the phone no longer reads the public sources.

What stays on the phone is not application data: the sign-in tokens in the Android keystore (`SecureStorage`), the
scheduled timer alarm held by Android, and short-lived values in memory while the app runs.

The database cannot be removed first: the data it holds must have a home on the server before. Its removal is the
last step of track T7. One design question must be settled in that track's ADR: what the background parking detection
does when the phone has no network at the moment the car stops (for example keep the event in memory and send it when
the network is back, and show "No connection" instead of an answer).

## Work plan, in order

The vehicle catalogue (stage S12) is live since 2026-12-22, and the owner confirmed the model list on the phone:

- The models come from the RDW register (ADR-0048, accepted) through a monthly job, the route
  `GET /api/v1/vehicle-catalogue/makes/{makeCode}/models` and the suggestions of the Vehicle form.
- The makes are seed data and reference data (R13).
- The vehicle is kept with the account only (`/me/vehicle`, T7).

The EEA parser and builder (2b of ADR-0042) are not built: the RDW register replaces the EEA source. Filling in the
fuel, battery and plugs of a model is left for later and needs a new ADR (ADR-0048, decision 6).

The tracks, smallest and easiest first. Every track is one or more pull requests, each with tests, documentation, a changelog
entry and an emulator run where the phone changes.

| Order | Track | Rules | Size | Content | Done when |
| --- | --- | --- | --- | --- | --- |
| T1 | "Can't check" on Places | R6 | Small | Reproduce on the owner's data (logcat, data source log); fix the cause; replace the words with an explanation and a retry; test the mapping of every verdict. | Every saved place shows a real answer or a clear reason. |
| T2 | Folder organisation | R12 | Small to medium, mechanical | Split each folder above 15 files into subfolders by concept (namespaces follow); one project per pull request; no behaviour change. Add a check to the repository rules so new folders stay small. | No folder outside migrations holds more than 15 files. Done: folders split and `FolderSizeTests` added. |
| T3 | Car leaves the spot | R7 | Medium | End the parked state when an "in vehicle" transition comes with a position more than a set distance from the car, or a speed above walking; show "You drove away" once. Unit tests on the rule; emulator scenario with injected transitions and positions. | The car is no longer shown as parked after a drive. |
| T4 | Notifications and tracking noise | R2 | Small to medium | Find which notifications the owner gets (logcat, notification channels); keep one quiet foreground notice; never notify a lost position; debounce alerts. | One notice while watching; no repeated position messages. |
| T5 | Car tab redesign | R4 | Medium | Draw the flow first (mock-ups for the owner): parked, not parked, timer, walk to car, "I left"; then build it with Radzen. | The owner accepts the screens on the phone. |
| T6 | Usability pass of every screen | R5 | Medium, ongoing | Walk every screen of `ui-design.md` with the owner; list problems; fix them in small pull requests. | The owner signs off each screen. |
| T7 | Data on the server, no phone database | R1, R13 | Large | ADR superseding ADR-0009, 0015, 0018, 0024 and 0026. API resources for the card, places, favourites, parking session and timer (encrypted per account like the profile, ADR-0032); reference data (sectors, municipalities, tolerances) in server tables seeded once and refreshed by jobs, served by the API; `Api` mode for everyone and removal of the upstream path from the phone; then removal of `ParkingTracker.Persistence.Device`, the migrations and the profile sync. | The phone has no database and no data files; every value comes from the API. Status: done. Steps 1 to 13 are built; follow-up A (PR 100) removed the device database, the profile sync, the upstream fallback and the migrations, with the APK guard; follow-up B moved the vehicle to `account_vehicles` and removed `/me/profile` (PR 101), then dropped `account_profiles` without a count check by the owner's decision (PR 102). All three were merged on 2026-12-18. |
| T8 | Languages and resources | R10, R11 | Large | `.resx` resources in French, English and Dutch for the phone, the admin app and API messages; every user text moved out of the code; a language setting in Account, stored with the account on the server, with the API answering in it (`Accept-Language` from the stored choice); a test that fails on a new user text written in code. | All three languages work end to end; no user text in code. Done: ADR-0044 steps 1 to 8 are built. |
| T9 | Detection accuracy | R3, R8 | Large, ongoing | A state model (parked, walking, driving) with clear transitions; on-device diagnostics the owner can switch on; field tests on real trips with measured results; thresholds tuned from them. | Measured accuracy agreed with the owner over two weeks of use. Status: done. The state rule, the bus-versus-car rule, the in-memory diagnostics view and the protocol (`docs/operations/detection-field-tests.md`) are built (ADR-0046, Accepted); the owner confirmed the accuracy on 2026-12-18. |
| T10 | Spot availability | R8, R9 | Large | ADR-0045: only "available" or "not available" leaves the server, never a car, account or exact trace; counters per street segment, consent, retention rules; the privacy notice updated before it is switched on. | The owner switches it on after the privacy notice is live (`docs/operations/runbook.md`, "Spot availability"). Status: built, notice live since 2026-12-19, switched on in production settings; the checks on the phone are open. |
| T11 | Occupied spaces | R8, R9 | Large | The driver confirms the exact space of the car; with a separate consent, that space is shown as occupied to every signed-in user (ADR-0054). Two pull requests: the space choice on the phone (private), then everything that shares it. | A confirmed space turns red on another account and white again after the car leaves. Status: built; the privacy notice must be published before the second pull request is merged (`docs/operations/runbook.md`, "Occupied parking spaces"). The checks on the phone are open. |
| T12 | Car park or street | R3, R8 | Medium | Guess a car park from a signal lost while driving near a published one, keep the rules of the street in view, and let the driver correct it (ADR-0055). | A drive into a garage is saved as a car park, and a parking on the street next to one is not. Status: built; ADR-0055 waits for the owner; the checks on the phone are open. |

T3 is built: the rule is in `CarDeparture` (an in-vehicle transition after the car was saved, then a fix at vehicle
speed or, before any exit, a fix more than 150 m from the car, less its accuracy), the `ParkingWatcher` asks it with each
look while the transition is the latest one, and the user sees "You drove away" once. Telling a bus from
the car is done in T9 (the trip origin against the saved car, ADR-0046).

T1 starts the resources: the texts it adds or touches on Places live in `PlacesTexts.resx`, in English only. The French
and Dutch files, the other Places texts ("Your places", "Set home", the edit labels) and the reasons that the Domain
still writes in English (`SpotDecision` details) move in T8.

T7 and T8 are large enough to need their own design, reviewed by `architecture-advisor` before any code, and split
into several pull requests that each leave production consistent (every merge ships).

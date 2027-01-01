# Parking Tracker architecture (.NET MAUI migration proposal)

Status: implemented on branch `chore/maui-migration` (2026-11-16 to 2026-11-17), merged into `main` by its pull
request. The decisions are in [the ADRs](adr/README.md); this page describes the resulting design and how it was
built.

The app now targets .NET 11 with Pivot.Framework 3.2.0. The .NET 10 references below describe the original MAUI
migration. See the [current build requirements](../README.md#build-test-and-docs).

The version that runs now, with the parking data service, Google sign-in and the admin web app, is described in
[architecture-v2.md](architecture-v2.md). Where the two pages differ, that page applies.

## 1. Scope and inputs

The work moves the existing Android app to .NET 10 and .NET MAUI without changing what it does. There is no separate
functional analysis: the current code is the specification.

The Capacitor and web files named below are historical: they were deleted at cut-over (stage 7) and stay readable at
the Git tag `v1.0.11`.

| Input (historical, deleted at cut-over, see tag `v1.0.11`) | What it defines |
| --- | --- |
| `README.md` | Features, the 19 municipalities, data sources, how the app decides |
| `live.js` | All live data access and the decision engine |
| `app.js`, `index.html`, `style.css`, `icons.js` | Screen, map layers, card/car/timer dialogs, permissions, OCR |
| `municipalities.js`, `city-sectors.js`, `sectors.js` | Reference data (City data rebuilt by the `refresh:city-sectors` job) |
| `android/`, `capacitor.config.json` | Application id, signing, permissions, `LocationAccessPlugin` |
| `.github/workflows/android.yml`, `tools/emulator-test.mjs` | Build, emulator test, release (the workflow lives on, rebuilt for MAUI) |

Decisions already made by the owner: Pivot.Framework; MAUI Blazor Hybrid reusing the HTML/CSS and Leaflet; Android
only; install as an update (id `be.parkingtracker.app`, same key, versionCode above 11); keep the saved card.

Assumptions:

| Assumption | If wrong |
| --- | --- |
| Pivot packages 2.1.0 stay readable with the workflow token (public packages) | CI needs a personal access token secret with `read:packages` |
| The installed phone has a 64-bit ARM CPU and Google Play services | A 32-bit-only phone needs `android-arm` in the APK (planned, see section 7); without Play services there is no position (ADR-0002) |
| Capacitor's WebView origin is `https://localhost` | The migration in ADR-0004 finds nothing; the upgrade test fails and shows it |
| Nobody uses the web version | GitHub Pages is not enabled for the repository (checked), so no published site disappears |

## 2. Quality attributes

| Attribute | Target | Where it is argued |
| --- | --- | --- |
| Correctness | Same answers as `live.js` on recorded data; never FREE without live confirmation | 3.2, 6.3 |
| Honesty | Any missing source, GPS worse than ±25 m or older than 15 s, or offline gives CAN'T VERIFY | 5.2 |
| Latency | One check stays within the current per-source timeouts (12 s, 30 s for City PDFs) | 5.2 |
| Background | Parking alert within about 4 minutes of stopping, app off screen, GPS on only during a trip | ADR-0002, ADR-0033 |
| Update safety | The new APK installs over v1.0.11 and keeps the card | 7, ADR-0004 |
| Release safety | No release unless the build and the version and certificate guards pass; the emulator test runs on a developer PC before the merge (ADR-0027) | 6.3, 7 |
| Privacy | Card and car data stay on the phone; only coordinates and bounding boxes go to the public APIs | 6.1 |
| Local verifiability | Domain, Application and Infrastructure build and test on a PC without Android tooling | 3.1, 6.3 |

## 3. Architecture decisions

### 3.1 Architecture pattern and Pivot usage

Pivot's patterns A to D (outbox CQRS, event history, sagas, CRUD aggregates) describe services with a database. This
app has no database, no aggregates with identity and no messaging, so none applies. It uses Pivot's in-process CQRS
only: read-side queries for every decision, and small commands for the settings. This is a deliberate deviation from
the house service frame (SQL Server, Keycloak, RabbitMQ, Blazor Server), which applies to services, not to an offline
mobile client; it needs the owner's acceptance through ADR-0001.

| Package (2.1.0) | Used for | Project |
| --- | --- | --- |
| `Pivot.Framework.Domain` | `Result`, `Result<T>`, `Error` | Domain, Application |
| `Pivot.Framework.Application` | `IQuery<T>`, `ICommand`, handlers, `AddPivotMediator`, `ValidationPipelineBehavior` | Application, App |
| `Pivot.Framework.Tools.DependencyInjection` | `IServiceInstaller` per layer | Application, Infrastructure, App |

Excluded: `Infrastructure.*` (EF Core, SQLite, PostgreSQL, outbox, RabbitMQ, Redis, MongoDB, Hangfire),
`Containers.*` and `Authentication.*`. Pivot 2.x replaced MediatR with its own mediator; there is no MediatR or
AutoMapper dependency. The installed `pivot-application` skill still describes MediatR: the source is the reference.

Illustrative only (C#, Pivot.Framework 2.1.0 APIs verified in the source; not a scaffold):

```csharp
public sealed record DecideSpotQuery(double Latitude, double Longitude, double? AccuracyMeters)
    : IQuery<SpotDecision>;

services.AddPivotMediator(options => options
    .RegisterServicesFromAssemblyContaining<DecideSpotQuery>()
    .AddOpenBehavior(typeof(ValidationPipelineBehavior<,>)));
```

### 3.2 What moves to C#, what stays in JavaScript

Options: (a) port everything except map drawing; (b) keep `live.js` and call it from C#; (c) port the engine but let
JavaScript fetch the map layers. Option (a) wins: (b) keeps the untested engine and CORS problems; (c) fails because
parking.brussels does not allow calls from a page origin (the reason for the dev-server proxy of the earlier version,
deleted at cut-over, see tag `v1.0.11`).

| Concern | Today | After |
| --- | --- | --- |
| Geometry (Web Mercator, point in ring, closest point) | `live.js` | Domain `Geometry` |
| House numbers and street-list rules (`parseHouse`, `parseRule`, `ruleCovers`, `check:`) | `live.js` | Domain `StreetRules` |
| Sector model, tolerance codes, street lookup | `live.js` | Domain `Sector` |
| Zone types, card scope per municipality kind, tunnel exclusion | `live.js` | Domain `ZoneClassifier`, `CardScope` |
| Paid hours, Brussels time, Belgian holidays, tariff text | `live.js` | Domain `PaidHours`, `BelgianHolidays` |
| Decision (`decide`, `decideZone`, `surfaceStatus`, free spots) | `live.js` | Domain `SpotDecider`, `SpotAnnotator`, `SurfaceStatusEvaluator`, `AreaDecider` (pure) and Application handlers that fetch what the decider asks for |
| Texts (headlines, details, notes) | `live.js`, `app.js` | Domain `SpotDecision` and the decider: the same English sentences as plain text (see below) |
| Parking detector | `app.js` | Domain `ParkingDetector` (ADR-0002) |
| Card text parsing | `app.js` | Application `CardTextParser` (ADR-0003) |
| Live sources over HTTP | `fetch` / CapacitorHttp | Infrastructure clients on `HttpClient` |
| Saved data | `localStorage` | `ISettingsStore`: card in MAUI `SecureStorage`, other keys in `Preferences` (ADR-0004) |
| Screen, dialogs, sheet, toasts | DOM code | Razor components using the same markup and `style.css` |
| Map, markers, polygons, WMS, popups | Leaflet | Leaflet in `wwwroot/js/map.js` |

Domain results carry no HTML: a verdict (`Free`, `FreeNow`, `Pay`, `Reserved`, `TimeLimited`, `ParkingDisc`,
`CheckNumber`, `CheckCard`, `CheckSigns`, `CantVerify`) that gives the headline and the colour, and the
explanation, notes and tariff as plain text identical to `live.js` minus its `<b>` tags and HTML escaping. There is
no separate presenter: the sentences are built where the decision is made, which keeps them next to the facts they
state and lets the parity tests compare them one to one. Emphasised segments (the `<b>` parts) are not modelled; the
screen stage adds them only if the design needs them.

The decider is pure and does no input or output. A decision is a chain of `DecisionStep` values: each asks for one
source (`NeedZones`, `NeedRule`, `NeedMailles`, `NeedAddresses`, `NeedSpaces`, `NeedWorks`) together with what to do
with the outcome, or is the answer (`Decided`). `IDecisionStepRunner` in Application fetches what a step asks for
through the ports and passes the result back, success or failure. A source is only asked when the decision needs
it, in the order of `live.js`, so a source that is not needed cannot make the answer fail.

### 3.3 The JavaScript interop boundary

One ES module, `wwwroot/js/map.js`, loaded with `IJSRuntime.InvokeAsync<IJSObjectReference>("import", ...)`, owns the
Leaflet map. Leaflet 1.9.4 is shipped in `wwwroot/lib` instead of loaded from unpkg, so the app starts offline.

| Direction | Calls |
| --- | --- |
| C# to JS | `init(element, view, callbacks)`, `setView`, `setViewAtLeast`, `followTo(lat, lon)`, `fitBounds`, `setMe(lat, lon, accuracy)`, `setPin`, `setCar`, `openCarPopup`, `setTarget`, `drawSurfaces(layer, items)`, `drawPoints(layer, items)`, `showZonesWms(on)`, `clear(layer)` |
| JS to C# (`DotNetObjectReference`, `[JSInvokable]`) | `OnMapClick(lat, lon)`, `OnPinMoved(lat, lon)`, `OnViewChanged(south, west, north, east, zoom)`, `OnPopupAction(kind, id)` |
| Housekeeping | `observeSheet(element)` keeps `--sheet-h` equal to the bottom sheet height; `dispose()` removes the map and every reference, and the component disposes the module and the `DotNetObjectReference` |

Payloads are compact: polygons as arrays of `[lat, lon]` rounded to 6 decimals, a style key per surface (`covered`,
`mixed`, `pay`, …) and popup text already escaped by C#. Map-drawing code holds no rules: colours per style key stay in
`map.js` as today's `KIND_STYLE`. Navigation links (Waze, Google Maps, pay apps, e-mail) open through MAUI `Launcher`.

Texts from services never become markup in the script: a marker label is set with `textContent` (and escaped by C#), and
the popup
buttons are handled by one delegated click listener on the map container, registered in `init` and removed in
`dispose()`.
Speed on a phone: while following, `followTo` pans (without animation) only when the user leaves the inner 60 % of the
view, so a fix every second neither moves nor redraws the map. After the map stops, `MapLayersViewModel` reloads the
layers only when `LayerRules.IsReloadNeeded` says so: the view left the padded area of the last load, the active layers
or
the house-number need changed, or the load is two minutes old (the periodic timer and explicit refreshes always reload).
`drawSurfaces` and `drawPoints` skip a layer whose items equal the last ones drawn, polygons and dots share one canvas
renderer, and the tile layers redraw only when the map stops (`updateWhenZooming: false`, `keepBuffer: 4`).

The position source (`ILocationTracker`) may raise its events on any thread. When fixes pause (indoors, device at
rest) the main screen keeps its answer: the periodic look (`FixWatchdog`) checks again only on a fresh fix, and the
"Checked · time" chip shows the age of the answer. No "lost signal" message exists (owner rule R2).

### 3.4 Reference data

Options: (a) embedded JSON written by the Python tools; (b) generated C# source; (c) download at run time. Option (a)
wins: the data stays diff-able and readable by Python, needs no C# generator, and keeps working offline; (b) makes the
Python tools emit C#, and (c) adds a new hosting need and a new failure mode.

| Before (deleted at cut-over, see tag `v1.0.11`) | After | Written by |
| --- | --- | --- |
| `city-sectors.js` | `src/Infrastructure/ParkingTracker.Persistence.EntityFrameworkCore/Seeding/city-sectors.json` | the `refresh:city-sectors` job (ADR-0043 step 11) |
| `sectors.js` | `.../Persistence.EntityFrameworkCore/Seeding/tolerance-sectors.json` | by hand, checked by `tools/verify_sectors.py` |
| `municipalities.js` | `.../Persistence.EntityFrameworkCore/Seeding/municipalities.json` | by hand |

The JSON keeps today's shapes (`[fr, nl, odd, even, postcode]` rows, `sources` with url, etag, length, lastModified,
sha256). The server seeds them into tables and serves them at `GET /api/v1/reference-data`; the phone reads that answer
through `ApiReferenceData` and embeds no file; tests check that every file loads, that each
City source has a SHA-256, and that the street counts per sector equal those of the JavaScript files at cut-over.

`ApiReferenceData` implements the port `IReferenceData.GetReferenceDataAsync()`, which returns a
`Task<Result<ReferenceDataSet>>`; a failed first load gives `ReferenceData.Unavailable`. `tolerance-sectors.json` keeps
the shape of `sectors.js` (a `louise` object with
`streets`, `sources` and `tolerances`); `tools/verify_sectors.py` reads it. The City JSON is rebuilt by the
`refresh:city-sectors` job and `tools/verify_sectors.py` also checks that it agrees with `tolerance-sectors.json` for
the Louise
sector (the JavaScript copies were deleted at cut-over, see tag `v1.0.11`).

An empty side cell has two meanings: in a sector's street list it means the whole side is covered, in a tolerance
agreement it means the side is not covered. `SectorStreet.EmptyMeansWholeSide` carries this, set by the reader from
where the row comes from.

### 3.5 Android platform services and OCR

Background location, parking alerts, timer notifications and the permission flow: ADR-0002 (own foreground service on
platform APIs). Card photo recognition: ADR-0003 (MediaPicker and ML Kit). Saved data: ADR-0004.

The main activity keeps the Java name `be.parkingtracker.app.MainActivity`
(`[Activity(Name = "be.parkingtracker.app.MainActivity", MainLauncher = true)]`). Otherwise .NET generates a
`crc64…` name, home-screen shortcuts to the old component break, and the emulator test's `am start` fails.

## 4. Component and deployment model

The deployed system is one APK on the phone, talking to public services over HTTPS.

```mermaid
flowchart LR
    driver([👤 Driver with a residents' card])
    app(Parking Tracker<br/>Android app, .NET MAUI<br/>Is this spot free with my card?)
    pb[parking.brussels<br/>WFS / WMS<br/>zones, spaces, mailles]
    bm[Brussels Mobility<br/>rules API and WFS<br/>hours, works, car parks, EV]
    urbis[UrbIS address points<br/>WFS<br/>house numbers]
    bxl[bruxelles.be<br/>official sector PDFs]
    osm[OpenStreetMap<br/>map tiles]
    nom[Nominatim<br/>OpenStreetMap address search<br/>typed text only]
    photon[Photon<br/>komoot address suggestions<br/>typed text only]
    nav[Waze / Google Maps / pay apps]

    driver -->|uses| app
    app -->|street surfaces, spaces, sectors<br/>HTTPS GeoJSON| pb
    app -->|paid hours, roadworks, layers<br/>HTTPS JSON| bm
    app -->|house numbers<br/>HTTPS GeoJSON| urbis
    app -->|unchanged check<br/>HTTPS HEAD / GET| bxl
    app -->|tiles<br/>HTTPS| osm
    app -->|address search<br/>HTTPS JSON| nom
    app -->|address suggestions while typing<br/>HTTPS GeoJSON| photon
    app -->|opens links<br/>Android intents| nav

    classDef person   fill:#fce5cd,stroke:#b45f06,stroke-width:1px,color:#000
    classDef system   fill:#cfe2f3,stroke:#2c5aa0,stroke-width:2px,color:#000
    classDef external fill:#e8e8e8,stroke:#666,stroke-width:1px,color:#000
    class driver person
    class app system
    class pb,bm,urbis,bxl,osm,nom,photon,nav external
```

Inside the app, dependencies point inward: the thin MAUI host composes everything, Infrastructure and the Android code
implement Application ports, Domain depends only on `Pivot.Framework.Domain`. The screens live in a Razor class library
(`ParkingTracker.Shared`) that the host references, so that they can be tested on any operating system.

```mermaid
flowchart TB
    subgraph apk[ParkingTracker.App - Android MAUI host]
        droid[Platforms/Android<br/>location service, notifications,<br/>permissions, OCR, migration]
        prefs[(MAUI SecureStorage: pt.card<br/>Preferences: pt.car, pt.timer,<br/>pt.layers, pt.bgAlerts)]
    end
    subgraph shared[ParkingTracker.Shared - Razor class library]
        ui[Razor page and components per feature<br/>style.css, icons<br/>screen and dialogs]
        mapjs[wwwroot/js/map.js<br/>Leaflet 1.9.4<br/>map drawing only]
    end
    vm[ParkingTracker.ViewModels<br/>view models per feature:<br/>tracking rules, status, layers]
    app[ParkingTracker.Application<br/>Pivot queries and commands,<br/>ports, presenter, card parser]
    domain[ParkingTracker.Domain<br/>rules, geometry, decider,<br/>paid hours, parking detector]
    infra[ParkingTracker.Infrastructure<br/>HttpClient sources,<br/>embedded reference data]

    apk -->|hosts| shared
    ui -->|binds| vm
    vm -->|ISender.Send<br/>in process| app
    ui -->|draws via<br/>JS interop| mapjs
    mapjs -->|map events<br/>JSInvokable| ui
    droid -->|parked: ISender.Send<br/>in process| app
    app -->|uses| domain
    infra -->|implements ports| app
    droid -->|implements device ports<br/>ILocationTracker, ILocationPermissions,<br/>ILinkLauncher, ISensitiveClipboard,<br/>ISettingsStore| app
    vm -->|uses device ports| app
    droid -->|reads/writes<br/>ISettingsStore| prefs

    classDef internal fill:#cfe2f3,stroke:#2c5aa0,stroke-width:1px,color:#000
    class ui,mapjs,droid,prefs,vm,app,domain,infra internal
```

Solution layout (the Pivot.Framework canonical layout, adapted to a mobile client in
[ADR-0006](adr/0006-mobile-client-layout.md)). Every project is organised in feature folders (`Features/<Feature>/`,
with `Features/Shared/` for what several features use); the test tree mirrors `src/`:

```text
ParkingTracker.slnx                everything that builds on any PC (the host is not in it)
global.json                 SDK 11.0.101, rollForward latestPatch
Directory.Build.props       net11.0, nullable, implicit usings, analyzers, StyleCop settings, XML docs
stylecop.json               documentation and using placement rules
.editorconfig               organizational analyzer baseline; test/.editorconfig narrows it for tests
Directory.Packages.props    central versions; Pivot.Framework.* pinned together
nuget.config                nuget.org + GitHub Packages, source mapping Pivot.* -> GitHub
src/
  Core/
    ParkingTracker.Domain          Features/{Cards,Cars,Sectors,Zones,PaidHours,ParkingDetection,SpotDecisions,MapLayers,AddressSearch,Shared}
                                   each with ValueObjects/, Services/ (and Errors/ when needed)
    ParkingTracker.Application     Features/SpotDecisions/{Queries,Services,Abstractions}
                                   Features/Sectors/{Queries,Services,Abstractions}
                                   Features/MapLayers/Queries, Features/AddressSearch/{Queries,Abstractions}
                                   Features/Shared/Abstractions (ISettingsStore, ILinkLauncher, ISensitiveClipboard, ILocationPermissions)
  Infrastructure/
    ParkingTracker.Infrastructure  Features/{Zones,PaidHours,Sectors,AddressSearch,Shared/Http,Shared/Parsing}
                                   Data/*.json (embedded resources)
  Containers/
    UI/
      Core/
        ParkingTracker.Shared      Razor class library: Features/<Feature>/Pages and Components/<Name>/, Features/Shared/{Layout,Components},
                                   wwwroot/{css,js,lib/leaflet}
        ParkingTracker.ViewModels  Features/{SpotCheck,Card,Car,Payment,MapLayers,Welcome,Shared}: view models and the pure UI rules
      Hosting/
        ParkingTracker.App         thin .NET MAUI Blazor Hybrid host (net11.0-android only): MauiProgram, AppServiceInstaller,
                                   Features/{Shared,SpotDecisions} (device ports), Platforms/Android, wwwroot/index.html
test/
  Containers/
    UI/
      Core/
        ParkingTracker.ViewModels.Tests   xUnit, NSubstitute, fake clock
        ParkingTracker.Shared.Tests       bUnit, JavaScript interop in strict mode
  Core/
    ParkingTracker.Domain.Tests
    ParkingTracker.Application.Tests
  Infrastructure/
    ParkingTracker.Infrastructure.Tests   Features/SpotDecisions/Parity holds the parity tests
  ParkingTracker.E2E.Tests         Node project: the Android emulator test (emulator-test.mjs)
  fixtures/                        recorded live responses and expected answers
tools/                      Python data tools, emulator test, parity recorder
```

Each layer has one installer (`ApplicationServiceInstaller`, `InfrastructureServiceInstaller`,
`AppServiceInstaller : IServiceInstaller`) called from `MauiProgram`. Scrutor-based convention scanning
(`BaseServiceInstaller`) is used only for Application and Infrastructure; Android services are registered by hand.
Release builds keep the default partial trimming; full trimming and NativeAOT stay off because the mediator and the
scanning use reflection.

### 4.1 Build the .NET solution

The `Pivot.Framework.*` packages come from GitHub Packages, so restore needs a token. Set two environment variables
in the shell that builds: `GITHUB_PACKAGES_USER` (the GitHub user name) and `GITHUB_PACKAGES_TOKEN` (a GitHub token
with the `read:packages` scope, for example the output of `gh auth token`). `nuget.config` reads them at restore time
and never stores them. Then build and test everything with `python .agent-kit/verify.py`.
The workflow `.github/workflows/dotnet.yml` does the same in CI: restore with the two variables filled from the
workflow actor and token, `dotnet format --verify-no-changes`, a Release build and the tests.

The Android host builds separately from `ParkingTracker.slnx`. To publish it locally, install the `maui-android`
workload, JDK 21 and Android SDK platform 37. Run this command from the repository root.

```bash
dotnet publish src/Containers/UI/Hosting/ParkingTracker.App/ParkingTracker.App.csproj -f net11.0-android -c Release
```

The workflow `.github/workflows/android.yml` restores with the package token and installs the SDK packages using
`InstallAndroidDependencies`. It builds the regular and test-host APKs with the run number as `ApplicationVersion`.
The regular APK uses the release key on `main` and the debug key on pull requests. The test-host APK uses
`-p:EnableTestHooks=true` and the debug key. The workflow runs the version and applicable signing certificate checks.
Run the API 34 emulator tests on a developer PC. The app supports Android 7.0 (API 24) and later.

The live smoke tests (`LiveSourcesSmokeTests`) call each real service once around Avenue Louise 216. They are skipped by
default, so `verify.py` needs no network beyond the feed. Switch them on with the environment variable
`PARKING_LIVE_TESTS=1`, for example:

```bash
PARKING_LIVE_TESTS=1 dotnet test test/Infrastructure/ParkingTracker.Infrastructure.Tests \
  --filter FullyQualifiedName~LiveSourcesSmokeTests
```

### 4.2 Device ports and the screens

The phone is reached through the ports of the Application layer. The thin host implements them with MAUI and Android
APIs; the view models and the tests only see the interfaces.

| Port | Feature folder | What it does | Implemented by |
| --- | --- | --- | --- |
| `ILocationTracker` | `SpotDecisions/Abstractions` | Starts and stops high-accuracy fixes (`GpsFix`: position, accuracy, speed or none, time) and reports them and failures as events | host, fused location |
| `ILocationPermissions` | `Shared/Abstractions` | Reads the foreground and background permission, asks for the foreground one, opens the app's location settings for "Allow all the time" | host |
| `ILinkLauncher` | `Shared/Abstractions` | Opens an address (Waze, Google Maps, store page, website, e-mail) outside the app, or an installed app by its package name | host, MAUI `Launcher` and the launch intent of the package |
| `ISensitiveClipboard` | `Shared/Abstractions` | Copies a personal text (the number plate), marked as sensitive so that Android hides it in its preview, and says whether the phone confirms the copy itself (Android 13+) | host, `ClipboardManager` |
| `ISettingsStore` | `Shared/Abstractions` | Card, parked car, parking timer, parking alerts switch, layer switches, welcome seen, location banner postponement | host, `SecureStorage` and `Preferences` |
| `INotifier` | `ParkingDetection/Abstractions` | Asks for the notification permission (Android 13+), tells whether the "Paid hours" category is on, and shows one parking alert (title, body; a tap opens the app) or the "You drove away" notice (same id, no "Start timer") | host, `NotificationCompat`, channel `parking_alerts` |
| `IAlarmScheduler` | `ParkingDetection/Abstractions` | Schedules the timer reminders (10 minutes before the end and at the end; ids 4101 and 4102), the alerts before the paid hours (ids 4110 to 4237, one per day in turn, planned by `MoveCarAlertPlanner`, ADR-0056) and the card expiry reminders (ids 4240 to 4242, 30, 7 and 0 days before the last valid day at 10:00 Brussels time, planned by `CardExpiryReminderPlanner`), cancels one of the three groups, whole or except an alert that is due, says whether exact alarms are allowed and opens the system screen for them | host, `AlarmManager`: `SetExactAndAllowWhileIdle` when `CanScheduleExactAlarms()`, else `SetAndAllowWhileIdle` (result `AlarmPrecision.Inexact`) |
| `IParkingWatchService` | `ParkingDetection/Abstractions` | Starts and stops the background service that follows the position for the parking alerts | host, foreground service of type `location` |
| `ICardTextReader` | `Cards/Abstractions` | Takes or picks a photo of the card and returns the text on it (`Result<string>`); the user leaving the camera is the failure code `CardScan.Cancelled`, a refused camera and picker `CardScan.Unavailable`, a photo that cannot be read `CardScan.Failed` | host, MAUI `MediaPicker` and ML Kit text recognition (Latin, on the device) |
| `IAppVisibility` | `ParkingDetection/Abstractions` | Says whether the app is on screen, so that a parking alert becomes a message and a check instead of a notification | host, the window events (`Activated`, `Deactivated`, `Stopped`) |

`ISettingsStore` keeps the values of the first version of the app (`pt.card`, `pt.car`, `pt.timer`, `pt.bgAlerts`,
`pt.layers`, `pt.permSnooze`), so that the migration can copy them unchanged (`pt.bgAlerts` is on unless the stored
value is `false`); the welcome flag `pt.welcomeSeen` is new and is not migrated. `ParkingCard` carries the card number
and plate next to the validity data, and `ParkedCar` the position, moment, headline and place. Every call is
asynchronous, because `SecureStorage` is; the store keeps the card in memory after the first read, so a spot check does
not decrypt it again.

The host implements the ports in `Features/<Feature>/` with thin MAUI classes: `FusedLocationTracker` (fused
location of Google Play services in the foreground, high accuracy, one fix per second, no minimum distance),
`MauiLocationPermissions`,
`MauiLinkLauncher`, `AndroidSensitiveClipboard`, `ConnectivityNetworkStatus` and
`SecureValueStorage` / `PreferencesValueStorage`. Everything that can
be tested without a phone sits in `ParkingTracker.ViewModels`: `SettingsStore` and `SettingsJson` (the JSON of
`pt.card`, `pt.car`, `pt.layers`, `pt.permSnooze` exactly as `app.js` wrote it; a card without a municipality reads as
`bruxelles`), the vibration pattern and the test hooks. `PlatformRelay`, a component without markup in the second root
of the web view, joins phone events to the view models, which live in the scope of the web view: a change of connection
goes to `SpotCheckViewModel.HandleConnectivityChangeAsync`, a return to the app to
`LocationPermissionViewModel.RefreshAsync`,
a change between covered and not covered to a vibration. Preferences use their own file (`parkingtracker`), so that the
backup rules can exclude the encrypted card file alone.

The screens are split in two projects. `ParkingTracker.ViewModels` holds everything that is not markup and needs no
browser: the tracking rules (a fix older than 15 s is ignored; a new check after 8 m, 30 s or the first accurate fix;
the
nearest-spot search again after 60 m or 60 s, always for a pin), the status block per verdict, the card summary (shown
in the
menu) with the 30-day expiry warning, the layer zoom levels (zone image zoomed out, street colours from 15, house-number
detail from 16,
spaces from 17), the 700 ms layer debounce and the official-list recheck. View models send queries through `ISender` and
use the ports; they have no MAUI type. `ParkingTracker.Shared` holds the Razor page, the components, `style.css`, the
icon
component and `wwwroot/js/map.js`; every component sits in its own folder with a code-behind. The map module and its
Leaflet 1.9.4 files ship inside the class library (`_content/ParkingTracker.Shared/`), and `MapScript` is the typed face
of
the module's functions.

`Directory.Packages.props` pins five AndroidX packages that MAUI brings (`Collection.Ktx`, `Fragment.Ktx`,
`Lifecycle.LiveData`, `Lifecycle.LiveData.Core.Ktx`, `Lifecycle.Process`) to the versions that Google Play services
Location
lifts their base libraries to; otherwise restore fails with NU1608. Check these pins again whenever MAUI or Play
services
Location is upgraded, and remove the ones the new versions no longer need.

The card scan (ADR-0003) works in three steps. `ReadCardQuery` (Application, `Cards/Queries/ReadCard`) asks
`ICardTextReader` for the text of a photo and passes it to `CardTextParser`, a port of `parseCardText` of the first
version (same patterns and heuristics: number with `8` and `O` repairs, validity range, plate, municipality and City
sector by French or Dutch name, tolerance codes; every pattern has a one-second match timeout), which returns a
`ParsedCard` with only the fields it found. `CardViewModel.ScanAsync` fills just those fields, shows "Filled: ...
Please double-check." or "Could not read the card - please type the fields." and stays silent when the user walked
away; nothing is saved until "Save card". `MlKitCardTextReader` (host, `Features/Cards`) asks for the camera permission
when the user taps the button, captures with `MediaPicker.CapturePhotoAsync` and falls back to `PickPhotoAsync` when
the camera is unsupported or refused, copies the photo to a private cache file, recognises it with
`Xamarin.Google.MLKit.TextRecognition` 116.0.1.9 (with a 30 second limit, after which the scan fails with
`CardScan.Failed`) and deletes the copy, once ML Kit has finished with it, and the picker's temporary file whatever the
outcome; copies left by a killed run are swept at the start of the next scan: no image leaves the phone. Any other
failure of the camera, the picker or the recognition is `CardScan.Failed` and `CardViewModel.ScanAsync` shows it as
"Scan failed: ...". Both handlers that read a text (`ReadCardQuery`, `ParseCardTextQuery`) share one step,
`CardTextReading`, which loads the reference data, runs `CardTextParser` and turns a match timeout into
`CardScan.Failed`. The manifest declares `CAMERA` (and an optional camera feature) and the
`IMAGE_CAPTURE` and `GET_CONTENT` queries; MAUI Essentials brings the file provider the camera writes to. The camera
and the recognition cannot be driven on a CI emulator, so the emulator test checks the parsing through
`ptTest.parseCardText`; the rest needs a check with a real card on a phone.

The payment buttons of a paid spot (`PayAppsViewModel`) open EasyPark or Seety by package name, then the store page
(`market://`), then the website. Nothing is handed to those apps: neither documents a link that fills in a zone, plate
or duration. The manifest lists both packages and the `market` scheme under `queries`, because Android 11 and later hide
an undeclared app; `NavigationLinksTests` compares the packages with `NavigationLinks.PayApps`. When one of them opened,
`TimerOfferViewModel` expects a return: `PlatformRelay` reports it, and the offer replaces the spot details unless a
timer runs or its sheet is open. "Start timer" on a parking alert withdraws the offer, so that only one dialog is open.
Accepting opens the timer sheet and starts nothing. The expected return lives in memory only, so it is lost
when Android closes the app in the meantime.

The parking alerts (ADR-0002) add this to the host, in `Features/ParkingDetection/`:

- `ParkingTrackerLocationService` (`[Service]`, foreground service of type `location`, not exported) shows the permanent
  notice (channel `com.equimaps.capacitor_background_geolocation` and notification id 28351 as the first version, title
  "Parking Tracker", text "Watching where you park, to tell you if it is free or paid.") and lets a
  `BackgroundLocationSession` follow the position in two modes (ADR-0033): idle (no GPS when the Google Play services
  activity transitions are registered, which `ActivityTransitionReceiver` passes on; else balanced power every 60 s and
  100 m, switching to active when two fixes show 250 m of movement) and active (fused provider, high accuracy, 2 s, no
  minimum distance, plus the 15 s loop), which `ParkingModeRule` decides from the detector. The "Physical activity"
  permission (`IActivityRecognitionPermissions`, `MauiActivityRecognitionPermissions`) is asked when the alerts are
  switched on. When the system refuses the
  foreground start (`ForegroundServiceStartNotAllowedException` on Android 12+, or a `SecurityException`) the service
  logs it, stops itself and is not sticky. The session only passes each fix to `ParkingWatcher` (Application,
  `Features/ParkingDetection/Services`), which owns the Domain `ParkingDetector`, looks every 15 seconds whether the
  user has parked and then sends `HandleParkedCommand` from a scope of its own created from the root provider (the
  service runs outside the scope of the web view). The .NET solution tests that logic. `ParkingServiceState`, a
  registered singleton, tells whether the service exists.
- `ParkingAlertCoordinator` (Application) decides whether the service should run (alerts on, foreground and background
  location granted) and starts or stops `IParkingWatchService`; `PlatformRelay` calls it when the app opens and on every
  return to the app, and `CarViewModel` when the alerts switch changes. The service also checks it when the system
  restarts it.
- `AndroidNotifier` (alerts channel, the MAUI `Permissions.PostNotifications` permission), `AndroidAlarmScheduler` plus
  the receiver `TimerAlarmReceiver` (not exported) and `AndroidParkingWatchService`. The receiver picks the channel and
  the title by `ReminderGroup`: the timer channel with "🅿️ Parking Tracker", the paid-hours channel with
  `MoveCarTexts.Title`, or the "Resident card" channel (`parking_card_expiry`) with the title of
  `CardExpiryTexts`. After a paid-hours alert it calls `IMoveCarAlertPlanner.RefreshAsync`, which plans the days
  ahead again (ADR-0056). The alerts, timer, paid-hours and card channels and their notifications are private on the
  lock screen: the text of an alert names the zone and the tariff, and that of a reminder the end date of the card.
- `CardExpiryReminderPlanner` (Application, tested) plans the reminders from the end date of the saved card
  (`CardExpiryPlan`, Domain) when the app opens or comes back to the front, when the network returns, after a card is
  saved, after a boot or an update and after a change of language, and removes them at sign-out. A card that cannot be
  read keeps the planned alarms; no card or no end date removes them. After a save with a reminder ahead the app asks
  for the notification permission. Two limits: a restart removes the alarms and the card comes from the server, so after
  a restart without a connection the reminders return when the app is opened; and a reminder that is due today is kept
  under its id, so an old alarm can stay when the date was changed on another phone and no earlier read succeeded.
- Two phones of one account (ADR-0043): a change of the timer or an edit of the car never brings back a parking that was
  cleared or replaced, and leaving a car never removes one parked later. A car reminder carries the car's time only when
  the server held that car at planning time. When it rings, `ReminderAlarmGuard` reads the car and the timer and stays
  silent only if the saved car as the app reads it, possibly a recent copy, is gone or replaced by a later one (after
  a later parking, a timer reminder still shows while a timer is saved); in every doubt the reminder is shown anyway. A
  return to the app or of the network plans the timer alarms again. Limits: a timer stopped on another phone can still
  ring on this one; and without a connection the app may still take an old copy of a car that another phone cleared as
  saved, so a reminder of a timer set then can stay silent.
- `BootReceiver` (not exported) listens for `BOOT_COMPLETED`, `MY_PACKAGE_REPLACED` and
  `ACTION_SCHEDULE_EXACT_ALARM_PERMISSION_STATE_CHANGED`. It calls `TimerRestorer` (Application, tested), which
  replaces the timer alarms by those of the saved `pt.timer` that are still ahead (without a saved timer they are left as
  they are),
  `IMoveCarAlertPlanner.RefreshAsync` for the alerts before the paid hours,
  `ICardExpiryReminderPlanner.RefreshAsync` for the card expiry reminders, and after a boot or an update
  `ParkingAlertCoordinator.ApplyAsync`, which starts the alert service when the alerts are on and the location is
  allowed all the time. Android may refuse that start from a boot broadcast; the refusal is logged and the service then
  starts at the next launch of the app. Both receivers wait at most 8 seconds for the planners (`BroadcastWork`), because
  the system limits how long a broadcast may take.
- Home screen widget (ADR-0057): `CarWidgetReader` decides what it says and `CarWidgetUpdater` when it is drawn again
  (both Application, tested). The host implements `IParkedCarWidget` with `AndroidParkedCarWidget` (`RemoteViews`, and
  one inexact alarm with request code 4310 at the next change). `ParkedCarWidgetProvider` is exported and answers the
  system's update, placing and removal of widgets; `CarWidgetAlarmReceiver` is not exported. `MauiProgram` creates the
  updater in every process, so that it follows the session and the plan of the alerts. A tap sends the extra
  `OPEN_CAR` to `MainActivity`, which hands it to `LaunchRequests`. Android keeps the last drawn text.
- The manifest declares `FOREGROUND_SERVICE`, `FOREGROUND_SERVICE_LOCATION`, `POST_NOTIFICATIONS`,
  `SCHEDULE_EXACT_ALARM` and `RECEIVE_BOOT_COMPLETED`; the service and the receivers are declared by their attributes. A
  timer started without exact alarms still runs, with inexact alarms, and the system screen where the user allows exact
  alarms opens (owner decision, ADR-0002).

The car dialog holds the parking alerts switch and the timer (presets 30 min, 1, 2 and 3 h, minutes from 5 to 1440,
start, stop); the form starts with the maximum stay of the zone of the last answer when it is known and no timer runs,
as `app.js` did. The timer line above the status block and the chip ("1h05 left", late within 10 minutes of the end,
"Time is over") follow the clock every 30 seconds. `HandleParkedCommand` decides the spot, saves the car, and sends one
notification "icon + headline" with the explanation, the tariff and, when parking is not free in a known zone, the
nearest free spot, with the texts of `app.js`. A decision that fails becomes "Can't verify right now" ("Unexpected
error: ..."), which is saved and notified like any other answer.

## 5. Data and integration design

### 5.1 Domain types

| Type | Kind | Invariants and notes |
| --- | --- | --- |
| `GeoPoint` | record struct | Degrees only; the range check (latitude -90..90, longitude -180..180) is done where coordinates enter, by the query validator |
| `GpsFix` | record | Point, accuracy (m), speed, time; the accuracy rule (≤ 25 m) is in `SpotDecider`, the age rule stays with the `ParkingDetector` |
| `HouseNumber`, `HouseRange` | records | Number plus optional lower-case letter; `LowKey`/`HighKey` as `keyLow`/`keyHigh`; a range is a pair of keys |
| `SideRule`, `SideRuleKind`, `EmptyCellMeaning`, `StreetSide` | record, enums | `All`, `None`, `Ranges` or `Condition` (`check:` text); `SideRule.Parse` returns `Result` (`SideRule.InvalidRange` for an unreadable range, where `live.js` throws) and reads an empty cell by an `EmptyCellMeaning` taken from the row's `EmptyMeansWholeSide` |
| `RuleSet`, `StreetRules`, `ToleranceRule`, `SectorModel` | records, class | The parsed rules per street; `SectorModel.Build` returns `Result` (`Sector.InvalidRule`); street lookup by normalised French and Dutch name; `RuleSetsFor` applies sector rules only in the City of Brussels and tolerance rules only in their municipality with the card's code |
| `GeoBox`, `MercatorPoint`, `SurfaceShape`, `ClosestPoint` | record structs, record | Web Mercator conversions, distance, point-in-ring, closest point and bounds of a street surface; `SurfaceFilter` excludes tunnels and viaducts |
| `SectorDefinition`, `SectorStreet`, `ToleranceAgreement` | records | From reference data; lookup by normalised French and Dutch names |
| `Municipality`, `MunicipalityKind` | record, enum | `Streets`, `Mailles`, `Whole`, `Wsl`, `Unknown` |
| `ParkingCard` | record | Municipality, sector, tolerances, mailles, lims and the validity dates (`CardPeriod`); `CardState` says valid, or why not. The card number and plate are optional fields of the record, kept as typed (plate in capitals); the `pt.card` JSON is the settings store's job |
| `ZoneSurface`, `ZoneType`, `ParkingRule` | record, enum, record | Live data; `ZoneType`: `Free`, `Payable`, `Derogation`, `Disk`, `Residents`, `Reserved`; `ZoneClassifier` gives the type and detects events; `PaidHours`, `BelgianHolidays`, `BrusselsTime` and `TariffText` answer paid-now, next start and the tariff text from `ParkingRule`. `ZoneSurface` reads the rule code from `ZoneId1`, or `zoneid1` when that is missing |
| `SectorMaille`, `ReservedSpace`, `AddressPoint`, `AssignedAddress`, `WorkItem` | records | Live data from the other sources; `AddressAssigner` ties address points to the street surface they face (corner ambiguity and number outliers left out) |
| `DecisionContext`, `SpotQuestion`, `DecisionStep` | records | What a decision knows (card, municipality, street lists, official-list status), the question (place, accuracy, moment, online) and the chain of steps described above |
| `SurfaceStatus`, `SurfaceKind`, `FreeSpot` | records, enum | Per-surface status for the map layer and the nearest covered spots (`AreaDecider`) |
| `ParkingDetector` | class | Fed good `GpsFix` values (≤ 25 m) and `MotionTransition` values, asked `GetParkedFix(now)` and told `AcknowledgeParked(now)`; no clock inside. A trip counts when confirmed (30 s at 5.5 m/s and 300 m, or an in-vehicle transition, 15 s and 300 m). After it the user has parked when walking starts after leaving the vehicle, when the phone stays within 25 m for 3 minutes while fixes keep coming, or when it stood still for 20 s and then stayed at walking pace for 3 minutes and got 40 m away; the car's stop is reported, once, with a 10 minute cooldown (ADR-0033) |
| `CarDeparture` | static class | Pure rule `HasLeft(car, vehicleEnteredAt, vehicleExitedAt, lastGoodFix, lastVehicleFix)`: the user has driven away when an in-vehicle transition came after the car was saved and a fix after it is at vehicle speed (above 2.5 m/s, as `ParkingDetector` decides) or, before any exit from the vehicle, more than 150 m from the car, less its accuracy (a far fix after an exit is a walk). `ParkingDetector` exposes `VehicleEnteredAt`, `VehicleExitedAt`, `LastGoodFix` and `LastVehicleFix` for it |
| `MotionActivity`, `MotionTransition` | enum, record | The physical activities the detection uses (in a vehicle, on a bicycle, walking, running, still) and one change of them with the moment it happened |
| `SpotDecision`, `Verdict`, `SpotStatus` | record, enums | Verdict (headline and colour), plain-text detail, notes, tariff, the zone reading (surface, rule, why the rule is missing) and the reserved space; `CantVerify` carries why in its detail |
| `ParkedCar`, `ParkingTimer`, `LayerSettings` | records | Same JSON as `pt.car`, `pt.timer` and `pt.layers`; `ParkingTimer` plans the two reminders |
| `CarPark`, `ChargingPoint`, `MailleOption`, `AddressMatch` | records | Map layer markers, the sector list of the card form and the address search answer (point, full name, short label and locality); values are kept as the services wrote them because the map only prints them |
| `OfficialListStatus` | record | `Ok`, `Changed`, `Unverified`, checked time; re-check every 6 h, after 1 min when not ok. Kept in memory by `IOfficialListChecker` (singleton), not persisted; the comparison rules (headers, content hash, PDF signature) are in the record |

Expected failures use Pivot `Result`/`Error` with dotted codes (`ParkingBrussels.Unavailable`, `Urbis.BadResponse`,
`City.DocumentChanged`). A failed source is not a failed query: the handler turns it into a `CantVerify` decision,
because the user must see that answer. `Result.Failure` from a query means invalid input (for example coordinates out
of range, caught by `ValidationPipelineBehavior`).

### 5.2 Live sources

| Port | Source | Timeout |
| --- | --- | --- |
| `IParkingBrusselsClient` | `ows.parking.brussels` WFS: `GetZonesAsync` (`regulation_zones`), `GetSpacesAsync` (`on_street`), `GetMaillesAsync` (`permit_secteurs_mailles`), `GetMailleOptionsAsync` (the same layer without shapes: zone code and names, for the card form) | 12 s |
| `IAddressPointsClient` | `data.mobility.brussels` `bm_urbis:urbadm_adpt` | 12 s |
| `IParkingRulesClient` | `api.mobility.brussels` `regulations_rules`, per zone code or all, at a moment | 12 s |
| `IMobilityLayersClient` | `data.mobility.brussels` roadworks and events (`GetWorksAsync`), car parks (`bm_parking:parkingpublic`, `GetCarParksAsync`) and EV charging (`bm_equipment:evse`, `GetChargersAsync`) | 12 s |
| `IAddressSearch` | `nominatim.openstreetmap.org` search, `countrycodes=be`, bounded to the Brussels box, `Accept-Language: fr`, up to 8 matches with `addressdetails=1` (label and locality), at most one request per second and repeated questions answered from memory; only the typed text is sent | 12 s |
| `IAddressSuggestions` | `photon.komoot.io/api/` (`PhotonClient`, ADR-0041), `lang=fr`, bounded to the Brussels box, up to 5 suggestions (label and locality), asked while the user types (3 characters or more, after 300 ms); a failure is silent; only the typed text is sent | 12 s |
| `ICityDocumentsClient` | `www.bruxelles.be` PDFs: `GetHeadersAsync` (HEAD), then `DownloadAsync`, which returns whether the content is a PDF and its SHA-256, not the bytes, when headers differ | 12 s / 30 s |

Two small ports complete the decision: `INetworkStatus` (online or not) and `ISettingsStore` (section 4.2). Request
addresses, response
parsers and the HTTP-status failure live in Infrastructure as pure code (`SourceRequests` and `SourceResponse` under
`Features/Shared/Http`, the parsers under `Features/Shared/Parsing` and the feature folders), and the typed
`HttpClient` clients that use them (`ParkingBrusselsClient`, `AddressPointsClient`, `ParkingRulesClient`,
`MobilityLayersClient`, `CityDocumentsClient`, `NominatimClient`, `PhotonClient`, internal to Infrastructure) are
registered by
`InfrastructureServiceInstaller` with `IHttpClientFactory`. The limit of time is applied per call (`SourceTimeouts`:
12 s, 30 s for the PDF download), so a timeout (`<Source>.Timeout`, `<name> timed out`) is told apart from the caller's
cancellation, which is always rethrown; a lost connection gives `<Source>.Unavailable` (`<name> unreachable`). Requests
carry the generic User-Agent `ParkingTracker/1.0` and `Cache-Control: no-cache, no-store`. `ICityDocumentsClient` only
fetches (HEAD returns any status; the download returns the PDF flag and SHA-256); the comparison stays in
`OfficialListChecker`. A parser that cannot read an answer gives
`<Source>.BadResponse` with the message `<name>: unexpected answer`; an HTTP error gives `<Source>.Unavailable` with
`<name> HTTP <status>`, as `live.js` worded them.

Rules kept from `live.js`: no caching between checks (`no-store`), no retries (a timeout gives CAN'T VERIFY), WFS
requests with `srsName=EPSG:3857` and an EPSG:4326 bounding box, tunnels and viaducts excluded, disabled surfaces
ignored. Typed clients are registered with `IHttpClientFactory`; Android uses its native message handler. GeoJSON is
read with `System.Text.Json` into small DTOs; NetTopologySuite is not needed for the few geometry operations used.
Connectivity comes from MAUI `Connectivity` through an `INetworkStatus` port; time from `TimeProvider`.

### 5.3 Spot decision flow

The main read path: a GPS fix or a pin becomes one query; the pure decider asks for its sources one step at a time, in
the same order as today, and ends with the verdict.

```mermaid
sequenceDiagram
    participant UI as Razor page or location service
    participant M as Pivot mediator + validation
    participant H as DecideSpotQueryHandler
    participant S as ISettingsStore
    participant C as Live clients
    participant D as SpotDecider (Domain)
    UI->>M: Send(DecideSpotQuery)
    M->>H: Handle (valid input)
    H->>S: card
    H->>C: official-list check when stale (in memory)
    H->>D: Begin(question)
    D-->>H: step: needs zones
    H->>C: zones
    C-->>H: Result per source
    H->>D: Resume(result)
    D-->>H: steps: rule, mailles, addresses, spaces, roadworks, in turn
    D-->>H: Decided(verdict, texts, notes, tariff)
    H-->>UI: Result<SpotDecision>
```

### 5.4 Background parking alert

```mermaid
sequenceDiagram
    participant G as Fused location
    participant S as Location service (Android)
    participant W as ParkingWatcher
    participant PD as ParkingDetector
    participant M as Pivot mediator
    participant N as INotifier
    participant PR as PlatformRelay
    G->>S: fix every 2 s (active mode only)
    S->>W: Observe(fix)
    W->>PD: Observe(fix)
    loop every 15 s
        W->>PD: GetParkedFix(now)
    end
    PD-->>W: Parked (confirmed trip, then walking, or 3 min still)
    W->>M: Send(HandleParkedCommand), own scope from the root provider
    M->>M: decide spot (a failure becomes can't verify), save pt.car
    alt app not on screen
        M->>M: nearest free spot (not free, known zone)
        M->>N: NotifyAsync(icon + headline, explanation, tariff, nearest spot)
    else app on screen (IAppVisibility)
        M-->>W: ParkedOutcome(OnScreen)
        W-->>PR: ParkedOnScreen, PlatformRelay shows a toast and checks the place
    end
```

When the user drives away from the saved car, `ParkingWatcher.CheckAsync` sends `HandleDroveAwayCommand` (own scope,
outside
the lock) at each look while the detector holds an in-vehicle transition and a fix after it that was not asked yet. The
handler reads the car, applies `CarDeparture.HasLeft` and, when true, clears the timer with its alarms, the car, and then
the alerts before the paid hours, as "I left" does. It notifies "You drove away" (`CarTexts.resx`), or with the app on
screen returns `OnScreen`, and the watcher
raises
`DroveAwayOnScreen`: `PlatformRelay` passes it to `DroveAwayOnScreenResponder`, which shows the toast and reads the car
again. Once the parked state ended for a transition it is not asked again, and the car is gone, so the message comes
once.
Known limit: a bus or another person's car is also "in vehicle", so it ends the parked state too (left to the detection
accuracy work, T9); with the parking alerts off the service does not run, so nothing is detected and "I left" still
works.

The activity transitions (`ActivityTransitionReceiver`) reach `ParkingWatcher.ObserveActivity` the same way; the watcher
drops a fix older than 30 seconds and the session switches between idle and active by `ParkingWatcher.DecideMode`.

The service starts when parking alerts are on and the location is allowed all the time, and stops when either is not
true (`ParkingAlertCoordinator`); it keeps running when the app goes to the background. As in the first version, the car
is saved either way, but when the app is on screen (`IAppVisibility`: the window is active) no notification is sent:
`PlatformRelay` shows the toast `🚗 Parked: <headline>`, reads the saved car again and, unless the user is followed
already, checks the place.

### 5.5 Persisted data

Since ADR-0043 (follow-up A) the phone persists no driver data. The card, places, parking session, preferences and
vehicle live on the server ([architecture-v2.md](architecture-v2.md) 5.11) and the phone holds them in memory only. What
stays on the phone:

- the session tokens, in the Android keystore (`SecureStorage`);
- the alarms the phone scheduled (`AlarmManager`);
- the device preferences in `Preferences` (file `parkingtracker`): the alerts switch (`pt.bgAlerts`), the permission
  snooze (`pt.permSnooze`), the welcome mark (`pt.welcomeSeen`) and the language (`pt.language`), plus the marker
  `pt.leftoverRemoved` of the deletion below.

**Shared car** (ADR-0058). One account can let a second account use its parked car. The server keeps the link in
`car_shares`, which goes with either account when it is deleted. Four `/me/car-share` routes make and end the link,
and `GET /me/parking-session/answer` gives the second person the answer, decided by the engine in the API (133 MiB
after 200 answers with a small data set, limit 224 MB). On the phone, `ICarShareStore` holds the side in memory and
`ICarDecider` chooses between that answer and the decision on the phone. The rules are in
[architecture-v2.md](architecture-v2.md) 5.17.

**Leftover data of earlier releases.** The migration of the Capacitor data (ADR-0004, ADR-0008) and the device database
(ADR-0026) are removed with their code. `LeftoverDataCleanup` runs once at the first start of this release, in the
background (`HostApplication`), and deletes the device database and its journal files, `pt.dbKey`, the old keys of the
card, car, timer, appearance, navigation app, layers and client configuration, the markers of the old migrations and of
the move, and the web storage of the first version. It never touches the four device preferences above. The details are
in [architecture-v2.md](architecture-v2.md) 5.8.

## 6. Cross-cutting concerns

### 6.1 Security and privacy

No sign-in, no back end, no secrets in the app. The card stays on the phone. Requests carry coordinates and bounding
boxes only, as today, with a generic `User-Agent`. Cleartext HTTP stays off. Popup and status texts are escaped by
Razor or by C# before they reach Leaflet. Release signing secrets stay in GitHub secrets.

### 6.2 Observability and resilience

`Microsoft.Extensions.Logging` to logcat; the emulator test keeps logcat. Unhandled .NET exceptions and Blazor's error
UI count as test failures. Resilience is honesty, not retries: any failed source gives CAN'T VERIFY with the reason.

### 6.3 Test strategy

| Level | What | Where | Runs |
| --- | --- | --- | --- |
| Unit | Geometry, street rules, holidays (fixed years incl. Easter), paid hours across DST, zone types, card scope per municipality kind, parking detector with synthetic tracks, card text parser | `test/Core/ParkingTracker.Domain.Tests`, `test/Core/ParkingTracker.Application.Tests` | locally and CI |
| Parity | For 17 recorded places (Avenue Louise 216, Place du Châtelain with a City card and with two mailles cards, Etterbeek, Uccle, Saint-Josse, a tunnel, a red zone, a reserved space, a `check:` street, a limit between house numbers, outside paid hours, a holiday, City list changed, a failed source, poor GPS) plus a free-spot search and two map areas: the C# answer equals the `live.js` answer, and the C# code asks for exactly the requests `live.js` made | `test/fixtures/parity`, `test/Infrastructure/ParkingTracker.Infrastructure.Tests/Features/SpotDecisions/Parity` (they need the parsers and the handlers together) | locally and CI |
| Integration | Clients against recorded responses through a stub `HttpMessageHandler`: URLs, parsing, filters, timeouts, error mapping; reference data loading | `test/Infrastructure/ParkingTracker.Infrastructure.Tests` | locally and CI |
| Live smoke | Clients against the real services, trait `Live` | Infrastructure tests | on demand, not a gate |
| Device | Emulator test: Release APK with test hooks | `test/ParkingTracker.E2E.Tests/emulator-test.mjs` on a developer PC (ADR-0027) | before merging a change the app can show |
| Upgrade | Capacitor build (tag `v1.0.11`), then MAUI build over it | `test/ParkingTracker.E2E.Tests/upgrade-test.mjs` on a developer PC (ADR-0027) | before merging a change to what the app deletes or keeps on the phone |

Stack: xUnit, FluentAssertions, NSubstitute (owner's choice; FluentAssertions 8 has a commercial licence for commercial
use), `Microsoft.Extensions.TimeProvider.Testing` for the clock. Test names `Method_Scenario_ShouldExpectation`.

The parity fixtures were recorded once by `tools/parity/record.mjs` (at tag `v1.0.11`; network needed): it ran `live.js`
in Node 22 or later with `window`, `navigator` and
`fetch` stubbed and a fixed clock per scenario, and wrote into `test/fixtures/parity/<scenario>/` a `scenario.json`
(the inputs, the answer `live.js` gave as status, title, plain-text detail, notes and tariff, and the result of the
official-document check) and one `<hash>.json` per HTTP request, keyed by method and address. City PDFs are stored as
their SHA-256 and a PDF flag, not as bytes. Two scenarios use simulated answers, marked `simulated`: parking.brussels
answering HTTP 500, and the City answering with a different document. The parity tests replay the files through fake
ports that build each address with the production `SourceRequests`, so a request that `live.js` did not make fails the
test, and so does one it made that the C# code did not. The recorder and `live.js` were deleted at cut-over (they are at
tag `v1.0.11`); the
fixtures stay as regression data.

Emulator test changes (the `emulator-test` and `upgrade-test` jobs named below were removed from `android.yml` by
ADR-0027; both tests now run on a developer PC):

- The test APK is the Release configuration published with `-p:EnableTestHooks=true`. That constant enables WebView
  debugging and registers `window.ptTest`, which calls `[JSInvokable]` C# hooks. The release APK is built without it.
  Trimming and AOT are the same as in the published build.
- Steps kept: install with `-g`, grant permissions, launch, find the `webview_devtools_remote_<pid>` socket, CDP. The
  test
  lives in `test/ParkingTracker.E2E.Tests` (Node 22 built-ins only, see its README).
- The hook logic is plain C# in `ParkingTracker.ViewModels` (`TestHookService`, `TestHookScript`) with unit tests; only
  the
  `[JSInvokable]` bridge and the registration in `PlatformRelay` are conditional on the `TEST_HOOKS` constant, and the
  host
  project leaves those files out of a build without `EnableTestHooks`.
- `localStorage` seeding becomes `ptTest.setCard(json)`; `window.PT.decide` becomes `ptTest.decide(lat, lon, acc)`;
  `liveFreeSpots` becomes `ptTest.freeSpots(...)`; the plugin check becomes `ptTest.platformStatus()` (service,
  notification permission, foreground and background location).
- `ptTest.screenState()` returns `{ tracking, me: { lat, lon, acc, ageSeconds } | null, title, sub, busy }`; the test
  prints it
  after `setCard` and in the detail of a failed GPS or screen check, and re-sends the emulator fix every 2 seconds while
  it
  waits for the position. `FusedLocationTracker` logs the start, a failure (at warning level) and the first fix (with
  its age).
  It depends on Android and Play services, so it has no unit test; this emulator test is its coverage.
- The on-screen check reads `.hero-title` and `.hero-sub`, which the Razor markup keeps.
- New checks (done in stage 5b): no .NET unhandled exception in logcat and the Blazor error UI hidden.
- Parking alerts (stage 6a, proven by CI). The setup grants `POST_NOTIFICATIONS` with `pm grant` and
  allows exact alarms with `appops set be.parkingtracker.app SCHEDULE_EXACT_ALARM allow`. `ptTest.platformStatus()` also
  returns `service`, `notifications` and `exactAlarms`; `ptTest.startTimer(minutes)` starts a timer below the 5-minute
  minimum of the form. The test checks: the foreground service is running (`dumpsys activity services
  be.parkingtracker.app` lists `ParkingTrackerLocationService` with `isForeground=true`) and its notice is shown; a
  background parking alert (stand the phone about 490 m up Avenue Louise, so that the trip is not anchored at its end;
  inject entering a vehicle with `ptTest.injectTransition`, because an emulator produces no activity transitions
  (ADR-0033); drive the emulator GPS with `adb emu geo fix <lon> <lat> 0 10 <knots>` steps 2 s and about 24 m apart,
  above 20 km/h, to number 216; inject leaving the vehicle and walking; press Home, wait up to 4 minutes, read
  `dumpsys notification --noredact` for the title "Free for you here"), then that the saved car shows as the car chip;
  and the
  timer (a 1-minute timer, Home, wait up to 2.5 minutes for the text "Your parking time is over."). The `emulator-test`
  job allowed 40 minutes, which these checks (about 8 minutes) did not exceed.
- Upgrade job (stage 6c, proven by CI; until ADR-0027 the job `upgrade-test` of `android.yml`, parallel to the
  emulator test): the job creates a throwaway PKCS12 key with `keytool`, builds the Capacitor debug APK from the
  checkout of the tag `v1.0.11` in the subfolder `capacitor/` (`npm ci`, `npm run build`, `npx cap sync android`,
  `./gradlew assembleDebug` with `VERSION_CODE=1`; a debug build has web view debugging on, because Capacitor's
  `webContentsDebuggingEnabled` defaults
  to the debuggable flag), and re-signs it and the test-hooks APK of the build job with that key (`resign-apk.sh`:
  `zipalign`, `apksigner`). It fails when the MAUI versionCode (the run number) is not above 1 (`version-code.sh`,
  `aapt2`). `upgrade-test.mjs` installs the Capacitor APK, launches it, writes `pt.card`, `pt.car`, `pt.layers`,
  `pt.bgAlerts` and `pt.permSnooze` into the `localStorage` of `https://localhost` through CDP (`webview-cdp.mjs`),
  waits until the web view data on disk mentions the card (`run-as ... grep`, at least 12 seconds, as Chromium writes
  after a delay), force-stops, starts the old app once more and waits 15 seconds (so that LevelDB recovery or compaction
  writes `.ldb` table files, as for a real user), force-stops again and records the files of `Local Storage/leveldb`
  (`run-as ... ls -la`). Then it installs the MAUI APK with `adb install -r`, launches it and checks through
  `ptTest.getCard()` and `ptTest.getCar()` that the old card and car are not kept (ADR-0043: the phone keeps no driver
  data, so the saved values are no longer read or moved), that the sign-in screen is shown and that `#firstRunScreen` is
  not. Report and logcat go to the artifact `upgrade-report`. The script was adapted for follow-up A and has not been
  run since; run it on the developer PC before the change is merged.

## 7. Infrastructure footprint and platform dependencies

No servers. CI on GitHub-hosted Ubuntu runners, same workflow file `.github/workflows/android.yml`:

| Job | Steps | Permissions |
| --- | --- | --- |
| build | Check out the repository, install the SDK from `global.json`, JDK 21, the `maui-android` workload and Android SDK platform 37 using `InstallAndroidDependencies`. Restore with the GitHub Packages environment variables and publish the signed APK and test-hooks APK. | `contents: read`, `packages: read` |
| release | only on `main`, only if the build passed; `gh release create v1.0.<run_number>` | `contents: write` |

No job starts the app: the emulator test and the upgrade test run on a developer PC (ADR-0027).

Signing and version (MSBuild properties of `dotnet publish -f net11.0-android -c Release`). The workflow passes the
signing ones as environment variables of the publish step, which MSBuild reads as properties, so the passwords are never
on a command line; the keystore is decoded to `$RUNNER_TEMP`:

```text
ApplicationId=be.parkingtracker.app
ApplicationVersion=$VERSION_CODE              # github.run_number, must stay above 11
ApplicationDisplayVersion=1.0.$VERSION_CODE
AndroidPackageFormats=apk
RuntimeIdentifiers=android-arm;android-arm64;android-x64
AndroidKeyStore=true
AndroidSigningKeyStore=$ANDROID_KEYSTORE_PATH
AndroidSigningKeyAlias=$ANDROID_KEY_ALIAS     # parkingtracker
AndroidSigningKeyPass=$ANDROID_KEY_PASSWORD
AndroidSigningStorePass=$ANDROID_KEYSTORE_PASSWORD
SupportedOSPlatformVersion=24                 # Android 7.0
```

Guards in the build job (scripts in `tools/ci/`, which find the newest Android build-tools like
`test/ParkingTracker.E2E.Tests/version-code.sh` and read the latest release with the workflow token, `contents: read`):

- `github.run_number` is per workflow file: renaming or replacing `android.yml` restarts it at 1 and breaks updates,
  so the file keeps its name. `version-guard.sh` fails if the versionCode of the new APK (`aapt2 dump badging`) is not
  above the number N of the latest release tag `v1.0.N`.
- `certificate-guard.sh` downloads `ParkingTracker.apk` of the latest release (`gh release download`) and fails if its
  signing certificate SHA-256 (`apksigner verify --print-certs`) differs from the one of the new APK. It is skipped for
  pull requests that have no secrets (forks), whose APK is signed with the debug key.
- Third-party actions are pinned to commit SHAs; each job has `timeout-minutes`; release never runs on a branch build.

Locally, `.agent-kit/config.json` gets a `verify` list that runs `dotnet test` on the three test projects, because
`verify.py` would otherwise build the whole solution, including the MAUI project, which needs the Android workload.

## 8. Decision index

| ADR | Decision | Why |
| --- | --- | --- |
| [0001](adr/0001-migrate-to-dotnet-maui-blazor-hybrid.md) | MAUI Blazor Hybrid on Pivot.Framework; logic in C#; JSON data; parity tests; retire PWA | Owner's goal, keeps the design, makes the engine testable |
| [0002](adr/0002-use-own-android-foreground-service-for-location-and-notifications.md) | Own foreground service, fused location, AlarmManager | Full control of background behaviour, one dependency |
| [0003](adr/0003-read-card-photos-with-ml-kit-on-device.md) | MediaPicker and ML Kit | Fast, offline, no CDN |
| [0004](adr/0004-migrate-saved-data-from-the-capacitor-webview-once.md) | One-time copy from the old WebView origin to Preferences (reading part superseded by ADR-0008) | Keeps the card across the update |
| [0008](adr/0008-read-capacitor-data-from-leveldb-with-a-web-view-fallback.md) | LevelDB files first, hidden web view as fallback | Fast normal path, safe against a format change |

Left out on purpose: local database, caching of live data, offline answers, iOS, a web version, sign-in. Any of them
would need its own ADR.

## 9. Migration and rollout

Nothing reaches users until the branch is merged into `main`, because only `main` publishes. The stages below are
separate pull requests into `chore/maui-migration` (or separate reviewed commits), each green before the next.

1. **Skeleton.** `global.json`, `Directory.*.props`, `nuget.config`, solution, the three class libraries and test
   projects, installers, `.agent-kit/config.json` verify list. Done when `python .agent-kit/verify.py` passes locally
   with Pivot 2.1.0 restored from GitHub Packages, and no non-selected Pivot package is in `project.assets.json`.
2. **Reference data.** Python tools write and read JSON; embedded resources and loader tests. Done when
   `python tools/build_city_sectors.py --check` (deleted, ADR-0043 step 11) and `python tools/verify_sectors.py` pass on
   the JSON, and the loader
   tests match the street counts of the JavaScript files.
3. **Domain and parity.** Port the rules and decider; record parity fixtures from `live.js`. Done when every parity
   scenario gives the same verdict, title and text as `live.js`, and holiday, paid-hours, geometry, rule and detector
   tests pass.
4. **Infrastructure.** HTTP clients and the official-list check. Done when fixture tests cover every source's URL,
   parsing, filters, timeout and error mapping, and the opt-in live smoke tests pass once by hand.
5. **App shell and UI.** Stage 5a (done): the device ports, the missing sources, `ParkingTracker.ViewModels`,
   `ParkingTracker.Shared` with `map.js` and the Leaflet files, and their tests. Stage 5b (done, proven by
   CI): MAUI project, `MainActivity` name, the Android implementations of the device ports and of the
   settings store, the composition root, the test hooks, the E2E project and `maui-android.yml` (merged into
   `android.yml` at stage 7). CI builds the APKs on
   the branch. Done when the emulator test's answer and screen checks pass on the new app.
6. **Platform services, OCR, migration.** ADR-0002, ADR-0003, ADR-0004, ADR-0008. Stage 6a (parking alerts,
   notifications and timer; done, proven by CI): the foreground service, `INotifier`,
   `IAlarmScheduler`, the boot receiver, the car dialog switch and timer, and the emulator checks above. Stage 6b
   (card photo scan; done, the parser proven by CI): `ICardTextReader`, `CardTextParser`, `MlKitCardTextReader` and
   the scan button of the card dialog. Stage 6c (migration of saved data; done, proven by the upgrade job and the
   owner's phone): `LegacyDataMigration`, the LevelDB parser and the hidden web view
   fallback (ADR-0008), the start-up gate and the upgrade job and script of section 6.3. Removed by ADR-0043 follow-up A
   (see 5.5). Done when the emulator test's
   background parking alert and timer checks pass and the upgrade test shows the card kept.
7. **CI and cut-over** (done: the branch run is green, and on 2026-11-17 the owner installed the APK over v1.0.11
   on the phone with the card kept). Final `android.yml` (version and
   certificate guards, test-hooks build, release on `main` only) replaces `maui-android.yml`; deleted: `android/`,
   `capacitor.config.json`, `package.json`, `package-lock.json`, `sw.js`, `manifest.webmanifest`, `index.html`,
   `style.css`, the root JavaScript and icon files, `tools/dev-server.mjs`, `tools/build-web.mjs`,
   `tools/emulator-test.mjs`, `tools/parity/record.mjs` and `tools/make_icons.py`; the two Python data tools now work
   on the JSON only; `README.md` rewritten for the .NET app (install, build, test, data tools; no web version) and
   the changelog entry written. The upgrade job builds the Capacitor app from the tag `v1.0.11`. Done when the branch
   run is green and the owner installs the APK over v1.0.11 on the real phone and sees the card. Then the pull request
   to `main`; its first run publishes `v1.0.<run_number>` above 11.

Rollback: the previous APK cannot be installed over a higher versionCode without uninstalling. If the MAUI release is
broken, publish a fixed build; as a last resort rebuild the Capacitor code from the tag with a higher versionCode.

## 10. Risks and open questions

| Risk | Mitigation |
| --- | --- |
| Behaviour drift in the port | Parity fixtures from `live.js`; emulator answers at known places |
| Saved card lost on update | ADR-0004 migration, upgrade test, re-entry fallback |
| Update refused (versionCode or key) | Same workflow file, version and certificate guards |
| Release-only defects (trimming, AOT) | Test build is the Release configuration |
| Large map layers slow over interop | Compact payloads; measure at zoom 15 in the emulator; reduce by viewport if needed |
| OSM tiles refused from the new WebView origin | Screenshot check in the emulator test; set a tile `referrerPolicy` or user agent if needed |
| Android-only code not buildable locally | Keep it thin behind ports; CI on every branch push via `workflow_dispatch` |
| Pivot skill drift (MediatR) | APIs verified in `AnnabiGihed/Pivot.Framework` source and package 2.1.0 |

Owner answers (2026-11-16):

1. The phone has Google Play services; fused location applies (ADR-0002).
1. The workflow token is tried first for the Pivot packages (`permissions: packages: read`); a `read:packages`
   secret is added only if that fails.
1. The timer asks for the exact-alarm permission (ADR-0002).
1. The card is stored in `SecureStorage`, excluded from Android backup (ADR-0004).
1. Stages are reviewed commits on `chore/maui-migration`.

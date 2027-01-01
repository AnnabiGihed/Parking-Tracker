# Parking Tracker 🅿️

An Android app (.NET MAUI, Blazor Hybrid) for Brussels residential parking cards (*carte riverain / bewonerskaart*).
It tells you whether you can park **for free with your card** where you are now, or where you drop a pin,
and sends you to the nearest covered street in **Waze** or **Google Maps**.

**Status: Production.** Owned by Gihed Annabi ([AnnabiGihed](https://github.com/AnnabiGihed) on GitHub; use the
issues of this repository).

## Build, test and docs

Parking Tracker targets .NET 11 and uses Pivot.Framework 3.2.0. Install .NET SDK `11.0.101` or a newer patch from
the same feature band. The Android app requires Android 7.0 (API 24) or later.

```bash
export GITHUB_PACKAGES_USER=<your GitHub user name>
export GITHUB_PACKAGES_TOKEN="$(gh auth token)"
python .agent-kit/verify.py
```

The token must be able to read packages, because the `Pivot.Framework.*` packages come from GitHub Packages. The
Android app builds only in CI (it needs the `maui-android` workload); the solution on a PC holds everything else,
with its unit tests. Documentation: [docs/architecture.md](docs/architecture.md) (design, build and CI),
[docs/architecture-v2.md](docs/architecture-v2.md) (back end, sign-in and admin app; the phone has no database),
[docs/reference/configuration.md](docs/reference/configuration.md) (the settings and secrets of the API),
[docs/reference/ui-design.md](docs/reference/ui-design.md) (the design of the phone screens) and
[CONTRIBUTING.md](CONTRIBUTING.md) (rules for contributions).

## Features

- **Account (S5, S9)**: signing in with Google is required to use the app (the app opens on the sign-in screen), and
  the app keeps you signed in without a connection (a spot check needs one); view your account, sign out or delete
  your account in the Account tab. See the
  [mobile sign-in settings](docs/reference/configuration.md#mobile-sign-in-build-settings) for build overrides.
- **My card** (🪪): type your card details or **scan a photo** of the card (text recognition on the phone fills in the
  number, plate, sector and validity dates). The card is saved in your account on the server; the phone keeps no
  database and no copy of it. It warns you 30 days before the card expires, with a link to e-mail the renewal.
- **Live position** (📍): follows your GPS and shows **FREE ✓** / **PAY** as you drive. Your phone vibrates when the
  status changes (after two accurate checks in a row, at most once a minute, and only while the app is on screen). The
  position stops when the app goes to the background.
- **Pin**: tap anywhere on the map (or search an address) to check that spot. You can drag the pin.
- **Nearest free spot** (🟢): the closest street surface covered by your card, computed from the server's parking
  data, with Waze / Google Maps buttons.
- **Live street colours** on the map (zoom in): green = free with your card, amber = partly (check the number),
  red = pay, dark red = red zone (card never valid), blue = parking disc, teal = free for everyone.
- **Reserved spaces**: every on-street space from parking.brussels. Standing on a delivery bay, disabled (PMR),
  taxi, EV-charging, car-sharing… space gives **RESERVED** (no card allows it); reserved spaces nearby are listed;
  30/60-minute and shop & go zones give **TIME LIMITED**.
- **Roadworks & traffic events** (Brussels Mobility / Osiris): warned at your spot and shown on the map.
- **Public car parks** (capacity, height, operator, phone) and **EV charging points** as map layers (🗂️ switches).
- **Taken spaces**: drivers can choose to show their exact space; it is then a red point on the map for every signed-in
  user. A white point means "no information", not "free" ([ADR-0054](docs/adr/0054-show-the-exact-space-of-a-consenting-drivers-car-to-signed-in-users.md)).
- **Car park or street**: the app says when the car is probably in a public car park, and you can correct it.
- **My car** (🚗): save where you parked, tap the exact parking space on the map, see it again, walk back with Google
  Maps.
- **Shared car** (switched off until its privacy notice is published): two accounts use one parked car. The second
  person sees the place, the timer and whether the car may stay, never your card or plate
  ([ADR-0058](docs/adr/0058-share-one-parked-car-between-two-accounts-through-a-link.md)).
- **Parking alerts** (on by default, switch in 🚗 My car): when you stop after driving, the app saves where the car
  is, checks the spot and notifies you ("Free for you here", "Paid parking" with the price and the nearest free
  spot, "Reserved space"…) even when the app isn't on screen. It runs as a foreground location service with a small
  persistent notification; allow location **all the time** for it to work reliably. Allow **Physical activity** too:
  the phone then tells the app when you start driving, and the GPS runs only during the trip. Without it the app checks
  your position every minute at low power, which costs more battery and misses very short trips.
- **Paid hours alert**: a notification 30 minutes before the paid hours start where the car is parked, every paid day.
- **Brussels low-emission zone**: says whether your passenger car may drive in the zone and until when, from rules the
  server publishes; information only.
- **Resident card expiry**: a notification 30 and 7 days before the last valid day of your card, and on that day.
- **Home screen widget**: the street of your parked car, whether it is free there, and the timer or the start of the
  paid hours.
- **Parking timer**: notification 10 minutes before the end and at the end; it survives a restart of the phone.
- **Pay** buttons open the EasyPark or Seety app, or its store page or website when it isn't installed. You pay, and
  enter the zone and duration, in that app. "Copy plate" copies your saved number plate so you can paste it there, and
  when you come back the app offers the parking timer.

## Install on the phone

1. On the phone, open [the latest release](https://github.com/AnnabiGihed/Parking-Tracker/releases/latest) and tap
   **ParkingTracker.apk**.
2. Open the downloaded file. Android asks to allow installing from your browser ("install unknown apps"): allow it,
   then **Install**.
3. Open **Parking Tracker** and allow location, then **Allow all the time** in Android's location settings.
4. Add your parking card.

Install a new version over the old one: your card, places, car and timer are in your account on the server, so they
stay. A version from before the accounts kept them on the phone only, and the current release doesn't bring them over:
enter your card again. Every push to `main` that changes more than documentation builds, tests and publishes a new APK
(`.github/workflows/android.yml`). Android 7.0 or later is needed.

## All 19 municipalities

Choose the municipality that issued your card in 🪪. How the app decides depends on what each one publishes:

| Municipality | Card valid in | Data the app uses |
| --- | --- | --- |
| City of Brussels | your sector: street + house-number lists | 10 official sector PDFs → `city-sectors.json` (rebuilt by the `refresh:city-sectors` job) |
| Anderlecht, Auderghem, Berchem-Sainte-Agathe, Evere, Forest, Ganshoren, Ixelles, Jette, Koekelberg, Molenbeek-Saint-Jean, Saint-Gilles, Schaerbeek, Watermael-Boitsfort, Woluwe-Saint-Pierre | the areas ("mailles") printed on your card — tick them in 🪪 | parking.brussels `permit_secteurs_mailles` (daily) |
| Etterbeek | green zones of the whole municipality | zone rules (daily) |
| Woluwe-Saint-Lambert | blue zones everywhere; green/grey only in your neighbourhood | neighbourhoods not published → **CHECK YOUR CARD** in green/grey zones |
| Uccle | green and blue zones of your sector | sectors not published → **CHECK YOUR CARD** |
| Saint-Josse-ten-Noode | not documented | → **CHECK YOUR CARD** |

Whether a zone accepts residents' cards at all comes from the zone rules (Brussels Mobility API, read daily):
`DEROGATION` (green, grey, some orange) and `DISK` (blue) zones accept your card in your sector, residents-only
spaces too; `PAYABLE` zones (red, most orange) never do. Street-list conditions written in words (e.g. "côté parc")
give **CHECK THE SIGNS** with the City's wording.

Map: zoomed out you see the official zone colours (parking.brussels map server); from zoom 15 the streets are coloured
for your card; from 16 with house-number detail; from 17 the individual parking spaces.

## Tolerance zones

The City of Brussels has agreements with neighbouring municipalities. For the Louise sector, the
[Ixelles – Louise agreement](https://www.bruxelles.be/sites/default/files/bxl/accord%20limitrophe%20Louise%20-%20Ixelles.pdf)
opens about 40 extra Ixelles streets, but **only if your card carries the code `BXL_LIM_IXL_LOUISE`**.
Tick it in the card form if your card has it. Ask the City if you are not sure.

## Where the information comes from

The server reads the public sources on a schedule and checks each new version before it publishes it. At every check,
the app asks the server (`api.parking.pivotsoftwares.com`) for the parking data of the spot.

| What | Source | Server refresh | Oldest data the app accepts |
| --- | --- | --- | --- |
| Street surface under the car, its municipality and zone colour | parking.brussels (`regulation_zones`) | every night | 36 hours |
| House numbers and where they are | Brussels Region UrbIS address points (`bm_urbis:urbadm_adpt`) | every night | 36 hours |
| Areas ("mailles") of the residents' cards | parking.brussels (`permit_secteurs_mailles`) | every night | 36 hours |
| Paid days and hours, price, free minutes, max stay, fine for each zone | Brussels Mobility API (`parking/regulations_rules`) | every night | 36 hours |
| Reserved spaces (delivery, PMR, taxi, EV…) | parking.brussels (`on_street`) | every night | 36 hours |
| Roadworks and traffic events | Brussels Mobility (`bm_osiris:chantiers_actu`, `bm_traffic:events`) | every hour | 3 hours |
| Car parks and EV charging points (map only) | Brussels Mobility (`bm_parking:parkingpublic`, `bm_equipment:evse`) | every night | 7 days |
| Streets and numbers of the City of Brussels cards | the City's official sector documents (no API publishes them) | documents checked once a month; sector lists rebuilt when one changes, the tolerance list updated by hand | 45 days since the last successful check |
| Car models of the Vehicle form | Dutch vehicle register, RDW open data ([ADR-0048](docs/adr/0048-pick-the-car-model-from-the-rdw-register.md)) | every month | no limit |

The phone gets the rest itself:

- **Your position**: the phone's GPS (Google Play services), checked again every 8 m or 30 s while the app is on
  screen. The parking alerts also use it in the background.
- **Address search**: Nominatim (OpenStreetMap), when you search.
- **Address suggestions**: Photon (komoot), after 3 characters and a short pause.
- **Map images**: OpenStreetMap, and the zone colours of parking.brussels when you zoom out.
- **List of areas in the card form**: parking.brussels.
- **City documents, on an admin's phone only**: when the City's website refuses the server, that phone fetches the
  documents and sends them to the server ([ADR-0053](docs/adr/0053-let-the-admins-phone-deliver-the-city-documents.md)).
- **Public holidays and "is it paid now"**: computed on the phone.

The app shows **CAN'T VERIFY** instead of FREE or PAY when it has no internet, when the server doesn't answer or its
data is too old, when the GPS is worse than ±25 m, or when the position is older than 15 s. If only the paid hours are
missing or too old, the app assumes they apply and says so; where the zone colour alone doesn't settle the rule
(orange zones, for example), it shows **CAN'T VERIFY**. For missing roadworks it adds a note. More detail is in
[docs/architecture-v2.md](docs/architecture-v2.md#53-data-ownership-and-freshness), section 5.3. The licence and
credit of the vehicle data are in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## How it decides

1. parking.brussels gives the street surface you are on (street, municipality, zone colour).
   Red zone → pay. Unregulated → free for everyone. Event zone → follow the signs.
2. The sector list applies on City of Brussels territory, the tolerance list (if your card has the code) on Ixelles
   territory.
3. Each official address point is linked to the street surface it faces. Corner addresses about as close to two
   streets, and numbers that don't fit their neighbours, are left out.
4. The nearest house number on your street and side gives odd/even and the number, checked against the ranges.
5. If covered and not-covered numbers are both within GPS accuracy (at least 12 m) of the spot, it shows
   **CHECK THE NUMBER** instead of guessing.

Always check the street signs: works, delivery zones, disabled spots and other local rules still apply.

## CI tests

The MAUI host builds only in CI ([docs/architecture.md](docs/architecture.md), section 4.1). The emulator test, the
upgrade test and the budget check run on your PC with the APKs CI built
([test/ParkingTracker.E2E.Tests](test/ParkingTracker.E2E.Tests/README.md),
[ADR-0027](docs/adr/0027-run-the-app-on-a-developer-pc-not-in-ci.md)). On a PC you need the .NET SDK named in
`global.json`. The emulator test cannot sign in with Google: it checks the sign-in screen, then seeds a dummy session
through a hook that exists only in the test-hooks APK (CI fails a Release build that contains it); the real sign-in is a
manual check in the [runbook](docs/operations/runbook.md).

## Run the back end locally

The back end (the parking data API, [docs/architecture-v2.md](docs/architecture-v2.md)) runs on your PC through the
Aspire AppHost. You need the .NET SDK named in `global.json`, Docker running, and the Pivot.Framework feed credentials
in `GITHUB_PACKAGES_USER` and `GITHUB_PACKAGES_TOKEN` (a token with `read:packages`) for the first restore.

```bash
dotnet tool restore
dotnet run --project src/Containers/Aspire/Hosting/ParkingTracker.AppHost --launch-profile https
```

In Visual Studio, set `ParkingTracker.AppHost` as the startup project and use the `https` profile. The dashboard opens
at `https://localhost:17214`. The first run downloads the `postgis/postgis` image, generates the database password
and keeps it in the AppHost's user secrets, and the `migrate` resource applies the migrations before the API starts.
The AppHost also starts the `jobs` host (Hangfire on the local superuser, which creates its `hangfire` schema itself).
It also starts the `shadow` host, the hourly comparison of the phone's engine on the live upstream and on the
published data (it stores its rows in `shadow.comparisons`).
It starts the `admin` host as well. It needs the Google Web client ID and secret in its user secrets
(`Authentication:Google:ClientId` and `ClientSecret`) and your Google `sub` in `Admin:Subjects`. Without them, every
request answers 500.
The API's reference page (Scalar, Development only) is the "API reference" link on the `api` resource. The tests that
need PostgreSQL start their own container through Testcontainers, so `dotnet test` also needs Docker.

The server side (provisioning, deployment, rollback, backups, and the three secrets of the sign-in with the rotation of
the token signing key) is in the [back-end runbook](docs/operations/runbook.md), which also covers the admin web app at
`admin.parking.pivotsoftwares.com` (Google sign-in, an allow-list of admins and a read-only job dashboard).

## Check the street data

```bash
python tools/verify_sectors.py
```

It downloads the official City of Brussels PDFs (needs network and `pdftotext`, which comes with Git for Windows) and
compares every street and number range with `tolerance-sectors.json` and `city-sectors.json`. It prints
`ALL MATCH ✓` when everything is identical, and tells you which document fingerprints to put in
`src/Infrastructure/ParkingTracker.Persistence.EntityFrameworkCore/Seeding/tolerance-sectors.json` when the
City publishes a new version. To add another sector, copy the `louise` block in that file, fill in the streets
and set `area` to a box that contains them all.

## Signing key

The key is in `signing/` on the PC that created it (not in git) and in the repository secrets
`ANDROID_KEYSTORE_BASE64`, `ANDROID_KEYSTORE_PASSWORD`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`. Back up
`signing/`: without it, a new APK can't update the installed app (you'd have to uninstall it first). The workflow
refuses to publish when the versionCode is not higher than the latest release's or the signing certificate differs.

## Project layout

The .NET solution follows the Pivot.Framework layout adapted to a mobile client; the tree is in
[docs/architecture.md](docs/architecture.md#4-component-and-deployment-model) (section 4) and the reasons are in
[ADR-0006](docs/adr/0006-mobile-client-layout.md). Contribution rules are in [CONTRIBUTING.md](CONTRIBUTING.md), the
changes in [CHANGELOG.md](CHANGELOG.md).

## Tooling deviations

| Rule | Deviation | Reason | Record |
| --- | --- | --- | --- |
| StyleCop SA1514 | Switched off in `.editorconfig` | The region convention forbids the blank line it asks for | [ADR-0005](docs/adr/0005-waive-stylecop-sa1514-for-the-region-convention.md) |
| CA1716 | Namespaces not checked (`analyzed_symbol_kinds`) | The mandatory `Features/Shared` folder names a Visual Basic keyword; the app is C# only | [ADR-0007](docs/adr/0007-narrow-ca1716-to-exclude-namespaces.md) |

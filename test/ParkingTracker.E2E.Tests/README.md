# Parking Tracker E2E tests

The Android emulator test, the upgrade test and the budget check of the .NET MAUI app. The emulator test replaces
the API end-to-end test of a service ([ADR-0006](../../docs/adr/0006-mobile-client-layout.md)) and ports the emulator
test of the earlier Capacitor app.

These tests run on a developer PC, never in CI
([ADR-0027](../../docs/adr/0027-run-the-app-on-a-developer-pc-not-in-ci.md)). CI only builds the APKs. Put the results
of the runs in the pull request description:

- the emulator test before you merge a change that the app can show;
- the upgrade test before you merge a change to what the app deletes or keeps on the phone;
- the budget check before you close a stage that adds weight to the app.

## Prerequisites

- Node.js 22 or later (no packages to install).
- The Android SDK with `platform-tools`, `emulator` and `system-images;android-34;google_apis;x86_64`, and
  `ANDROID_HOME` set to its folder.
- An API 34 emulator with Google APIs (for example a `pixel_6` device), booted.
- The APKs: the `apks` artifact of an `android.yml` run (`ParkingTracker.apk`, the Release build, and
  `ParkingTracker-test.apk`, the same code with test hooks). The host builds only where the `maui-android` workload is
  installed, which is why CI builds them.

## Run it

```bash
gh run download <run-id> -n apks -D apk
node test/ParkingTracker.E2E.Tests/run-emulator-test.mjs   # reads apk/ParkingTracker-test.apk
```

## What it checks

- Install with `-g`, launch `be.parkingtracker.app/be.parkingtracker.app.MainActivity`, find the
  `webview_devtools_remote_<pid>` socket and talk to the web view over the Chrome DevTools Protocol.
- `window.ptTest` (setCard, getCard, decide, freeSpots, officialList, platformStatus, screenState, startTimer,
  parseCardText, seedReferenceData, getCar, seedSession, clearSession, setClientConfig,
  setLanguage) reaches the app's own C# code. The answers at Avenue Louise 216 and Place du
  Châtelain, the official-list check, the permissions and the nearest free spot are compared with the expected values.
- The reference data (ADR-0043 step 5): the phone embeds no sector, municipality or tolerance file and the dummy
  session cannot ask the API for them, so the test fills the memory copy with `ptTest.seedReferenceData` from
  `test/fixtures/reference-data/reference-data.json` (the API answer for the seed files; the test
  `ReferenceDataFixtureTests` keeps it equal, and `PT_UPDATE_FIXTURES=1` rewrites it). It also checks that the APK
  lists no such file. The account resources need a real session, so the API stores are covered by the unit tests.
- The card scan (ADR-0003): `ptTest.parseCardText` reads a recognised sample card text (number with a misread `8`,
  validity range with an en dash, plate, sector, tolerance code) with the same parser the scan uses. The camera and the
  picker cannot be driven on a CI emulator, so taking a photo and the ML Kit recognition itself are not covered here;
  they need a check on a phone.
- Mandatory sign-in (architecture-v2 5.9). A fresh install shows the sign-in screen
  (`#signInScreen`) and no main screen. `ptTest.setClientConfig` pins the minimum app version and `ptTest.seedSession`
  stands in for a Google sign-in (an emulator cannot do one), after which the main screen shows. The data source
  fallback of the earlier releases no longer exists (ADR-0043): the phone always uses the API. A minimum version of
  99.0.0 shows the update screen (`#updateRequiredScreen`), and `ptTest.clearSession`
  returns to the sign-in screen. The test-hooks APK is built with the development Web client ID.
  The session hooks exist only in the test-hooks APK; the real Google sign-in is a manual
  check ([runbook](../../docs/operations/runbook.md), "Check the phone release by hand").
- The language (ADR-0044, steps 4 to 6): `ptTest.setLanguage('nl')` keeps and applies Dutch without the server (the session
  is a dummy one) and the page loads again with `lang="nl"`; the Car tab shows its Dutch label; `dumpsys notification` lists
  the Dutch name of the alerts channel; the spot answer on the screen at Avenue Louise 216 is Dutch (ADR-0044, step 5:
  title "Gratis met je kaart" and the Dutch detail); the Places tab title ("Je plaatsen") and the map layers button
  ("Kaartlagen"), the scan button of the card form in the Account tab ("Scan mijn kaart") and the titles of the
  notifications, navigation and privacy rows of the Account tab ("Meldingen", "Navigatie-app", "Privacy en gegevens")
  are Dutch (step 6); after a force-stop and a start in airplane mode the app is still in Dutch; then
  `setLanguage('en')` brings English back. The scenario runs before the update-required step and needs the test-hooks
  APK of this branch.
- The screen (`.hero-title`, `.hero-sub`) shows the answer for the emulator GPS position.
- Parking alerts (ADR-0002): the foreground service of type location is running with its notice; after a short drive
  above 20 km/h and a stop at Avenue Louise 216 with the app in the background, the notification "Free with your card"
  appears (`dumpsys notification --noredact`, up to 4 minutes) and the car chip shows the saved car; a 1-minute timer
  gives the notification "Your parking time is over.". The setup grants `POST_NOTIFICATIONS` and allows exact alarms
  with `appops`.
- No JavaScript error, no unhandled .NET exception in logcat, the Blazor error UI (`#blazor-error-ui`) is hidden, the
  app did not crash.

The report goes to `emulator-report/` (`summary.md`, `report.json`, screenshots, `logcat.txt`, `crash.txt`); the exit
code is 1 when a check fails.

Run the test through `run-emulator-test.mjs`. On a freshly booted emulator, Google Play services updates its own
modules a few minutes after start; when that lands while the app is in the background, the location provider
disappears, the system's GNSS code can deadlock and the system watchdog restarts the Android framework, app included.
When the first run fails and its logcat holds `WATCHDOG KILLING SYSTEM PROCESS`, the wrapper waits for the system to
boot again, uninstalls the app and runs the test once more; the first report is kept in `emulator-report/attempt-1/`.
Any other failure, and a second restart, fail the check.

## Upgrade test

`upgrade-test.mjs` proves that the update from the Capacitor version to the MAUI version starts cleanly. The phone
keeps no driver data any more
([ADR-0043](../../docs/adr/0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md)),
so the saved values are not read or moved: the app opens on the sign-in screen and deletes what the old version left.
It needs two APKs of the same app id signed with the same key, the MAUI one with the higher
versionCode: the Capacitor debug build of the Git tag `v1.0.11`, the last Capacitor release (web view debugging on)
and the MAUI test-hooks build.
`resign-apk.sh` signs both with a throwaway key and `version-code.sh` prints a versionCode. Both scripts need
`ANDROID_HOME`, echo each stage and report every failure as an `::error::` line on stderr.

```bash
export UPGRADE_KEY_PASSWORD=changeit
keytool -genkeypair -keystore upgrade.p12 -storetype PKCS12 \
  -storepass "$UPGRADE_KEY_PASSWORD" -keypass "$UPGRADE_KEY_PASSWORD" \
  -alias upgrade -keyalg RSA -keysize 2048 -validity 2 -dname "CN=upgrade test"
# build the Capacitor app from the tag v1.0.11 (needs Node 22 and JDK 21):
git worktree add ../parking-capacitor v1.0.11
(cd ../parking-capacitor \
  && npm ci && npm run build && npx cap sync android \
  && cd android && VERSION_CODE=1 ./gradlew assembleDebug)
bash test/ParkingTracker.E2E.Tests/resign-apk.sh \
  ../parking-capacitor/android/app/build/outputs/apk/debug/app-debug.apk \
  upgrade/capacitor.apk upgrade.p12 upgrade
bash test/ParkingTracker.E2E.Tests/resign-apk.sh path/to/ParkingTracker-test.apk \
  upgrade/maui-test.apk upgrade.p12 upgrade
node test/ParkingTracker.E2E.Tests/upgrade-test.mjs upgrade/capacitor.apk upgrade/maui-test.apk
```

What it checks:

- The Capacitor build installs, runs in the origin `https://localhost`, and takes `pt.card`, `pt.car`, `pt.layers`,
  `pt.bgAlerts` and `pt.permSnooze` in `localStorage` through the devtools protocol (`webview-cdp.mjs`).
- The test waits until the web view data on disk mentions the card (`run-as` on the debug build; Chromium writes a few
  seconds after the change), then force-stops the app.
- It starts the old app once more and waits 15 seconds, so that LevelDB recovery or compaction writes `.ldb` table files
  as it does for a real user, then force-stops it again and records the files of the web view storage
  (`run-as be.parkingtracker.app ls -la 'app_webview/Default/Local Storage/leveldb'`) in the report.
- The MAUI build installs over it with `adb install -r` and a higher versionCode.
- Through `ptTest.getCard()` and `ptTest.getCar()`: the old card and car are not kept on the phone; the sign-in screen
  (`#signInScreen`) is shown and the first-run flow (`#firstRunScreen`) is not.
- No JavaScript error, no unhandled .NET exception in logcat.

The report goes to `upgrade-report/` (`summary.md` with the file list and the table of checks, `report.json`, `logcat.txt`,
screenshots); the exit code is 1 when a check fails.

## Budget check

`budget-check.mjs` compares the Release APK of a base commit and a head commit against the budget of
[ADR-0026](../../docs/adr/0026-store-the-drivers-data-with-sqlite-net-pcl-on-the-phone.md): at most 8 MB more APK size
(1 MB = 1,048,576 bytes) and at most 300 ms more cold start on the API 34 emulator. Take both APKs from the `apks`
artifacts of the `android.yml` runs of the two commits; the runs of `main` are signed with the same key, so they compare
like for like.

```bash
gh run download <base-run-id> -n apks -D budget/base
gh run download <head-run-id> -n apks -D budget/head
cd budget
node ../test/ParkingTracker.E2E.Tests/budget-check.mjs size base/ParkingTracker.apk head/ParkingTracker.apk
node ../test/ParkingTracker.E2E.Tests/budget-check.mjs cold-start base/ParkingTracker.apk head/ParkingTracker.apk
```

Run the commands from the folder that holds the APKs: the script accepts APK paths inside the working directory only.

`cold-start` runs the base, then the head, then both again. Each run uninstalls `be.parkingtracker.app` (its data on
the emulator is lost), installs the APK with `adb install -g` and starts it cold six times with `am start -W -S`. The
first start, which creates the database, is discarded, and the run keeps the median `TotalTime` of the other five. The
script reports the second round and prints every start to stderr. The exit code is 1 when the head is over budget, and
2 on wrong arguments or an `adb` failure.

A freshly booted emulator or a busy PC moves a run by several hundred milliseconds. Run `cold-start` at least three
times on a settled emulator and judge the pooled starts, not one round. `node --test budget-check.test.mjs` tests the
calculations.

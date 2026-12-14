// Runs the .NET MAUI Android app in an emulator (GitHub Actions) and checks what it really does on Android:
// permissions, GPS, the official-list check and the answers at known places, through the Blazor web view.
//
// Usage (emulator already booted, ANDROID_HOME set; run from the repository root, with the test APK at
// apk/ParkingTracker-test.apk as the workflow downloads it):  node test/ParkingTracker.E2E.Tests/emulator-test.mjs
// Output: emulator-report/ (report.json, summary.md, screenshot-*.png, logcat.txt, crash.txt) and exit code 1 on failure.
//
// The test APK is the Release build made with -p:EnableTestHooks=true: its web view can be inspected through the Chrome
// DevTools Protocol, and window.ptTest (setCard, getCard, decide, freeSpots, officialList, platformStatus, screenState, startTimer, parseCardText)
// calls the app's own C# code. It also checks the mandatory sign-in and the data source mode of architecture 5.9 (seedSession, clearSession,
// setClientConfig and dataSourceLog; the session is a dummy one, so the API refuses it and the fallback to upstream shows). It also checks the language of ADR-0044 (setLanguage keeps and applies it without the server). It also checks the parking alerts of ADR-0002: the foreground service, a parking alert while the app is
// in the background and a timer reminder. See docs/architecture.md section 6.3.
//
// ADR-0043 (steps 5 and 6): the phone has no embedded reference data and asks GET /api/v1/reference-data, which the dummy session cannot do. The test
// hands the answer to the phone with ptTest.seedReferenceData, from test/fixtures/reference-data/reference-data.json (kept equal to the API answer
// by ReferenceDataFixtureTests; rewrite it with PT_UPDATE_FIXTURES=1). The data source stays pinned and accountResources is false, so the card,
// the car and the timer still go through the device stores here; the move to the account resources and the API stores need a real session and are
// covered by the unit tests; an emulator run of the move needs a real server and is not part of this script.
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdirSync, writeFileSync, appendFileSync, readFileSync } from 'node:fs';
import { join, dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { adbPath, apkArgument } from './adb-tool.mjs';
import { appFailureLines } from './app-crashes.mjs';

// A fixed path, not a command-line argument: nothing given to the script can reach adb.
const APK = 'apk/ParkingTracker-test.apk';
// The fixture sits next to the tests of the repository, found from this script and not from the folder the script is run in.
const REFERENCE_DATA_FIXTURE = resolve(dirname(fileURLToPath(import.meta.url)), '..', 'fixtures', 'reference-data', 'reference-data.json');
const PKG = 'be.parkingtracker.app';
const ACTIVITY = `${PKG}/${PKG}.MainActivity`; // the Java name is fixed by [Activity(Name = ...)], see ADR-0001
const OUT = 'emulator-report';
// A drive of about 490 m that ends at Avenue Louise 216: fixes 2 s apart and about 24 m apart (12 m/s, above the 5.5 m/s of the
// detector). The detector confirms a trip after 15 s of driving at 300 m from where it started, so the drive is long enough to pass
// 300 m even when the first fixes arrive before the service has switched GPS on.
const DRIVE_STEPS = 20;
const DRIVE_STEP_DEGREES = 0.00022;
const DRIVE_KNOTS = 23; // about 11.8 m/s
const HOME = { name: 'Avenue Louise 216', lat: 50.82655, lon: 4.36505, expect: ['FREE ✓'] };
const CHATELAIN = { name: 'Place du Châtelain (Ixelles)', lat: 50.82480, lon: 4.36040, expect: ['PAY', 'FREE NOW'] };
const TEST_CARD = { number: 'TEST', plate: '1TST000', sector: 'louise', from: '2026-01-01', to: '2099-12-31', tolerances: [] };


mkdirSync(OUT, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
// The live sources (UrbIS, parking.brussels, Brussels Mobility) sometimes time out from the CI runner. The app then
// answers CAN'T VERIFY, which is correct, but says nothing about the code under test. A step whose answer names a
// timeout is tried once more after a pause; a second timeout fails the check as before.
const SOURCE_RETRY_PAUSE_MS = 20000;
const isSourceTimeout = (text) => /timed out/i.test(String(text ?? ''));
async function withSourceRetry(name, attempt, timedOut) {
  let result;
  try { result = await attempt(); } catch (e) { if (!isSourceTimeout(e?.message)) throw e; result = { error: e.message }; }
  if (!timedOut(result)) return result;
  console.log(`RETRY ${name}: a live source timed out; trying once more in ${SOURCE_RETRY_PAUSE_MS / 1000} s`);
  await sleep(SOURCE_RETRY_PAUSE_MS);
  return attempt();
}
// Arguments go to adb as an array, never through a shell, so that nothing taken from argv is interpreted as shell syntax.
const ADB = adbPath();
const adb = (args, opts = {}) => execFileSync(ADB, args, { encoding: 'utf8', stdio: ['ignore', 'pipe', 'pipe'], ...opts }).trim();
const tryAdb = (args, opts = {}) => { try { return adb(args, opts); } catch (e) { return `ERR ${e.message.split('\n')[0]}`; } };
const geo = (p) => tryAdb(['emu', 'geo', 'fix', String(p.lon), String(p.lat)]); // longitude first
// A fix with a speed: emu geo fix <lon> <lat> <altitude> <satellites> <velocity in knots>. Without a speed the emulator may report zero.
const geoMoving = (p, knots) => tryAdb(['emu', 'geo', 'fix', String(p.lon), String(p.lat), '0', '10', String(knots)]);
const pressHome = () => tryAdb(['shell', 'input', 'keyevent', 'KEYCODE_HOME']);
const dumpsys = (args) => tryAdb(['shell', 'dumpsys', ...args], { maxBuffer: 64 * 1024 * 1024 });
// Polls the notifications of the phone until the pattern shows; returns the matching line or null.
const waitForNotification = async (pattern, ms, each = null) => {
  const end = Date.now() + ms;
  while (Date.now() < end) {
    const line = dumpsys(['notification', '--noredact']).split(/\r?\n/).find((l) => pattern.test(l));
    if (line) return line.trim();
    if (each) each();
    await sleep(5000);
  }
  return null;
};
const screenshot = (name) => {
  const r = spawnSync(ADB, ['exec-out', 'screencap', '-p'], { maxBuffer: 50 * 1024 * 1024 });
  if (r.status === 0) writeFileSync(join(OUT, `screenshot-${name}.png`), r.stdout);
};

const checks = [];
let step = 'start';
const stepTo = (s) => { step = s; console.log(`--- ${s}`); };
const check = (name, ok, detail) => { checks.push({ name, ok: !!ok, detail }); console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' — ' + detail : ''}`); };

// ---------- Chrome DevTools Protocol client (Node 22 has a global WebSocket) ----------
// Shows the Car tab for a screenshot of its current state, then returns to Here so the next steps read the Here view as before.
async function screenshotCarTab(name) {
  await evaluate(`document.querySelector('#tabCar')?.click(); true`);
  await sleep(1500);
  screenshot(name);
  await evaluate(`document.querySelector('#tabHere')?.click(); true`);
  await sleep(1000);
}

async function connectWebView() {
  for (let i = 0; i < 60; i++) {
    const pid = tryAdb(['shell', 'pidof', PKG]);
    const sockets = tryAdb(['shell', 'cat', '/proc/net/unix']);
    const m = sockets.match(new RegExp(`@?(webview_devtools_remote_${pid.split(/\s+/)[0]})`));
    if (m) {
      tryAdb(['forward', '--remove-all']);
      adb(['forward', 'tcp:9222', `localabstract:${m[1]}`]);
      try {
        const pages = await (await fetch('http://127.0.0.1:9222/json')).json();
        const page = pages.find((p) => p.type === 'page' && p.webSocketDebuggerUrl);
        if (page) return page.webSocketDebuggerUrl;
      } catch { /* not ready */ }
    }
    await sleep(2000);
  }
  throw new Error('WebView devtools socket not found (is this the build made with -p:EnableTestHooks=true?)');
}
const logs = [];
let ws, nextId = 0;
const pending = new Map();
function send(method, params = {}) {
  return new Promise((resolve, reject) => {
    const id = ++nextId;
    pending.set(id, { resolve, reject });
    ws.send(JSON.stringify({ id, method, params }));
    setTimeout(() => { if (pending.has(id)) { pending.delete(id); reject(new Error(`CDP ${method} timed out during step: ${step}`)); } }, 45000);
  });
}
async function evaluate(expression) {
  const r = await send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true });
  if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
  return r.result?.value;
}
async function cdp() {
  ws = new WebSocket(await connectWebView());
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  ws.onmessage = (m) => {
    const d = JSON.parse(m.data);
    if (d.id && pending.has(d.id)) { const p = pending.get(d.id); pending.delete(d.id); d.error ? p.reject(new Error(d.error.message)) : p.resolve(d.result); return; }
    if (d.method === 'Runtime.consoleAPICalled') logs.push(`${d.params.type}: ${d.params.args.map((a) => a.value ?? a.description ?? '').join(' ')}`);
    if (d.method === 'Runtime.exceptionThrown') logs.push(`EXCEPTION: ${d.params.exceptionDetails.exception?.description || d.params.exceptionDetails.text}`);
  };
  await send('Runtime.enable');
  await send('Page.enable').catch(() => {});
}
// Evaluates expr until it is truthy. `each` (optional) runs every `everyMs` while waiting, for example to send the emulator a GPS fix again.
const waitFor = async (expr, ms = 60000, each = null, everyMs = 2000) => {
  const end = Date.now() + ms;
  let lastEach = 0;
  while (Date.now() < end) {
    if (each && Date.now() - lastEach >= everyMs) { each(); lastEach = Date.now(); }
    try { const v = await evaluate(expr); if (v) return v; } catch { /* page reloading */ }
    await sleep(1000);
  }
  return null;
};
// Seeds the dummy session again until it holds. A server call that was made with the dummy token can still be refused seconds later and
// end the session again (a 401 that a refresh cannot fix), so the main screen must stay for `holdMs` before the test goes on.
const reseedSession = async (holdMs = 15000) => {
  for (let attempt = 0; attempt < 3; attempt++) {
    await evaluate('ptTest.seedSession().then(() => true)');
    if (!(await waitFor('!!document.querySelector(\'.hero-title\')', 60000))) continue;
    const ended = await waitFor('!!document.querySelector(\'#signInScreen\')', holdMs);
    if (!ended) return true;
  }
  return false;
};
// What the main screen holds (tracking, last fix and its age, headline, busy), for the detail of a failed check.
const screenState = async () => { try { return JSON.stringify(await evaluate('ptTest.screenState()')); } catch (e) { return `screenState failed: ${e.message}`; } };
const blazorErrorUiHidden = `(() => { const e = document.querySelector('#blazor-error-ui'); return !!e && getComputedStyle(e).display === 'none'; })()`;

// ---------- the test ----------
async function main() {
  const report = { device: {}, checks, scenarios: {}, logs };
  report.device.android = tryAdb(['shell', 'getprop', 'ro.build.version.release']);
  report.device.webview = tryAdb(['shell', 'dumpsys', 'package', 'com.google.android.webview']).match(/versionName=(\S+)/)?.[1] || 'unknown';

  stepTo('no embedded data');
  // Rule R13: the phone carries no data files. The sector, municipality and tolerance JSON files are served by the API now.
  const apkPath = apkArgument(APK, 'The test APK');
  // Use the system executable on Unix so the runner's PATH cannot select a different program.
  const listing = process.platform === 'win32' ? null : spawnSync('/usr/bin/unzip', ['-Z1', apkPath], {
    encoding: 'utf8',
    maxBuffer: 256 * 1024 * 1024,
  });
  if (listing?.status === 0) {
    const embedded = listing.stdout.split('\n').filter((name) => /(city-sectors|tolerance-sectors|municipalities)\.json$/i.test(name));
    check('The APK embeds no reference data files', embedded.length === 0, embedded.join(', '));
  } else {
    console.log('NOTE  the APK listing was not checked: system unzip could not list the APK');
  }

  stepTo('install');
  // Install and grant what a user grants on first launch ("Allow all the time").
  console.log(adb(['install', '-r', '-g', apkArgument(APK, 'The test APK')]));
  for (const p of ['ACCESS_FINE_LOCATION', 'ACCESS_COARSE_LOCATION', 'ACCESS_BACKGROUND_LOCATION']) tryAdb(['shell', 'pm', 'grant', PKG, `android.permission.${p}`]);
  // Notifications (Android 13+) and exact alarms, which a user allows on the first timer.
  tryAdb(['shell', 'pm', 'grant', PKG, 'android.permission.POST_NOTIFICATIONS']);
  tryAdb(['shell', 'appops', 'set', PKG, 'SCHEDULE_EXACT_ALARM', 'allow']);
  tryAdb(['shell', 'settings', 'put', 'secure', 'location_mode', '3']);
  geo(HOME);
  tryAdb(['logcat', '-c']);

  stepTo('launch');
  tryAdb(['shell', 'am', 'start', '-n', ACTIVITY]);
  await sleep(8000);
  report.aliveAfterLaunch = tryAdb(['shell', 'pidof', PKG]);
  stepTo('connect to WebView');
  await cdp();
  stepTo('sign-in screen');
  // A fresh install has no session: the app asks to sign in before it shows anything else.
  await waitFor('!!window.ptTest && !!document.querySelector(\'#signInScreen, .hero-title\')', 120000);
  check('App runs in the .NET MAUI web view with the test hooks', await evaluate('!!window.ptTest && typeof window.ptTest.decide === \'function\''));
  check('Without a session the sign-in screen is shown', await evaluate(`!!document.querySelector('#signInScreen #signInButton') && !document.querySelector('.hero-title')`));
  screenshot('sign-in');

  stepTo('seed a session');
  // The dummy session stands in for a Google sign-in, which an emulator cannot do. The data source stays Upstream and pinned, so the
  // background refresh of the configuration does not ask the server with the dummy token (which would end the session).
  await evaluate(`ptTest.setClientConfig({ mode: 'Upstream', minimumAppVersion: '0.0.0' }).then(() => true)`);
  await evaluate('ptTest.seedSession().then(() => true)');
  // The reference data comes from the API; the dummy session cannot ask for it, so the memory copy is filled from the fixture. The hook throws
  // when the JSON is not a valid answer, so the call itself is the check; the answers and the card scan below prove the data is used.
  await evaluate(`ptTest.seedReferenceData(${JSON.stringify(readFileSync(REFERENCE_DATA_FIXTURE, 'utf8'))}).then(() => true)`);
  // A fresh install with no card runs the first-run flow before the tabs: Skip leads to the card step, "I don't have a card" ends it.
  const firstRun = await waitFor("!!document.querySelector('#firstRunScreen #firstRunSkip')", 120000);
  check('With a session and no card the first-run flow is shown before the main screen', !!firstRun && await evaluate(`!document.querySelector('.hero-title')`));
  await evaluate(`document.querySelector('#firstRunSkip').click()`);
  const noCard = await waitFor("!!document.querySelector('#firstRunNoCard')", 30000);
  check('Skip leads to the card step', !!noCard);
  await evaluate(`document.querySelector('#firstRunNoCard').click()`);
  const shown = await waitFor("!!window.ptTest && !!document.querySelector('.hero-title')", 120000);
  check('With a session the app opens on its main screen', !!shown && await evaluate(`!document.querySelector('#signInScreen') && !document.querySelector('#firstRunScreen')`));

  stepTo('add test card');
  await evaluate(`ptTest.setCard(${JSON.stringify(JSON.stringify(TEST_CARD))}).then(() => true)`);
  const saved = JSON.parse((await evaluate('ptTest.getCard()')) || 'null');
  check('Test card saved and read back', saved?.sector === 'louise' && saved?.municipality === 'bruxelles' && saved?.plate === TEST_CARD.plate, JSON.stringify(saved));
  console.log(`screen state after setCard: ${await screenState()}`);

  stepTo('parse a card text');
  // The camera cannot be driven on a CI emulator, so the scan is checked from the recognised text on: the same parser the scan uses.
  const cardText = ['VILLE DE BRUXELLES', 'CARTE DE STATIONNEMENT', 'N\u00b0 8012 - 345 - 678', 'Secteur LOUISE', 'Plaque 1ABC234', 'Valable du 01/03/2026 \u2013 28/02/2027', 'BXL_LIM_IXL_LOUISE'].join('\n');
  const parsedCard = await evaluate(`ptTest.parseCardText(${JSON.stringify(cardText)})`);
  check('Card text parsed into the card fields', parsedCard?.number === 'B012-345-678' && parsedCard?.plate === '1ABC234' && parsedCard?.from === '2026-03-01' && parsedCard?.to === '2027-02-28'
    && parsedCard?.municipality === 'bruxelles' && parsedCard?.sector === 'louise' && parsedCard?.tolerances?.[0] === 'BXL_LIM_IXL_LOUISE', JSON.stringify(parsedCard));

  stepTo('platform status');
  // The grant was seen to be missing once on a slow emulator: apply it again now that the app runs, then poll for up to 10 s.
  const appopsOutput = tryAdb(['shell', 'appops', 'set', PKG, 'SCHEDULE_EXACT_ALARM', 'allow']);
  let platform = await evaluate('ptTest.platformStatus()');
  for (let attempt = 0; attempt < 10 && platform?.exactAlarms !== true; attempt++) {
    await sleep(1000);
    platform = await evaluate('ptTest.platformStatus()');
  }
  const appopsState = tryAdb(['shell', 'appops', 'get', PKG, 'SCHEDULE_EXACT_ALARM']);
  report.platform = platform;
  check('Location allowed all the time', platform?.locationForeground === 'granted' && platform?.locationBackground === 'granted', JSON.stringify(platform));
  check('Device is online', platform?.online === true, JSON.stringify(platform));
  check('Notifications and exact alarms allowed', platform?.notifications === true && platform?.exactAlarms === true,
    `${JSON.stringify(platform)} appops set: ${appopsOutput.trim() || 'ok'}; appops get: ${appopsState.trim()}`);

  stepTo('official list');
  // The official City list check through the app's HTTP clients.
  const list = await evaluate('ptTest.officialList()');
  report.list = list;
  check('City sector list confirmed unchanged', list?.state === 'ok', JSON.stringify(list));

  stepTo('answers');
  // Live answers at known places, through the app's own decision code.
  for (const s of [HOME, CHATELAIN]) {
    const r = await withSourceRetry(`answer at ${s.name}`, () => evaluate(`ptTest.decide(${s.lat}, ${s.lon}, 5)`),
      (x) => x?.error || isSourceTimeout(x?.detail));
    report.scenarios[s.name] = r;
    check(`Answer at ${s.name}`, s.expect.includes(r?.title), `${r?.title} — ${r?.detail}`);
  }

  stepTo('GPS on screen');
  // The emulator only delivers a fix when it is sent, so fixes are also re-sent during the wait for the position.
  // Real GPS path: the emulator's GPS is set to Avenue Louise 216; the screen must show the answer.
  for (let i = 0; i < 12; i++) { geo(HOME); await sleep(1500); }
  // The chips that name the position live in the spot details sheet now, so the position is read from the screen state of the app.
  const gps = await waitFor('(async () => { const state = await ptTest.screenState(); return state?.me ? `My position ${state.me.lat},${state.me.lon}` : null; })()', 60000, () => geo(HOME), 2000);
  report.gps = gps || null;
  const gpsState = await screenState();
  report.gpsScreenState = gpsState;
  check('GPS position received in the app', !!gps, gps || `no position; screen state: ${gpsState}`);
  const screenAnswer = `(() => { const t = document.querySelector('.hero-title')?.innerText; return t && !/find a spot|checking/i.test(t) ? t + ' | ' + (document.querySelector('.hero-sub')?.innerText || '') : null; })()`;
  let screen = await waitFor(screenAnswer, 60000, () => geo(HOME), 2000);
  if (isSourceTimeout(screen)) {
    // The app checks the position again after 30 s; keep sending fixes until a new answer replaces the timeout.
    console.log('RETRY screen answer: a live source timed out; waiting for the next check');
    screen = await waitFor(`(() => { const a = ${screenAnswer}; return a && !/timed out/i.test(a) ? a : null; })()`, 90000, () => geo(HOME), 2000) || screen;
  }
  report.screen = screen;
  const screenOk = !!screen && /^Free with your card/.test(screen);
  check('Screen shows an answer for my position', screenOk, screenOk ? screen : `${screen || 'nothing shown'}; screen state: ${await screenState()}`);
  screenshot('avenue-louise-216');

  stepTo('free spots');
  // Nearest free spot from Place du Châtelain (live search).
  const spots = await withSourceRetry('free spots',
    () => evaluate(`ptTest.freeSpots(${CHATELAIN.lat}, ${CHATELAIN.lon}, 3).then((list) => list.map((s) => s.label + ' ' + Math.round(s.metres) + ' m'))`),
    (x) => !!x?.error);
  report.freeSpots = spots;
  check('Nearest free spot found from Place du Châtelain', Array.isArray(spots) && spots.length > 0, (spots || []).join(', '));

  stepTo('parking service');
  // The app starts the foreground service by itself once alerts are on and the location is allowed all the time (a few seconds after launch).
  let services = '';
  for (let i = 0; i < 30 && !/ParkingTrackerLocationService/.test(services); i++) { services = dumpsys(['activity', 'services', PKG]); if (!/ParkingTrackerLocationService/.test(services)) await sleep(2000); }
  report.service = services.split(/\r?\n/).filter((l) => /ParkingTrackerLocationService|isForeground/.test(l)).slice(0, 4).join(' | ');
  check('Foreground service of the parking alerts is running', /ParkingTrackerLocationService/.test(services) && /isForeground=true/.test(services), report.service || 'service not listed');
  const notice = await waitForNotification(/Watching where you park/, 20000);
  check('Permanent notice of the service is shown', !!notice, notice || 'not found in dumpsys notification');
  check('platformStatus reports the service', (await evaluate('ptTest.platformStatus()'))?.service === true);

  stepTo('background parking alert');
  // The background service keeps GPS off until Android's activity recognition sees driving (ADR-0033), and an emulator never
  // produces activity transitions, so the test hands them in as Google Play services would: in a vehicle for the drive along
  // Avenue Louise above 20 km/h, then out of it and walking at number 216, which is how the detector recognises a parking.
  // The phone first stands at the start of the drive: the detector anchors the trip at the last position before the transition,
  // and an anchor at number 216, where the phone was until now, would put the end of the drive at 0 m from its start.
  const driveStart = { lat: HOME.lat + DRIVE_STEPS * DRIVE_STEP_DEGREES, lon: HOME.lon };
  for (let i = 0; i < 3; i++) { geoMoving(driveStart, 0); await sleep(2000); }
  report.parkingStateBeforeDrive = await evaluate(`ptTest.injectTransition('InVehicle', true)`);
  await sleep(3000);
  for (let i = DRIVE_STEPS - 1; i >= 1; i--) { geoMoving({ lat: HOME.lat + i * DRIVE_STEP_DEGREES, lon: HOME.lon }, DRIVE_KNOTS); await sleep(2000); }
  for (let i = 0; i < 3; i++) { geoMoving(HOME, 0); await sleep(2000); }
  // Read before the exit: leaving the vehicle without a confirmed trip clears the attempt, and with it what went wrong.
  report.parkingStateAfterDrive = await evaluate('ptTest.parkingState()');
  await evaluate(`ptTest.injectTransition('InVehicle', false)`);
  report.parkingStateAtStop = await evaluate(`ptTest.injectTransition('Walking', true)`);
  pressHome();
  const alert = await waitForNotification(/android\.title=.*Free with your card/, 240000, () => geoMoving(HOME, 0));
  report.parkingAlert = alert;
  const notifications = () => dumpsys(['notification', '--noredact']).split(/\r?\n/).filter((l) => /android\.(title|text)=/.test(l)).slice(0, 6).join(' | ');
  check('Parking alert shown while the app is in the background', !!alert,
    alert || `no alert after 4 minutes; detector after the drive: ${JSON.stringify(report.parkingStateAfterDrive)}; notifications: ${notifications()}`);
  tryAdb(['shell', 'am', 'start', '-n', ACTIVITY]);
  await sleep(3000);
  const carChip = await waitFor(`(() => { const c = document.querySelector('#carChip'); return !!c && !c.classList.contains('hidden'); })()`, 30000);
  check('The parked car was saved by the service and shows as the car chip', !!carChip);
  await screenshotCarTab('car-parked');

  stepTo('parking timer');
  // A one-minute timer (the form allows 5 at least, the hook does not): the reminder at the end must come while the app is away.
  const started = await evaluate('ptTest.startTimer(1)');
  check('Timer started through the app', started === true, String(started));
  const timerChip = await waitFor(`/left|over/.test(document.querySelector('#carChip')?.innerText || '')`, 15000);
  check('The car chip shows the time left', !!timerChip);
  await screenshotCarTab('car-timer');
  pressHome();
  const reminder = await waitForNotification(/android\.text=.*Your parking time is over/, 150000);
  report.timerReminder = reminder;
  check('Timer reminder shown at the end of the timer', !!reminder, reminder || 'no reminder after 2.5 minutes');
  tryAdb(['shell', 'am', 'start', '-n', ACTIVITY]);
  await sleep(2000);

  stepTo('drove away');
  // The car from the steps above is still saved. With the app in the background, an in-vehicle transition after it and a drive away
  // from number 216 must end the parked state by itself (R7): the car and its timer are cleared and "You drove away" is notified.
  // The phone stays in the vehicle at the end of the drive, so that the detector does not report a new parking.
  check('A car is saved before the drive away', (await evaluate('ptTest.getCar()')) !== null);
  pressHome();
  await sleep(2000);
  for (let i = 0; i < 3; i++) { geoMoving(HOME, 0); await sleep(2000); }
  await evaluate(`ptTest.injectTransition('InVehicle', true)`);
  await sleep(3000);
  for (let i = 1; i <= DRIVE_STEPS; i++) { geoMoving({ lat: HOME.lat + i * DRIVE_STEP_DEGREES, lon: HOME.lon }, DRIVE_KNOTS); await sleep(2000); }
  const droveAway = await waitForNotification(/android\.title=.*You drove away/, 120000, () => geoMoving({ lat: HOME.lat + DRIVE_STEPS * DRIVE_STEP_DEGREES, lon: HOME.lon }, DRIVE_KNOTS));
  report.droveAwayAlert = droveAway;
  check('"You drove away" shown while the app is in the background', !!droveAway, droveAway || 'no notification after 2 minutes');
  tryAdb(['shell', 'am', 'start', '-n', ACTIVITY]);
  await sleep(3000);
  check('The car chip is hidden after driving away', !!(await waitFor(`(() => { const c = document.querySelector('#carChip'); return !c || c.classList.contains('hidden'); })()`, 30000)));
  check('The saved car was cleared', (await evaluate('ptTest.getCar()')) === null);
  await screenshotCarTab('car-empty');

  stepTo('data source fallback');
  // Mode ApiWithUpstreamFallback with the dummy session: the API answers 401, the whole check is rerun on upstream, and the answer is the same.
  await evaluate(`ptTest.setClientConfig({ mode: 'ApiWithUpstreamFallback', minimumAppVersion: '0.0.0' }).then(() => true)`);
  const viaFallback = await withSourceRetry('answer through the fallback', () => evaluate(`ptTest.decide(${HOME.lat}, ${HOME.lon}, 5)`),
    (x) => x?.error || isSourceTimeout(x?.detail));
  report.scenarios['fallback'] = viaFallback;
  const sourceLog = (await evaluate('ptTest.dataSourceLog()')) || [];
  report.dataSourceLog = sourceLog;
  check('The API refuses the dummy session and the answer at Avenue Louise 216 still comes, from upstream',
    HOME.expect.includes(viaFallback?.title) && viaFallback?.title === report.scenarios[HOME.name]?.title && viaFallback?.detail === report.scenarios[HOME.name]?.detail,
    `${viaFallback?.title} — ${viaFallback?.detail}`);
  check('The data source log shows the fallback to upstream', sourceLog.some((e) => /^fallback /.test(e)) && sourceLog[sourceLog.length - 1] === 'upstream', JSON.stringify(sourceLog.slice(-4)));
  // The refused session may have been ended (a 401 that a refresh cannot fix); a session is seeded again whatever happened.
  await evaluate(`ptTest.setClientConfig({ mode: 'Upstream', minimumAppVersion: '0.0.0' }).then(() => true)`);
  await evaluate('ptTest.seedSession().then(() => true)');
  await waitFor('!!document.querySelector(\'.hero-title\')', 60000);

  stepTo('language');
  // ADR-0044: the language is kept on the phone, applied to the screens and to the notification channels, and survives a start without a network.
  // ptTest.setLanguage keeps and applies a language without the server (the session here is a dummy one). Applying reloads the page, so the call
  // is not awaited: its promise ends with the page that made it.
  const carAreaLabel = async () => {
    await evaluate(`document.querySelector('#tabCar')?.click(); true`);
    await sleep(1500);
    const label = await evaluate(`document.querySelector('#carView')?.getAttribute('aria-label') ?? null`);
    await evaluate(`document.querySelector('#tabHere')?.click(); true`);
    return label;
  };
  const setLanguage = async (code) => {
    await evaluate(`(() => { ptTest.setLanguage(${JSON.stringify(code)}).catch(() => {}); return true; })()`);
    return waitFor(`!!window.ptTest && document.documentElement.lang === ${JSON.stringify(code)} && !!document.querySelector('.hero-title')`, 60000);
  };
  check('The Car tab is in English before the language changes', (await carAreaLabel()) === 'Car');
  check('Choosing Dutch loads the page again with lang nl', !!(await setLanguage('nl')));
  check('The Car tab shows Dutch', (await carAreaLabel()) === 'Auto');
  // ADR-0044, step 5: the spot answer is written in the language of the phone. The emulator GPS is at Avenue Louise 216, which answers
  // FREE in English; the Dutch texts are those of DecisionTexts.nl.resx (Banner_Free and InFrontCovered). The street name is left out of the
  // check because the Dutch name of a street comes from the data. The app checks the position again every 30 s, so the answer is awaited
  // while fixes are sent, and a timeout of a live source is given the same time to pass.
  geo(HOME);
  const dutchAnswerText = `(() => { const t = document.querySelector('.hero-title')?.innerText; return t && /^Gratis met je kaart/.test(t) ? t + ' | ' + (document.querySelector('.hero-sub')?.innerText || '') : null; })()`;
  const dutchAnswer = await waitFor(dutchAnswerText, 90000, () => geo(HOME), 2000);
  report.dutchScreen = dutchAnswer || (await evaluate(`(document.querySelector('.hero-title')?.innerText || '') + ' | ' + (document.querySelector('.hero-sub')?.innerText || '')`));
  check('The spot answer title is Dutch', !!dutchAnswer, report.dutchScreen);
  check('The spot answer detail is Dutch', !!dutchAnswer && /Je kaart dekt deze kant van de straat\./.test(dutchAnswer) && !/Your card covers/.test(dutchAnswer), report.dutchScreen);
  const dutchChannel = await waitForNotification(/mName=Parkeermeldingen/, 20000);
  check('The notification channels carry their Dutch names', !!dutchChannel, dutchChannel || 'channel name not found in dumpsys notification');
  // ADR-0044, step 6: the other screens follow the language too. The Places tab is opened for its title and the Here tab is restored; the
  // layers button of the map carries the Dutch name of the map layers sheet.
  const placesTitle = async () => {
    await evaluate(`document.querySelector('#tabPlaces')?.click(); true`);
    await sleep(1500);
    const title = await evaluate(`document.querySelector('#placesView .view-title')?.innerText ?? null`);
    await evaluate(`document.querySelector('#tabHere')?.click(); true`);
    return title;
  };
  report.dutchPlacesTitle = await placesTitle();
  check('The Places tab title is Dutch', report.dutchPlacesTitle === 'Je plaatsen', report.dutchPlacesTitle);
  const dutchLayersName = await evaluate(`document.querySelector('#layersBtn')?.getAttribute('aria-label') ?? null`);
  check('The map layers button is named in Dutch', dutchLayersName === 'Kaartlagen', dutchLayersName);
  // The Account tab and the residents' card form (ADR-0044, step 6). Opening Account asks the server about the account, which refuses the dummy
  // session and ends it within seconds, so the texts are read inside the page as soon as they appear, and a session is seeded again afterwards.
  // The Account heading is "Account" in Dutch as well, so the check reads the Dutch titles of its rows.
  const accountTexts = await evaluate(`(async () => {
    const until = async (selector) => { for (let i = 0; i < 60 && !document.querySelector(selector); i++) await new Promise((r) => setTimeout(r, 50)); return document.querySelector(selector); };
    document.querySelector('#tabAccount')?.click();
    await until('#menuPrivacy');
    const rows = ['#menuNotifications', '#menuNavigation', '#menuPrivacy'].map((id) => document.querySelector(id + ' .row-title')?.innerText ?? null).join(' | ');
    document.querySelector('#menuCard')?.click();
    const scan = (await until('#scanBtn b'))?.innerText ?? null;
    document.querySelector('#tabHere')?.click();
    return { rows, scan };
  })()`);
  report.dutchScanTitle = accountTexts?.scan ?? null;
  report.dutchAccountRows = accountTexts?.rows ?? null;
  check('The card form scan button is Dutch', report.dutchScanTitle === 'Scan mijn kaart', report.dutchScanTitle);
  check('The Account tab rows are Dutch', report.dutchAccountRows === 'Meldingen | Navigatie-app | Privacy en gegevens', report.dutchAccountRows);
  check('The session holds after the language test', await reseedSession());
  screenshot('language-nl');
  // A start without a network still reads the kept language: the process is stopped, airplane mode is on, and the app is started again.
  tryAdb(['shell', 'am', 'force-stop', PKG]);
  tryAdb(['shell', 'cmd', 'connectivity', 'airplane-mode', 'enable']);
  await sleep(3000);
  tryAdb(['shell', 'am', 'start', '-n', ACTIVITY]);
  await sleep(8000);
  await cdp();
  const dutchOffline = await waitFor(`!!window.ptTest && document.documentElement.lang === 'nl' && !!document.querySelector('.hero-title')`, 120000);
  check('After a start without a network the app is still in Dutch', !!dutchOffline && (await carAreaLabel()) === 'Auto');
  tryAdb(['shell', 'cmd', 'connectivity', 'airplane-mode', 'disable']);
  await sleep(5000);
  // When the page does not come back, the detail says what the screen shows instead, so a failure can be told apart from a slow reload.
  const pageNow = `(() => document.documentElement.lang + ' | ' + location.pathname + ' | ' + [...document.querySelectorAll('[id]')].slice(0, 12).map((e) => e.id).join(','))()`;
  const englishPage = await setLanguage('en');
  check('Choosing English loads the page again with lang en', !!englishPage, englishPage ? undefined : await evaluate(pageNow).catch((e) => `page unreadable: ${e.message}`));
  if (!englishPage) screenshot('language-en');
  check('The Car tab shows English again', (await carAreaLabel()) === 'Car');
  const englishChannel = await waitForNotification(/mName=Parking alerts/, 20000);
  check('The notification channels carry their English names again', !!englishChannel, englishChannel || 'channel name not found in dumpsys notification');

  stepTo('update required');
  // The network came back after airplane mode and the language changed, so the app settled with the server, which may have refused the dummy
  // session and ended it a few seconds later. A session is seeded again whatever happened, so the reopened app shows its main screen.
  check('The session holds before the update screen test', await reseedSession());
  await evaluate(`ptTest.setClientConfig({ mode: 'Upstream', minimumAppVersion: '99.0.0' }).then(() => true)`);
  const updateScreen = await waitFor(`!!document.querySelector('#updateRequiredScreen #updateRequiredButton') && !document.querySelector('.hero-title')`, 30000);
  check('A minimum version above the app shows the update screen', !!updateScreen);
  screenshot('update-required');
  await evaluate(`ptTest.setClientConfig({ mode: 'Upstream', minimumAppVersion: '0.0.0' }).then(() => true)`);
  // The check is about the update gate: once it lifts, the app shows its main screen, or the sign-in screen when a call made after the
  // language steps reached the server, which refuses the dummy session and so ends it (a real session would be accepted).
  const reopened = await waitFor(`!document.querySelector('#updateRequiredScreen') && (document.querySelector('.hero-title') ? 'main screen' : document.querySelector('#signInScreen') ? 'sign-in screen' : '')`, 30000);
  check('The app opens again when the minimum is no longer above it', !!reopened, reopened || await evaluate(pageNow).catch((e) => `page unreadable: ${e.message}`));
  if (!reopened) screenshot('update-reopen');

  stepTo('sign out');
  await evaluate('ptTest.clearSession().then(() => true)');
  check('Clearing the session returns to the sign-in screen', !!(await waitFor('!!document.querySelector(\'#signInScreen\')', 30000)));
  // The map is now removed while the app runs. A zoom timer or canvas frame Leaflet still has queued must then do nothing
  // (map.js guards both); without the guard each call below throws, as a late callback would.
  const lateCallbacks = await evaluate(`(() => {
    const quiet = (call) => { try { call(); return 'ok'; } catch (e) { return String(e); } };
    return [quiet(() => L.Map.prototype._onZoomTransitionEnd.call({ _animatingZoom: true })), quiet(() => L.canvas()._redraw())].join(', ');
  })()`);
  check('A late Leaflet callback after the map is removed does nothing', lateCallbacks === 'ok, ok', lateCallbacks);

  stepTo('errors');
  const exceptions = logs.filter((l) => l.startsWith('EXCEPTION'));
  check('No JavaScript errors', exceptions.length === 0, exceptions.slice(0, 3).join(' | '));
  check('Blazor error UI is hidden', await evaluate(blazorErrorUiHidden));

  return report;
}

let report, fatal = null;
try { report = await main(); } catch (e) {
  fatal = e; report = { checks, logs, fatal: e.message, failedStep: step, appRunning: tryAdb(['shell', 'pidof', PKG]) || 'NOT RUNNING' };
  check(`Test ran to the end (failed at: ${step}; app process: ${report.appRunning})`, false, e.message); screenshot('failure');
}
// Always keep Android's log: app output, crashes (AndroidRuntime) and .NET messages.
// A full log is several megabytes; the default 1 MB output buffer would make the call fail.
const LOG_BUFFER = { maxBuffer: 64 * 1024 * 1024 };
const logcat = tryAdb(['logcat', '-d', '-v', 'time'], LOG_BUFFER);
writeFileSync(join(OUT, 'logcat.txt'), logcat);
const dotnetFailures = appFailureLines(logcat, PKG);
check('No unhandled .NET exception in logcat', dotnetFailures.length === 0, dotnetFailures.slice(0, 2).join(' | '));
const crash = tryAdb(['logcat', '-d', '-b', 'crash', '-v', 'time'], LOG_BUFFER);
writeFileSync(join(OUT, 'crash.txt'), crash);
// Other processes on the emulator (System UI, the phone service) sometimes crash; crash.txt keeps them, only the
// app's own crashes fail the check.
const appCrashes = appFailureLines(crash, PKG);
if (appCrashes.length > 0) {
  report.crash = appCrashes.slice(0, 25).join('\n');
  check('App did not crash', false, appCrashes[0]);
}
try { ws?.close(); } catch { /* closed */ }
writeFileSync(join(OUT, 'report.json'), JSON.stringify(report, null, 2));
const failed = checks.filter((c) => !c.ok);
const md = [`## Android emulator test (.NET MAUI) — ${failed.length ? '❌ ' + failed.length + ' failed' : '✅ all passed'}`,
  '', `Android ${report.device?.android || '?'} · WebView ${report.device?.webview || '?'}`, '',
  '| Check | Result | Detail |', '|---|---|---|',
  ...checks.map((c) => `| ${c.name} | ${c.ok ? '✅' : '❌'} | ${String(c.detail || '').replace(/\|/g, '/').slice(0, 300)} |`)].join('\n');
writeFileSync(join(OUT, 'summary.md'), md + '\n');
if (process.env.GITHUB_STEP_SUMMARY) appendFileSync(process.env.GITHUB_STEP_SUMMARY, md + '\n');
console.log('\n' + md);
process.exit(failed.length || fatal ? 1 : 0);

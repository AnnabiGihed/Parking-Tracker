# ADR-0044: Offer French, English and Dutch from resources, with the language kept with the account

- Status: Accepted
- Date: 2026-12-10
- Deciders: Gihed Annabi
- Related: ADR-0014, ADR-0017, ADR-0019, ADR-0020, ADR-0038, ADR-0043 (`/me/preferences`), owner rules R10 and R11
  (`docs/plans/owner-rules-work-plan.md`, track T8)

## Context

On 2026-12-07 the owner set two rules:

- **R10.** The phone, the admin app and the API messages offer French, English and Dutch; the language is chosen in
  Account, stored with the account on the server, and the API answers in it.
- **R11.** No user text as a constant in the code; texts live in resources.

Today every text is English. Three `.resx` files exist, English only, with strongly typed generated classes:
`CarTexts` (Application, 3 entries), `PlacesTexts` and `SpotCheckTexts` (ViewModels, 10 entries). The rest is in code:
a rough scan finds about 75 English literals in the Domain (`VerdictWords`, the `SpotDecision` details built by the
deciders and `SpotAnnotator`, `TimerReminder.Body` built by `ParkingTimer.Plan`), about 240 in the Application, view
models, the MAUI host and the API, the literals of 49 Razor files (14 in the admin app), the notification channel names
in `ParkingNotifications`, and a few texts in the map script. API errors are `ProblemDetails` built by Pivot's
`ApiController.HandleFailure`, with `type` = the error code and `detail` = the English `Error.Message`, plus the
custom problems `parking-data-stale` and `box-too-large`. 28 FluentValidation rules use `WithMessage`.

Forces:

- The Domain is pure and parity-tested (ADR-0019); its output must not depend on an ambient culture.
- The phone is one .NET process: the Blazor web view, the view models, the background watcher, the boot receiver and
  the alarm receiver all run in it, and the receivers can start the process without the UI.
- Before sign-in there is no account, and offline there is no server answer; the app must still speak a language.
- R1 (ADR-0043): no application data on the phone.
- Brussels street and municipality names exist in French and Dutch in the data (`name`, `nameNl`).
- A rule that only reviewers enforce will drift; the owner wants a test that fails.

## Decision

We ship every user text from `.resx` resources in English (neutral), French and Dutch, keep the language in the
account's preferences on the server, and make the culture flow from that choice through every layer.

### 1. Languages and cultures

- Supported: `en` (neutral resources, the fallback), `fr`, `nl`. A `AppLanguage` value object in the Domain parses and
  lists them; any other value is refused.
- The UI culture is the neutral language; the formatting culture is `fr-BE`, `nl-BE` or `en-BE` (dates, decimals).
  `en-BE` must be checked on the Android ICU data; `en-GB` is the fallback if it is missing.
- Street and municipality names: Dutch names when the language is `nl`, French names for `fr` and `en`.

### 2. Where texts live

| Layer | Texts | How they are read |
| --- | --- | --- |
| Domain | None. It returns codes: `Verdict`, a `DecisionReason` (key and typed arguments) instead of the detail sentence, a `ReminderKind` with its moment instead of `TimerReminder.Body`, error codes. `Error.Message` stays as an English diagnostic for logs, never shown | - |
| Application (phone) | `Resources/<Feature>Texts.resx`: decision titles and reasons (`DecisionTexts`), notifications (`CarTexts`, `TimerTexts`), errors shown on the phone (`ErrorTexts`) | Generated strongly typed classes, as today; `DecisionTextFormatter` turns a `DecisionReason` into a sentence |
| ViewModels | `Resources/<Feature>Texts.resx` per screen (`PlacesTexts`, `SpotCheckTexts`, `AccountTexts`, ...) | Generated classes |
| Shared (Razor components) | `Resources/<Feature>Texts.resx` for texts that belong to a component only | Generated classes in markup (`@CarTexts.Title`) |
| MAUI host | `Resources/NotificationTexts.resx` (channel names and descriptions); Android `values`, `values-fr`, `values-nl` `strings.xml` only for what Android reads from XML (the launcher label, if it is ever translated) | Generated classes; Android resources |
| Map script | No text in `map.js`; the texts it shows are passed by .NET in its `init` call | Interop |
| Backend.Application and API | `Resources/ErrorTexts.resx` (one entry per error code that can reach a client), `ProblemTexts.resx` (titles per status and custom problem types), validator messages through FluentValidation's resource keys | `IStringLocalizer` in the API host |
| Admin app | `Resources/<Feature>Texts.resx` per feature, Radzen component texts set from resources | `IStringLocalizer<T>` with `AddLocalization` |

Resource keys are PascalCase names of the meaning (`DroveAwayTitle`), never the English sentence; every entry carries
a comment that says where it appears, as the existing files do.

### 3. The language choice

- **Stored with the account.** `language` is a field of `GET`, `PUT /api/v1/me/preferences` (the resource of
  ADR-0043; whichever ADR is built first creates it), a plain column in `account_preferences`, erased with the account.
- **Before sign-in.** The first of the phone's preferred system languages that is supported; English when none is.
- **At the first sign-in.** An account without a stored language receives the phone's current one; an account with
  one applies it on the phone (the server wins).
- **On the phone, offline and at a cold start.** The phone needs the language before any network answer, including
  when the boot receiver starts the process. It uses Android's per-app language (`LocaleManager` from Android 13, the
  AndroidX `AppCompatDelegate.setApplicationLocales` back-port below it, since the app supports Android 7), which
  Android holds like the alarms. If that cannot be used from MAUI, the fallback is one `Preferences` key
  `pt.language`, written only from the server answer or the pre-sign-in choice (listed in ADR-0043, section 4). Both
  need verification against the MAUI and AndroidX sources before code. A choice made in Android's own app settings is
  sent to the server at the next start.
- **Changing it** in Account writes `/me/preferences` first; only a successful write changes the phone. Offline, the
  picker is disabled with "No connection".

### 4. How each part of the phone picks the culture

- `MainApplication.OnCreate` sets `CultureInfo.DefaultThreadCurrentUICulture` and `DefaultThreadCurrentCulture`
  before the host builds, so the web view, the view models, the watcher service and the receivers all start in the
  chosen language.
- **Blazor web view.** Components read the generated resource classes, so they follow the .NET culture. A language
  change sets the culture and reloads the web view's root (`NavigationManager.NavigateTo(current, forceLoad: true)`),
  which re-renders every screen and the map; the kept map state of ADR-0040 is restored as after a resume. The page
  sets `<html lang>` through interop.
- **Native notifications.** Notification texts are built in .NET at the moment they are posted, so they use the
  current culture. On a language change the app re-creates its notification channels with the same ids and the new
  names (Android updates the name), updates the visible watcher notice, and re-schedules the pending timer reminders,
  because their text is fixed when they are scheduled.
- **API calls.** A delegating handler adds `Accept-Language` with the chosen language to every request.

### 5. API language and problem details

- `UseRequestLocalization` with `en`, `fr` and `nl`; the culture comes from `Accept-Language`, then, for a signed-in
  request without the header, from the account's stored language, then English. Answers that carry text send
  `Content-Language` and `Vary: Accept-Language`; data answers (zones, rules, reference data) carry no translated text
  and keep their caching unchanged.
- **Problem details.** A result filter in the API host rewrites every `ProblemDetails` produced by `HandleFailure` and
  by our controllers: `title` from `ProblemTexts` by status or problem type, `detail` from `ErrorTexts` by the error
  code in `type`, and each `validationErrors` message by its code. A code without an entry gets the generic text of its
  status in the request language; the English `Error.Message` is never sent. `type` (the code) is unchanged, so
  clients and tests keep matching on it. The 500 answer written by Pivot's `ExceptionHandlerMiddleware` is checked
  against the Pivot source: if it cannot be localized without replacing the middleware, it stays English and the
  clients show their own text for a `5xx`.
- **The phone shows its own texts.** It maps the problem `type` and status to its `ErrorTexts`, so it never depends on
  the server's wording; the translated `detail` serves the admin app and any other client.
- FluentValidation rules use resource-backed messages; the built-in French and Dutch messages of FluentValidation are
  used where a rule has no message of its own, after checking that the package ships them.

### 6. The admin app

`AddLocalization` and request localization with the same three languages. The culture comes from the admin account's
stored language, read from `/me/preferences` at sign-in and kept in the authentication cookie, then from the browser's
`Accept-Language`. A language menu in the shell writes the preference. Radzen texts (pager, filters, dialogs) are set
from resources.

### 7. The test that fails on a new user text in code

A test project `ParkingTracker.Architecture.Tests` scans the source, with no build of the scanned projects:

- **C#.** It parses every `.cs` file under `src/` with `Microsoft.CodeAnalysis.CSharp` (syntax only) and flags a string
  literal, or the literal parts of an interpolated string, when the text holds **two or more words of letters separated
  by a space**, or **any letter** when it is assigned to, or passed as a named argument to, a member whose name ends in
  `Text`, `Title`, `Label`, `Message`, `Placeholder`, `Header` or `Body`.
- **Razor.** It reads every `.razor` file, removes `@code` blocks, Razor comments and `@` expressions, and flags any
  text
  between tags that holds a letter, and the value of a user-visible attribute (`title`, `placeholder`, `alt`,
  `aria-label`, and the Radzen parameters `Text`, `Title`, `Placeholder`, `EmptyText`) that holds a letter.
- **Script.** Our own `wwwroot/js` files (not the vendored Leaflet) are scanned for quoted texts of two or more words.
- **Not flagged, to keep false positives low:** generated files (`*.Designer.cs`, `obj/`, EF migrations), test
  projects, `nameof`, attribute arguments (routes, `[LoggerMessage]`, `[GeneratedRegex]`), the arguments of logging
  calls, the message of a thrown exception and of `new Error(code, message)` (diagnostics, never shown: section 5),
  text that looks like a URL, path, MIME type, format string or identifier (no space, or starts with `/`, `http` or
  `{`), and seeding code (R13's exception).
- **Deliberate exceptions** carry the marker comment `// not-user-text: <reason>` on the line; the test prints the
  count of markers so the review sees them grow.
- **Adoption.** The test started with a list of folders already moved and each text pull request added its folder;
  step 8
  replaced the list with all of `src/`, so the test now fails on a finding anywhere in the source. A marker may sit on
  the
  line above a raw string literal, whose opening line cannot carry a comment.
- **A second test** checks that every key of every neutral `.resx` exists in its `fr` and `nl` files with a non-empty
  value, that no translated file has a key the neutral file lacks, and that format placeholders (`{0}`) match. A third
  checks that every error code declared in the Domain and Application `*Errors` classes that a controller can return
  has an `ErrorTexts` entry.

## Consequences

### Positive

- One mechanism (`.resx` and generated classes) on the phone, already in use; `IStringLocalizer` only where ASP.NET Core
  hosts provide it.
- The Domain stays pure and culture-free; parity tests compare codes, which survive any rewording.
- The language follows the account to a new phone and to the admin app.
- The scanner makes R11 a failing check, not a review comment.

### Negative

- The deciders, `SpotAnnotator` and the timer plan change shape (codes instead of sentences); the 20 parity scenarios
  and about 45 tests on detail texts are rewritten to codes plus formatter tests per language.
- Three files per text to keep in step; every new text needs a French and a Dutch translation before merge.
- A language change reloads the web view, and pending reminders are re-scheduled.
- The scanner is a heuristic: a single-word text passed positionally to a method is missed, and an occasional
  diagnostic needs a marker comment.
- The stored decision of a parking session must be codes (ADR-0043) so it can be shown in the current language.

## Alternatives considered

- **`IStringLocalizer` everywhere, including the phone.** Rejected for the phone: it adds the localization services to
  the MAUI host for no gain over the generated classes already used, and string keys are not checked by the compiler.
- **Texts in the Domain's own resources.** Rejected: the Domain's output would depend on the ambient culture, and the
  same reason would need a different sentence on the phone and in the API.
- **The API translates every text, the phone shows the server's words.** Rejected: background notifications and offline
  messages have no server answer; the phone needs its own texts anyway.
- **A Roslyn analyzer instead of a test.** Rejected for now: it needs its own analyzer project and package plumbing, and
  analyzing Razor output means reading generated trees; the source scan is simpler and fails in the same `dotnet test`.
  It can become an analyzer later with the same rules.
- **A language store on the phone only.** Rejected by R10.
- **Machine translation at run time.** Rejected: quality, cost and a third party seeing user texts.

## Delivery steps

Each step is one pull request; phone steps include an emulator run.

| # | Step | Tests |
| --- | --- | --- |
| 1 | Design: this ADR, the language section of architecture v2 and `ui-design.md` (the Account picker) | Markdown checks |
| 2 | Scanner and resource-parity tests, with an empty folder list; `AppLanguage` in the Domain | Scanner unit tests on sample sources: each rule flags its positive sample and skips each exempt one; parity test on the three existing files (after their `fr` and `nl` files are added) |
| 3 | Server: `language` in `/me/preferences`, request localization, `ProblemTexts`, `ErrorTexts`, the problem-details filter, validator messages | Unit tests of the filter (title, detail, validation messages, unknown code gives the generic text, `type` unchanged); E2E with `Accept-Language: nl` and with the stored language and no header; `Content-Language`; the error-code coverage test; API folders added to the scanner |
| 4 | Phone plumbing: culture at process start, the per-app language (or the fallback key), the pre-sign-in default, the first-sign-in rule, `Accept-Language` handler, Account picker, web view reload, `<html lang>`, channel re-creation and reminder re-scheduling | Unit tests of the default and first-sign-in rules; handler test; emulator scenario: switch to Dutch, check a screen, a notification channel name and a timer reminder text, restart offline and check Dutch is kept |
| 5 | Domain codes: `DecisionReason`, `ReminderKind`, `VerdictWords` and `JsText` texts replaced; `DecisionTextFormatter` and `DecisionTexts` in three languages | Parity suite on codes; formatter tests per language for every reason; Domain folder added to the scanner |
| 6 | Phone texts, one feature per pull request (Car, Places, Spot check, Map and its script texts, Account and sign-in, Vehicle, Welcome, notifications), each with `fr` and `nl` | View-model tests on keys; parity test; the feature's folders added to the scanner; emulator check in each language for that feature |
| 7 | Admin app: localization services, culture from the account and the browser, shell language menu, texts per feature, Radzen texts | bUnit tests rendering a page in `fr` and `nl`; admin folders added to the scanner |
| 8 | Scanner on all of `src/`; folder list removed (done, see the notes below the table) | The full scan passes |

Step 8 notes. The trial scan of all of `src/` found no user text left outside the folders already moved. The other
findings (SQL statements, column types, and the log wording of the infrastructure, jobs and comparison hosts) carry a
`not-user-text` marker, and a marker may sit on the line above a raw string literal. Those messages are only for the
log: the map status line and the nearby search write their reasons from the error code in the three languages
(`MapTexts.Failure*`), the official list check reason and the legacy import problem are never read by a screen, and the
admin app shows resource texts or the localised problem text of the API.

Roadworks and events: the parser stores an empty title when the source gives none. The map popup, the roadworks note of
the spot answer and the parking data API (in the language of the request, `ProblemTexts`) write a title by kind
(`Roadworks`, `Event`) in the three languages, so an older app never shows an empty title. Snapshots are refreshed
daily, so titles stored before this change are replaced by themselves. The database keeps the empty string. Because that
body now depends on the language, the `ETag` of every parking data
answer ends with the language (`"<hash>-nl"`) and the answer says `Vary: Accept-Language`. On the phone, `ErrorCodeText`
writes the errors of the card and vehicle forms from the code (`ErrorCodeTexts`), and the messages of the account, the
card scan and the spot search, which already come from resources, are kept.

## Owner answers (2026-12-10)

1. **Translations.** Machine translation, reviewed by the owner before the merge. Every text has its French and Dutch
   entries before it is merged; English does not stand in.
2. **Default before sign-in.** English when the phone's language is none of the three.
3. **Street and municipality names.** Dutch names for `nl`, French names for `fr` and `en`.
4. **Admin app.** It follows the account's language.
5. **Language on the phone.** Kept on the device as a cache only (Android's per-app language, or one `Preferences`
   key), never in a database, so the app starts in the right language offline and from the boot receiver.

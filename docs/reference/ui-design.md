# UI design specification: answer first

This is the design of the phone app's screens after the redesign decided in
[ADR-0040](../adr/0040-answer-first-screens-with-a-tab-bar-over-one-kept-map.md). It lists the design tokens, the
shared components, every screen with its states, and the order of delivery. Each pull request of the redesign follows
it. A change to a screen changes this document in the same pull request.

Status: implemented; proposed on 2026-12-06. Owner: Gihed Annabi.

## 1. Principles

1. **The answer comes first.** On the Here view, the verdict is the first and largest thing. Everything else explains
   it or acts on it.
2. **Colour, icon and words together.** No meaning rests on colour alone, so the answer is still clear to a colour-blind
   driver, in sunlight, or in a notification.
3. **Honest by default.** An answer that could not be checked is never shown as free (ADR-0024). The banner says when
   the data was checked.
4. **One primary action per view.** Other actions are secondary or text buttons.
5. **Reachable with a thumb.** Actions sit in the lower half of the screen, and touch targets are at least 48 dp.
6. **One system.** Only the tokens below are used; no colour, size or radius is written in a component's style.

## 2. Structure

The app keeps one route (`/`) and one Leaflet map (ADR-0030). Over it sits a shell with four tabs:

| Tab | Icon | Content |
| --- | --- | --- |
| Here | `pin` | Verdict banner, map, primary action, nearest free spot |
| Car | `car` | The parked car, the timer and parking alerts. The label shows the time left while a timer runs |
| Places | `star` | Home, Work and favourites, each with its live verdict |
| Account | `person` | Account, residents' card, vehicle, notifications, appearance, language, privacy, sign-out |

The map stays mounted under every tab. Car, Places and Account cover it with an opaque view. When Here comes back, the
map is resized (`invalidateSize`) and keeps its position and layers.

Before the shell, `MainLayout` shows, in this order: the update screen when the app is too old, the sign-in screen
when signed out, then the first-run flow until it has been completed once.

Navigation inside a tab pushes a view (for example Account, then Residents' card). Back pops it. Sheets open from
the bottom through `DialogBridge` and `DialogService.OpenSide` with `DialogPosition.Bottom`. The back button closes,
in this order: the newest sheet, the newest pushed view, a tab other than Here (it returns to Here), then the app.

## 3. Design tokens

The tokens live in `style.css` as CSS variables, with a light and a dark value (`prefers-color-scheme`, or the
Appearance setting). `radzen-theme.css` maps Radzen's variables onto them. The names below are the existing ones where
they exist; new ones are marked "new".

### 3.1 Colour

| Token | Light | Dark | Use |
| --- | --- | --- | --- |
| `--bg` | `#ffffff` | `#0b1220` | Page |
| `--surface` | `#ffffff` | `#111a2c` | Views, sheets, tab bar |
| `--surface-2` | `#f3f5f9` | `#18233a` | Fields, quiet fills, map placeholder |
| `--fg` | `#0f172a` | `#eef2f8` | Text |
| `--muted` | `#5b6475` | `#9aa6bb` | Secondary text |
| `--line` | `#e4e8ef` | `#233049` | Hairlines, list dividers |
| `--brand` | `#1d4ed8` | `#4f7dff` | Accent: selected tab, links, focus, map position |
| `--brand-ink` | `#ffffff` | `#ffffff` | Text on `--brand` |
| `--free`, `--free-bg` | `#15803d`, `#e8f7ee` | `#34d27a`, `#0f2a1c` | Free chips and map streets |
| `--pay`, `--pay-bg` | `#c81e1e`, `#fdecec` | `#ff6b6b`, `#33151a` | Pay chips and map streets |
| `--warn`, `--warn-bg` | `#b45309`, `#fff4e0` | `#f5a524`, `#33250d` | Check chips and map streets |
| `--idle`, `--idle-bg` | `#475569`, `#eef1f6` | `#a8b3c7`, `#18233a` | Neutral chips |
| `--verdict-free` (new) | `#15803d` | `#166534` | Banner fill: free |
| `--verdict-pay` (new) | `#c81e1e` | `#7f1d1d` | Banner fill: pay, reserved |
| `--verdict-check` (new) | `#b45309` | `#78350f` | Banner fill: check, disc |
| `--verdict-unknown` (new) | `#eef1f6` | `#18233a` | Banner fill: checking, can't verify |
| `--verdict-ink` (new) | `#ffffff` | `#f8fafc` | Text on the free, pay and check fills |
| `--verdict-unknown-ink` (new) | `#0f172a` | `#eef2f8` | Text on the unknown fill |
| `--primary` (new) | `#0f172a` | `#eef2f8` | Primary button fill |
| `--primary-ink` (new) | `#ffffff` | `#0b1220` | Primary button text |

Every text and fill pair meets 4.5:1. Each pull request that adds a pair checks it with a contrast tool and notes the
ratio in its description.

### 3.2 Type

The font is the phone's system font (Roboto on Android). Two weights only: 400 and 500. Sentence case everywhere.

| Token (new) | Size / line height | Use |
| --- | --- | --- |
| `--type-verdict` | 22 / 28 px, 500 | Banner title |
| `--type-title` | 20 / 26 px, 500 | View title |
| `--type-heading` | 17 / 24 px, 500 | Section heading, list title |
| `--type-body` | 15 / 22 px, 400 | Body, buttons, fields |
| `--type-secondary` | 13 / 18 px, 400 | Secondary lines, banner details |
| `--type-caption` | 12 / 16 px, 400 | Tab labels, sources, hints |

No text is smaller than 12 px. Text scales with the phone's font size up to 200 % without being cut off.

### 3.3 Spacing, radius and elevation

- **Spacing (new):** an 8 px grid with a 4 px half step: `--space-1` 4, `--space-2` 8, `--space-3` 12, `--space-4` 16,
  `--space-5` 24, `--space-6` 32. View padding is 16; gaps inside a component are 8 or 12.
- **Radius:** `--radius-control` (new) 10 px for buttons and fields; `--radius-card` (new) 12 px; `--radius` (18 px,
  existing) for the top corners of sheets; chips are pills.
- **Elevation:** flat by default. Only sheets and the floating map buttons use `--shadow`. The banner and the tab bar
  are flat with a hairline.
- **Touch targets:** at least 48 by 48 dp, including the map buttons, the list rows and the chips that act.
- **Safe areas:** the tab bar adds `env(safe-area-inset-bottom)`; the banner adds `env(safe-area-inset-top)`.

### 3.4 Icons

One set: the paths in `IconPaths`, drawn by the `Icon` component at 20 px in lists and buttons, 24 px in the tab bar,
and 28 px in the banner. A new icon is added to `IconPaths`, never as an inline SVG or another font.

The launcher icon is a white map pin with a blue P and a green check on a blue gradient. Its source is three vector
files in `Platforms/Android/Resources/drawable`: `ic_launcher_background.xml`, `ic_launcher_foreground.xml` and
`ic_launcher_monochrome.xml` (the one-colour shape for themed icons, Android 13 and later). The PNG files in the
`mipmap-*` folders are the same drawing for Android 7. The notification icon stays the plain P, because Android shows it
very small and in one colour.

### 3.5 Motion

Sheets slide up in 200 ms; tab changes do not animate; the banner cross-fades between answers in 150 ms. With the
phone's "remove animations" setting, nothing moves.

## 4. Components

### 4.1 Verdict banner

The banner replaces `StatusBlock`'s hero. It keeps the ids `#status` (root) and `.hero-title` (title), which the
emulator test reads. It has `role="status"` and `aria-live="polite"`, so TalkBack reads a new answer.

Content, top to bottom: icon and title; a "why" line (street, number, sector); an "until" line (when the rule changes)
and the freshness: "Live · 14:05" when the answer comes from a zone read just now, otherwise "Checked · 14:05" (the time
of the check, not a counter that would need a timer to stay true; the line is left out when the time is not known). A
tap on the banner, or the chevron button, opens the details sheet (screen 9).

| `Verdict` | Fill | Icon | Title | Until line |
| --- | --- | --- | --- | --- |
| `Free` | `--verdict-free` | `check` | Free with your card | The paid hours of the zone, for others |
| `FreeNow` | `--verdict-free` | `check` | Free right now | The paid hours of the zone (the "why" line says when they start again) |
| `TimeLimited` | `--verdict-free` | `timer` | Free for 2 h | The time limit ("Limit 2 h") |
| `Pay` | `--verdict-pay` | `euro` | Pay here | The paid hours (the tariff is in the sheet under the banner) |
| `Reserved` | `--verdict-pay` | `block` | Don't park here | None for now: the "why" line names the space |
| `ParkingDisc` | `--verdict-check` | `timer` | Use your parking disc | The disc limit |
| `CheckNumber` | `--verdict-check` | `warning` | Check the house number | The numbers the card covers |
| `CheckCard` | `--verdict-check` | `warning` | Check your card | What the card says to check |
| `CheckSigns` | `--verdict-check` | `warning` | Follow the signs | The condition, in words |
| `CantVerify` | `--verdict-unknown` | `cloud-off` | Can't check right now | "Read the street signs to be sure"; without a network the "why" line is "No connection. The app never guesses free." and "Try again" shows |

While the check runs, the banner shows the unknown fill, a spinner and "Checking this spot" (the previous answer is
never kept on screen while a new one is read). Before any position, it shows "Find a spot" and how to start (tap the
map, search, or my location). The titles come from the view model; this table is their source. A bUnit test renders
every `Verdict` and fails on one without a style.

### 4.2 Tab bar

Four tabs of equal width, icon over a caption, 56 dp high plus the safe area. The selected tab uses `--brand`; the
others use `--muted`. It has `role="tablist"`, and each tab `role="tab"` with `aria-selected`. Ids: `#tabHere`,
`#tabCar`, `#tabPlaces`, `#tabAccount`. While a timer runs, the Car caption is the time left (`0:28`), and its
accessible name stays "Car, 28 minutes left".

### 4.3 Buttons

- **Primary:** `--primary` fill, `--primary-ink` text, 48 dp high, full width in its row. At most one per view.
- **Secondary:** outlined with `--line`, `--fg` text.
- **Text:** no border, `--brand` text, for links such as "Not now" and "Privacy notice". A destructive text button uses
  `--pay`.

They are `RadzenButton`s styled through `radzen-theme.css`, with the label as a verb first ("Save place", "Go there").

### 4.4 Lists and rows

A row is 56 dp or more: leading icon, a title and an optional secondary line, then a trailing chip, chevron or switch.
Rows are separated by a `--line` hairline, not drawn as cards. A row that opens something has a chevron.

### 4.5 Chips

Pills with a tinted fill and the matching ink: free (`--free-bg`, `--free`), pay, check and neutral. A chip always has a
word ("Free", "Pay", "Check"), and an icon where space allows.

### 4.6 Sheets

Bottom sheets with the top corners at `--radius`, a grab handle, a title and an optional close button. They cover at
most 90 % of the height and scroll inside. Used for: spot details, map layers, search, and editing a place.

### 4.7 Fields

`RadzenTextBox`, `RadzenDropDown` and `RadzenNumeric`, with the label above, 48 dp high, `--surface-2` fill and
`--radius-control`. An error shows under the field in `--pay` and says what to do.

### 4.8 Empty states

An icon, a heading that invites ("Save where you park"), one line, and one primary button.

### 4.9 Floating map buttons

Round, 48 dp, `--surface` with `--shadow`, at the right edge of the map: my location, and map layers. The search pill
sits at the top of the map, under the banner.

## 5. Screens

Each screen lists what it shows, its states and the ids the tests read. The mockups shown to the owner on 2026-12-06
use the same numbers; they are not stored in the repository, so this section is the reference.

### 5.1 First run

- **1. Sign in** (`#signInScreen`). App mark, name, one line on what the app does, one line on why sign-in is needed,
  "Continue with Google" (primary), "Privacy notice" (text). States: signing in (spinner in the button), no network,
  Google Play services missing, refused, failed; each with a plain sentence and "Try again".
- **2. Welcome** (step 1 of 3). Four benefits as rows: free or pay for the spot you're on; nearest free spot with
  directions; delivery bays, works and red zones; find your car and timer reminders. "Next" (primary), "Skip" at the
  top right goes to step 3.
- **3. Location** (step 2 of 3). Why "all the time" is needed, and the three steps Android shows. "Allow location"
  (primary), "Not now" (text). When it is already granted, this step is skipped.
- **4. Residents' card** (step 3 of 3, `#cardForm`). "Scan my card" (`#scanBtn`) as a large outlined button, then
  "or enter it", the municipality and the sector. "Start parking" (primary) saves the card and opens Here. A user
  without a card picks "I don't have a card", and the app answers for everyone.

The step indicator shows three dots. The flow runs once per install; the card and location can be changed later
from Account.

### 5.2 Here

- **5. Finding the position.** Unknown banner with "Checking this spot", the map with the search pill and the map
  buttons, the tab bar.
- **6. Free for you.** Free banner, map with the street segments coloured, primary "I parked here" (new id
  `#parkedHere`), and a chevron button that opens the details.
- **7. Pay here.** Pay banner with the tariff. Under the map, the nearest free spot card (`#nearest`): a free chip,
  distance and walking time (distance at 80 m per minute), the street and sector, "Go there" (primary, opens Waze or
  Google Maps as set in Account), and "Pay with app" (secondary). Loading, none found and failure keep their current
  sentences.
- **8. Check the house number.** Check banner with the numbers the card covers. When the decision carries the ranges,
  the banner text is the answer; there are no "Even" and "Odd" buttons (see section 10, question 2).
- **9. Spot details** (sheet). Why (the rule in one sentence and the tariff for others), Watch out (chips for delivery
  bays, disabled spaces, works and events nearby), the sources and the time of the check, and "I parked here". On a paid
  spot, Why ends with "Pay with" (`#detailsPayApps`): EasyPark, Seety and, when a plate is saved, "Copy plate" with the
  plate (`#copyPlate`). After a return from a payment app, a small sheet (`#timerOffer`) asks "Did you pay for
  parking?" with "Set the timer" (primary, opens the timer sheet) and "Not now" (text). It isn't shown while a timer runs.
- **10. Search** (sheet, `#searchForm` and `#searchInput`). The search field at the top, the results as rows (no
  verdict chip: a verdict per result would need one check per row, so the spot is checked once it is picked), then the
  recent searches. Picking a result moves the map and checks that spot.
- **11. Map layers** (sheet, `#layersPanel`). The five switches of today (`data-layer` kept) and the legend as chips.
- **12. Dark scheme.** Every screen in the dark tokens. The banner keeps its meaning through the darker fills.

The location-off and "allow all the time" prompts (`#permBanner`) appear as a row under the banner, with one primary
button and "Later" as a text button.

### 5.3 Car

- **13. Car parked.** Top to bottom:
  - A small label "Your car", then the address as one button (`#carShow`) with the address as its title, when it was
    parked as its second line, and "Map" with a chevron on the right. It returns to Here and shows the car on the one
    kept map (ADR-0030); there is no second map and no separate "Show on map" button. The zone chip (`#carZone`) shows
    what the app said when the car was parked.
  - The timer card (`#timerCard`, a `--surface-2` card). Without a timer: a timer icon, "No parking timer", "Get a
    reminder 10 minutes before your time runs out." and the secondary button "Set a timer" (`#timerSet`). With a
    timer: a ring of about 120 px (`#timerRing`) with the time left and "left", in `--warn` under 15 minutes and
    `--pay` once over; beside it "Ends at HH:mm" (once over: "Your parking time is over."), the line "Reminder at
    HH:mm, and at the end." (under 15 minutes: "Less than 15 minutes left."; once over: "The time is over."), and the
    secondary buttons "+30 min" (`#carAdd`) and "Change" (`#timerChange`). "+30 min" exists only while a timer
    exists.
  - "Walk to my car" (`#carWalk`, the only primary button) with "Opens walking directions in Google Maps." under it.
  - "Choose the exact space" (`#carSpace`, outlined): opens the choice of the space on the map (below).
  - The alerts row (`#alertsToggle`): "Save my car automatically", "Tells you if the spot is free or paid. Needs
    location “all the time”."
  - At the bottom, the destructive text button "I left, clear my car" (`#carClear`). It clears the car and stops the
    timer, then shows "Car cleared and timer stopped." (or "Car cleared." without a timer) with "Undo"
    (`#toastAction`) for 8 seconds. Undo saves the car back and, when the timer has not ended, schedules its alarms
    again without a message.
- **Shared car** (ADR-0058). While the car is shared, the car tab carries the chip "Shared car". For the second person,
  a line under the address (`#carSharedDetail`) holds the cautions, the parking hours rule and the paid hours, and the
  verdict on the screen and in the alerts is the server's answer: "Free here", never "Free for you here". Without an
  answer it says "Could not check the shared car. Follow the signs.", never free. The second person gets no hint about
  the nearest free spot.
- **14. No car saved** (empty state). An icon, "Save where you park", "The app saves your car by itself when you stop
  driving. You can also save it now.", "My car is here" (`#carHere`, primary) with "Uses your position now." under it,
  and the alerts row.

Setting the timer opens a sheet titled "Parking timer" ("Change the timer" while a timer runs) with the presets
(`#timerPresets`), a stepper with "−" (`#timerLess`) and "+" (`#timerMore`) in 15-minute steps from 15 minutes to 24
hours, the line "Ends at HH:mm · reminder at HH:mm", the primary "Start timer" (`#timerStart`, "Update timer" while a
timer runs) and, while a timer runs, the destructive text "Stop the timer" (`#timerStop`). Every target is at least
44 px. The texts live in `CarTabTexts.resx`.

**Choosing the space** (T11). After a detected parking, after the car is saved by hand, from `#carSpace` or from the
alert, the map opens on the parking spaces within 60 m of the car as larger white dots, with the nearest one in the
brand blue. The search bar, controls, sheet and tab bar are hidden, as in the place picker. A bar at the bottom shows
"Which space is your car in?", "Tap the right point on the map", "Not in a marked space" and "Confirm" (primary). A tap
selects the nearest dot and does not move the map. Back and "Not in a marked space" leave the car where it was. Without
a space nearby, an automatic offer shows nothing and `#carSpace` says why.

### 5.4 Places

- **15. Your places** (`#placesView`). Home, Work, then the favourites, each a row with the address, a verdict chip and
  an edit button. The chip is Free, Pay or Check, in the tone of the verdict banner (it uses the same verdict-to-tone
  mapping, and a pay answer without a zone is still Pay), or a small spinner while the answer is read. Each saved place
  is decided when the tab opens, through the same query as Here with the card of the user (at most 10 places, 3 at a
  time, an answer kept for 2 minutes). You save the exact address; the app finds where to park near it:
  - When the place itself is free for your card, the chip is "Free".
  - Otherwise (paid, check, or an address point on a building, away from the street), the app looks for the nearest
    spot that your card makes free, the same search as "Find free parking". The chip is "Free · 60 m" and a line under
    the address, in the colour of the chip, names the street: "Free on Rue Lens, 60 m away". With no such spot in the
    search area, the chip is "No free spot" (pay tone) and the line says so.
  - When the answer could not be read (no connection, a public source down, no card, or a check that failed), the line
    gives the reason and the chip is a "Retry" button that decides that place again. Such an answer is not kept, so the
    next opening tries again too. The app never shows free without a source (ADR-0024).

  A place that is not set shows "Set home" or "Set work" and starts the picker on Here. "Add a place" (secondary). A
  tap shows the place on the map in Here.
- **16. Add or edit a place** (map picker). The header "Move the map to the place", a fixed pin in the middle of the
  map, the address under it, the kind as chips (Home, Work, Favourite), the name, "Save place" (primary), and "Remove"
  (destructive text) when editing. The rules of today's picker stay (Brussels only, nothing written before Save). The pin
  can stay on the building of the address: the Places tab looks for the parking spot.

### 5.5 Account

- **17. Account.** A person icon and the short account id (the app holds no name or email, so no initials), the sync
  line, then rows: Residents' card, Vehicle, Notifications (`#menuNotifications`, opens the notification settings of the
  phone), Navigation app (`#menuNavigation`, a small sheet: Waze or Google Maps, kept like the appearance and used by
  "Go there" on the nearest free spot, which shows the chosen app as the primary button and the other as a text button),
  Appearance (a sheet: follow phone, light, dark), Language (`#menuLanguage`, only when signed in, showing the name of the
  language in use; the sheet `#languageChoices` lists English, Français and Nederlands, each in its own language, with a
  check on the current one), Privacy and data, then "Sign out" (`#signOut`) and "Delete account" (`#deleteAccount`) as
  destructive text rows. The confirmation of the deletion and of a sign-out with
  changes that are not saved stay in the account sheet.
  The section "Shared car" (`#carShareSection`, ADR-0058) shows while sharing is switched on or
  the running app already knows of a share. Without
  a share it says what the other person sees and can do, with "Share my car" (the code `#carShareCode` and the time it
  works until) and "Enter a code". "Enter a code" asks for the code, says what you will see and can do ("Use this car"),
  and, when you still have a saved car, asks "Clear my car and continue". With a share it says who can do what and offers
  "Stop sharing", which asks once more. When the app cannot read the side, "Check again" is offered. While the car is
  shared, the exact space switch says "Paused while the car is shared: nobody sees its exact space." The texts live in
  `CarShareTexts.resx`, in English, French and Dutch.
  With a saved vehicle, the Vehicle row has a note on the Brussels low-emission zone (LEZ), in words with a tone:
  "LEZ: allowed" or "LEZ: allowed until" and the day (`free`), "LEZ: not allowed" (`pay`), "LEZ: depends, check the details"
  (`check`) and "LEZ: cannot tell" (`unknown`).
  A choice in the language sheet is written to the account first. Only when that worked does the sheet close and the page
  load again in the new language; offline the three choices are disabled and `#languageOffline` says a connection is
  needed, and when the server does not store the language `#languageError` says so and the language stays as it was.
- **18. Residents' card** (pushed inside the Account tab, `#accountCardView`, back arrow `#pushedBack`; back pops to
  Account, and a save pops too). The content is the `CardForm` component, which the first-run flow can reuse. The
  renewal warning (`#cardWarning`) when the card expires within 30 days, "Scan again", the municipality, the sector, the
  end date, and "Save".
- **19. Vehicle** (pushed inside the Account tab, `#accountVehicleView`, `#vehicleForm` in the `VehicleForm`
  component). The vehicle is kept with the account, so the screen needs the network: offline it says "Your vehicle is
  kept with your account. Connect to see or change it." with "Try again". The user picks the make, then the model or
  variant, from the API (a filtering drop-down for makes and models, cards for variants), or "Not in the list" for a
  manual entry. The form then shows the energy, battery and charging prefilled from the variant, and the user confirms
  or edits every value, including the Euro class, which is only a hint ("Check your registration certificate").
  Under these values, a block headed "Brussels low-emission zone (LEZ)" (`#vehicleLez`) holds one sentence that follows
  the fuel and the Euro class (`#vehicleLezState`), the day the rules were read with "For information only, not a legal
  statement" (`#vehicleLezDate`, hidden while the rules are not available) and the button "Check on lez.brussels"
  (`#vehicleLezLink`), which opens the official website in the language of the app.
  "Save" sends the vehicle to the account; a conflict from another phone reloads it with "Changed on another phone".
  A footnote under the vehicle credits the data sources (see [THIRD-PARTY-NOTICES.md](../../THIRD-PARTY-NOTICES.md)).
  Design: [ADR-0042](../adr/0042-keep-the-vehicle-with-the-account-and-pick-it-from-a-server-catalogue.md).

### 5.6 System screens

- **20. Notifications.** The parking alert has a verdict word first ("Pay: you parked in a pay zone"), the address and
  tariff, and two actions, "Start timer" (question 3) and "Choose space" (5.3). The timer reminder says
  the time left and the street. Channels keep their names.
- **21. Can't check, offline.** Unknown banner with "Can't check right now", "No connection. The app never guesses
  free.", "Try again" (primary), and "Read the street signs to be sure".
- **22. Update required** (`#updateRequiredScreen`). "Update to keep parking right", one line that the data stays on the
  phone, and "Get the update" (primary).

## 6. Words

- Short, sentence case, verb first on buttons: "Save place", "Go there", "Try again".
- Errors say what happened, then what to do: "No connection. Try again."
- The product speaks as "the app" or with no subject; the driver's things are "your".
- No "please", no "successfully", no exclamation marks.
- The existing French terms the driver sees on signs stay where they help ("carte riverain").

## 7. Accessibility

- Contrast of at least 4.5:1 for text, 3:1 for icons and borders.
- Every icon-only button has an accessible name.
- The banner is a live region, the tab bar a tab list.
- Text scales to 200 %; the banner wraps rather than truncates.
- Nothing needs a gesture without a button: the sheets can also be opened and closed with buttons.

## 8. Delivery

Each pull request ships on merge (every merge to `main` releases the APK). The order puts the largest gain first and
keeps every release usable.

| PR | Content | Screens |
| --- | --- | --- |
| UI1 | The tokens in `style.css` and `radzen-theme.css`; the verdict banner in today's layout; the Appearance setting | 5 to 8, 12, 21 |
| UI2 | The tab shell and the Car tab; `CarDialog`, `CarChip` and the side menu go | 13, 14 |
| UI3 | The Places tab and the restyled map picker; `FavouritesDialog` goes | 15, 16 |
| UI4 | The Account tab and its pushed views; `AccountSheet` goes | 17 to 19 |
| UI5 | The first-run flow, the sign-in and update screens restyled; `WelcomeDialog` goes | 1 to 4, 22 |
| UI6 | The details, layers and search sheets; the notification texts and actions | 9 to 11, 20 |

Every pull request of the redesign:

- reads `blazor-components` and the C# skills, keeps view models free of Radzen, and adds or updates bUnit tests;
- moves the emulator test's selectors in the same change, and passes `run-emulator-test.mjs` locally;
- adds screenshots of its screens, light and dark, to the pull request description;
- checks the contrast of new colour pairs, and the layout at 200 % font size;
- updates this document, architecture section 3.12 and the changelog.

All six parts are delivered together in one pull request; the table stays as the breakdown of the work.

## 9. Out of scope

- The low emission zone check on the vehicle view, drawn in the mockups: a separate feature with its own data source.
- New map layers or new data. The redesign changes how answers are shown, not how they are computed.
- Tablets and landscape layouts.

## 10. Open questions

1. **Live verdicts on Places.** Decided (UI3): one decision per saved place each time the tab opens, through the same
   query as Here, kept for 2 minutes per place, at most 10 places, 3 at a time. When the place is not free, the
   nearest free spot for the card is shown instead; a place without an answer shows the reason with "Retry" (section
   5.4, track T1 of the owner rules work plan).
2. **Even or odd.** Decided (UI4): the "Check the number" decision carries no number ranges, only the banner text, so
   the banner text stays the answer and there are no Even and Odd buttons.
3. **Notification actions.** Decided (UI4): "Go to free spot" needs the nearest spot computed in the background, which
   the alert does not do. The alert has "Start timer", which opens the app on the Car tab with the timer sheet, and
   since T11 "Choose space", which opens the choice of the space on the map.

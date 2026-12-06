# ADR-0040: Answer-first screens with a bottom tab bar over one kept map

- Status: Proposed
- Date: 2026-12-06
- Deciders: Gihed Annabi
- Supersedes: ADR-0030 in part (the side menu), on acceptance

## Context

The owner wants the whole phone UI redone so that it looks more professional and is easier to use. Three directions
were drawn on 2026-12-06: A, a refined map-first layout; B, answer first with a bottom tab bar; and C, a card
dashboard. The owner chose B and asked for every screen to be drawn. The screens are specified in
[the UI design specification](../reference/ui-design.md).

Forces:

- The answer, "may I park here with my card?", is the product. Today it sits in a status block inside a bottom sheet,
  under the search bar and chips, and has to be read at a glance from a car.
- ADR-0030 keeps one route (`/`), because the Leaflet map is a singleton that a second route would destroy. It also
  puts Home, Work, the favourites, My vehicle, the card and the account in a side menu, and every other screen in a
  dialog. Every screen needs two taps, and the side menu hides what the app can do.
- ADR-0020 chose Radzen for the screens and Leaflet for the map. Radzen 13.1 has bottom side dialogs
  (`DialogPosition.Bottom`) and ships free Material themes with dark variants.
- The style sheet already has light and dark colour tokens (`style.css`), which `radzen-theme.css` maps onto Radzen.
- The emulator test reads element ids (`#status`, `.hero-title`, `#menuBtn`, `#carHere`, and others). They must keep
  working, or move together with the test.
- ADR-0024 forbids showing an answer as free when it could not be checked.

## Decision

1. **Answer first.** The Here view opens with a full-width verdict banner at the top: a colour, an icon and a short
   title for every `Verdict`, then one line saying why and one saying until when and how fresh the data is. The map
   fills the space below the banner, and one primary action sits under the map. Colour never carries the meaning
   alone. `CantVerify` and a failed check use a neutral banner, never green.
2. **A bottom tab bar replaces the side menu.** It has four tabs: Here, Car, Places and Account. The Car tab's label
   shows the time left when a parking timer runs. The side menu (`AppMenu`) and `#menuBtn` are removed.
3. **Still one route, and the map is kept.** The tabs are views of the page `/`, not routes. The map stays mounted
   under every tab: the Car, Places and Account views cover it without destroying it, and the map is resized
   (`invalidateSize`) when Here comes back. ADR-0030's reason for one route stands.
4. **Sheets, not dialogs.** Details, map layers, the card, the vehicle and place editing open as bottom sheets through
   `DialogBridge` and `DialogService.OpenSide` with `DialogPosition.Bottom`, or as views pushed inside a tab. The
   welcome dialog becomes a first-run flow of three steps after sign-in: welcome, location, then the residents' card.
5. **One design system.** The colour, type, spacing, radius and elevation tokens in the specification are the only
   values the styles use. They extend the existing variables in `style.css`, keep the dark scheme, and are mapped
   onto Radzen by `radzen-theme.css`. The Radzen base theme stays `default-base.css`, because `radzen-theme.css`
   already overrides it.
6. **Back button.** `IBackNavigation` keeps working: it closes the newest sheet or pushed view first, then returns to
   Here, and leaves the app only from Here with nothing open.
7. **Delivery one screen group per pull request.** The order and the acceptance of each pull request are in the
   specification. The emulator test and its selectors change in the same pull request as the screens they read.

## Consequences

### Positive

- The answer can be read in one glance, and every main screen is one tap away.
- The map is still built once, so its layers and position survive tab changes.
- One set of tokens makes the screens consistent and the dark scheme reliable.
- The verdict styles are defined once for all ten `Verdict` values, so a new value cannot ship unstyled.

### Negative

- It is a large change spread over several releases. Each merge ships, so the app mixes old and new screens for a
  while.
- The map under a covering view still uses memory. It is not shown, but it is not freed.
- The tab bar takes about 56 dp of height from the map.
- The emulator test needs new selectors, and many bUnit tests change with the markup.
- The side menu entries move. Users of the current app have to find them again, in the Places and Account tabs.

## Alternatives considered

- **A, refined map first** - rejected by the owner: the answer stays small, inside the sheet.
- **C, card dashboard** - rejected by the owner: slower when the only question is whether you can park here.
- **One route per tab** - rejected: a route change destroys the map (ADR-0030), and keeping a map object alive outside
  its component costs more than covering it.
- **A Radzen theme swap to `material-base.css`** - rejected for now: `radzen-theme.css` already maps the app's tokens
  onto `default-base.css`. A theme swap changes every Radzen component at once, which breaks the plan of shipping one
  screen group at a time.

## References

- [ADR-0020](0020-use-radzen-for-the-phone-screens-and-keep-leaflet-for-the-map.md): Radzen and Leaflet; unchanged.
- [ADR-0024](0024-fall-back-to-upstream-services-when-the-api-cannot-answer.md): never free on failure.
- [ADR-0030](0030-keep-one-map-page-with-a-side-menu-and-dialogs-through-dialogservice.md): this decision supersedes
  its side menu, and keeps its single route, `DialogBridge`, layers and back button.
- [UI design specification](../reference/ui-design.md).

# ADR-0041: Suggest addresses while typing with Photon

- Status: Accepted
- Date: 2026-12-06
- Deciders: Gihed Annabi

## Context

The search box and the place picker list matches only after the user submits the text. The service behind a submitted
search, OpenStreetMap Nominatim, forbids autocomplete in its usage policy: at most one request per second and no
search-as-you-type. The user still expects to see suggestions while typing an address.

## Decision

- **Photon for suggestions.** While the user types, the phone asks the Photon service of komoot
  (`https://photon.komoot.io/api/`) directly. A submitted search still goes to Nominatim, unchanged.
- **Debounce and minimum length.** A request is sent only for a text of at least 3 characters after trimming, once the
  text has stayed unchanged for 300 ms. A newer text, a submit or a pick cancels the timer and the request in flight, and
  an answer that arrives after that is ignored.
- **Same area, no position.** The request is limited to the box of the Brussels-Capital Region and asks for French. It
  carries the typed text and the generic product name only, no position and nothing that identifies the user.
- **A separate port.** `IAddressSuggestions` is separate from `IAddressSearch`, so that the two services and their
  usage rules do not mix.
- **Silent failure.** A failed or empty suggestion request shows nothing: no toast and no open list.

## Consequences

### Positive

- Suggestions appear while the user types, and the Nominatim policy is kept.
- A failure of Photon costs nothing but the suggestions: the submitted search works as before.

### Negative

- Photon is a fair-use public service with no service level agreement. It can slow down, refuse or change without notice.
- The typed text goes to a second third-party service, which the privacy notice and the README now list.

## Alternatives considered

- **Nominatim for suggestions** - rejected. Its usage policy forbids autocomplete.
- **Our own server for suggestions** - rejected. It would add a service to run and an index to keep for a convenience.
- **No suggestions** - rejected. The user asked for them.

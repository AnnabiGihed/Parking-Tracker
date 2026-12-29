# ADR-0058: Share one parked car between two accounts through a link

- Status: Proposed
- Date: 2026-12-29
- Deciders: Gihed Annabi
- Related: [ADR-0043](0043-keep-the-drivers-data-and-the-reference-data-on-the-server.md),
  [ADR-0054](0054-show-the-exact-space-of-a-consenting-drivers-car-to-signed-in-users.md),
  [ADR-0055](0055-guess-a-car-park-from-a-signal-lost-while-driving-near-one.md),
  [ADR-0056](0056-plan-the-alerts-before-the-paid-hours-on-the-phone.md)

## Context

Two people can use the same car. Each account has its own parked car, so the person who did not park does not know
where the car is or when it must move.

The owner of the app chose:

- both people see the car, and either phone can save a new place or say that the car left;
- the second person gets only the answer for the place, never the card number, the plate or the reasons;
- the feature is released switched off, until a new privacy notice is published.

Forces:

- The answer depends on the parking card of the person who owns the car.
- The parked car is an encrypted document of one account (ADR-0043).
- Two phones can save, move or clear the same car at almost the same time, and each phone detects parking by itself.
- The server sends no push messages.

## Decision

We link a second account to the parked car of the first, and we compute the second person's answer on the server.

1. One row in `car_shares` links the account that owns the car to at most one second person. An account is the second
   person of at most one car, and links do not chain.
1. The owner shows a code of 8 characters. It is valid for 15 minutes, works once and is stored as a hash.
1. The second person reads and changes the owner's parked car. The server resolves the link again inside the lock of
   the car and refuses a change that started under another link.
1. The server computes the second person's answer with the owner's card
   (`GET /api/v1/me/parking-session/answer`). The answer holds a verdict, the verdict of the paid hours, the parking
   hours rule and a closed list of cautions. It holds no reason, card detail or plate.
1. The decision engine runs in the API with the published data, through adapters that the shadow comparison also uses.
1. While the car is shared, its exact space is not shown to other users (ADR-0054), because only one person agreed.
1. A share has an opaque key (`shareKey`) that the phone only compares. A phone swaps the car it holds only for a
   change to or from the second person's side: it then forgets the former car, replaces the reminders and never sends
   a waiting change to the other car.
1. A phone that has not read its side yet works as without sharing, with two limits. Nothing it saves, times or clears
   then reaches another person's car: when the phone learns that it is the second person's, it drops a car or a timer
   and reports it as not saved. A place that only the own card makes free is not announced as free.
1. While the car is shared, a phone saves or clears it by itself only when the trip started at that car.
1. The car's time decides between two changes: a late "I left" never removes a newer car.
1. Each of the two people can end the link at any time, and the parked car stays with its owner. While sharing is
   switched off, the server gives the second person their own car and tells that phone of no share, so that both agree.
   The owner's phone shows the share until the app restarts.
1. The setting `CarSharing:Enabled` is off by default.

## Consequences

### Positive

- Both people see one car, one timer and one answer.
- The card stays with its owner, and deleting either account removes the link.

### Negative

- Each person sees where the other parked.
- The second person can learn where the card is valid by saving places. The rate limits of the account routes only slow
  this down; the owner sees each saved place.
- An answer without parking hours can show that the owner has no valid card. While a data source is partly
  unavailable, the server can give "no answer" for one kind of card and an answer for another, which hints at the kind
  of card the owner has.
- While the setting is on and the phone cannot read its side, a save waits, also for a person who shares nothing.
  It also waits with the setting off while the client configuration has never loaded and its request fails.
- A change that waits lives in the memory of the app only. It is lost when the app process ends.
- A timer that one phone stops can still ring on the other.
- A share that changes while the app is closed is noticed only at the next opening.
- Shares are kept while the setting is off and work again once it is on (see
  [the configuration reference](../reference/configuration.md)). Until then neither person can
  stop in the app, apart from the owner while the app keeps running.
- The other phone learns of a change only when it refreshes, because there are no push messages.
- A second person without a connection cannot get a new answer.
- The API loads the decision engine and its data, which takes memory. The Release image of the API, with a small data
  set, used 133 MiB after 200 answers and 101 MiB before the engine; its limit is 224 MB.
- The lock works for one API instance only, as ADR-0054 already requires.

## Alternatives considered

- **Send the card, or the areas it covers, to the second phone.** No engine on the server, but it gives the second
  person card data that they must not see.
- **Let the owner's phone compute the answer and upload it.** The answer would be old or missing when that phone is off
  or offline, which is when the second person needs it.
- **Copy the parked car into both accounts.** Two copies differ after the first missed update, and each copy needs its
  own removal.
- **Invite by e-mail.** The app keeps no e-mail address.

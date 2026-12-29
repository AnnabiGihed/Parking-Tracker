# ADR-0057: Show the parked car in a home screen widget

- Status: Accepted
- Date: 2026-12-28
- Deciders: Gihed Annabi
- Related: ADR-0002, ADR-0043, ADR-0044, ADR-0056

## Context

A driver has to open the app to see where the car stands, whether it is free there and until when. The owner wants to
read this on the home screen: the street without the house number, whether the car is free there, and the time left or
the start of the paid hours. A tap opens the Car tab.

Forces:

- A home screen is visible to anyone who looks at the phone.
- The phone keeps no copy of the account data in its storage (ADR-0043), and the server sends no push messages.
- The app already decides a place with one query, and already plans alarms around the paid hours.
- Android redraws a widget at most every 30 minutes on its own, and limits background work.

## Decision

We add one Android home screen widget, drawn with `AppWidgetProvider` and `RemoteViews`.

- The Application layer decides what the widget says (`CarWidgetReader`) from the saved car, the running timer and the
  spot decision. It adds no rule of its own. When something cannot be read or decided, it says "Open the app to check",
  never "free".
- We show the street without house number, postal code or city. A car parked on the street is saved without words, so
  the widget then names the street of the surface that the decision is based on.
- We show clock times in Brussels time, never a countdown.
- `CarWidgetUpdater` draws the widget when the car, the timer or the card changes, the plan of the alerts changes, the
  app is opened, the network returns, the user signs in or out, the language changes, the phone starts, Android asks
  (every 30 minutes) and at the next change, through an inexact alarm (request code 4310). A later request wins, and a
  sign-out is shown at once.
- Without a widget on the home screen the app reads nothing for it.
- The app writes nothing to storage for the widget and logs no street or position.

## Consequences

### Positive

- The driver reads the answer without opening the app.
- The widget follows the same rules as the screen and the alerts.

### Negative

- The street and the status are visible to anyone who sees the home screen.
- What the widget shows can be up to 30 minutes old, or older when Android delays the update or the alarm.
- Android keeps the last drawn text for the home screen, so it stays there while the app does not run.
- Each drawing while a widget is placed needs a request to the server and to the sources of the decision; without a
  connection the widget only says to open the app.
- The Android classes have no automated tests.

## Alternatives considered

- **Full address:** rejected, because it tells anyone who sees the screen exactly where the car stands.
- **Countdown:** rejected, because the widget is not redrawn every minute, so a countdown would be wrong.
- **Push messages from the server:** rejected, because the server sends none and would need the rule of each parked car.
- **Keep the state on the phone and draw it from there:** rejected, because ADR-0043 keeps no account data in the
  phone's storage.
- **Jetpack Glance (Compose):** rejected, because it has no maintained .NET binding in this project and the layout is
  three lines of text.

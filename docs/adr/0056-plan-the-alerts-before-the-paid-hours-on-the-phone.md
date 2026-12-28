# ADR-0056: Plan the alerts before the paid hours on the phone

- Status: Accepted
- Date: 2026-12-28
- Deciders: Gihed Annabi
- Related: ADR-0002, ADR-0033, ADR-0043, ADR-0055

## Context

A car parked outside the paid hours gets the answer "free now". Nothing warns the driver when the paid hours start
again, for example at 09:00 the next morning, so a forgotten car gets a fine.

The owner chose one alert 30 minutes before the paid hours start, repeated every paid day until the car is moved or
cleared.

Forces:

- The phone already asks for the answer of a place, and the answer holds the rule of the zone.
- The phone already shows exact alarms while the app is closed, for the parking timer.
- The server keeps decision codes only for a parked car, not the rule (ADR-0043), and sends no push messages.
- The alert should also come without a connection.
- The card, the car and the rules can change while the car stays parked.

Options considered:

1. Plan local alarms on the phone from the spot answer.
1. Send a push message from the server.
1. Store the parking rule with the parked car and compute the alerts from the stored rule.

## Decision

We adopt option 1.

1. The phone plans the alerts from the answer of the place, including the verdict that applies during the paid hours.
1. It plans the next seven paid days at once, one alert 30 minutes before each start, in their own notification
   category "Paid hours".
1. Nothing is stored. The plan is in memory, and the alarms are in the system of the phone.
1. The plan is built again when the car or the card changes, when the app opens, when the network returns, after a
   restart or an update, after a change of language and after an alert.
1. An alert that is due but not shown yet keeps its alarm when the plan of the same parked car is refreshed. A car that
   is saved again or gets another place starts over.
1. The answer "can't verify" keeps the alerts of the same car. A card that covers the place, a free zone and a car
   park give no alert.

## Alternatives considered

- **Server push** (option 2): the alert would not depend on the phone's state, but the server would have to keep the
  place and the rule of every parked car, and needs a push service that the app does not have.
- **Store the rule with the parked car** (option 3): the alerts could be rebuilt without a connection, but it changes
  the stored and the transported car, and an old rule would be trusted after it changed.

## Consequences

- Positive: no server, database or API change, and the alerts come without a connection for seven paid days.
- Positive: a change of the card or of the rules is followed at the next refresh.
- Negative: a phone that stays unused and offline for more than seven paid days gets no further alert.
- Negative: after a restart of the phone without a connection the alerts are lost until the app can check again.
- Negative: a card that expires while the car is parked is noticed only at the next refresh.
- Negative: without the permission for exact alarms an alert can come some minutes late.
- Negative: the alert does not look at the parking timer, so it also comes when the day is already paid.
- Negative: temporary parking bans and roadworks are not part of the alert.

# ADR-0055: Guess a car park from a signal lost while driving near one

- Status: Proposed
- Date: 2026-12-23
- Deciders: Gihed Annabi
- Supersedes: ADR-0033 (in part: the place that is saved for a parking in a car park), ADR-0046 (in part: the 150 m
  radius, for a car in a car park)
- Related: ADR-0009, ADR-0039, ADR-0043, ADR-0045, ADR-0054

## Context

The app treats every parking as a parking on the street. After a drive into an underground car park it saves the place
where the phone found its position again, which is often the pedestrian exit. It then shows the rules of that street,
offers the marked spaces around it and tells the availability service that a space on the street was taken.

On 2026-12-23 the owner asked that the app tell driving into a car park from parking on the street.

Forces:

- **A wrong guess can cost a fine.** A driver who parked on the street and reads "in a car park" may not pay.
- **GPS disappears in a garage, and in a tunnel.** Both begin the same way. After a tunnel the car drives on.
- **GPS stays in open car parks**, on roofs and often on the upper floors of a building.
- **Brussels Mobility publishes the car parks** as one point each, with a name. The data does not say that the point is
  the entrance, and nobody checked it on site. Private garages are not in it.
- **A request for the car parks near a phone tells the server where the phone is**, and its time tells when it drove.
- **The server's published car parks need a connection**, which a garage may not have.

Options considered:

1. Take the nearest published car park whenever the car parks close to one.
1. Guess a car park only when the signal was lost while driving and a published car park is near that place; let the
   driver correct it.
1. Only add a button, without a guess.
1. Use the barometer or the light sensor of the phone.

## Decision

We adopt option 2, with the button of option 3 for the car parks that the guess misses.

1. **The sign is a signal lost while driving.** `ParkingDetector.FindSignalLoss` gives the last good fix before the
   loss when all of these hold:
   - the trip was confirmed, and the car went at vehicle speed at most 15 s before the loss;
   - no good fix came for at least 20 s;
   - afterwards the car did not drive on: no two fixes in a row above walking speed and no fix more than 200 m away.
     Once the user walked, only two fixes in a row at driving speed, or a new ride, count as driving on;
   - the user did not leave the vehicle in the 15 s before the loss, and did not start walking within 30 s after it.
     That is a driver who parked on the street and went into a building.
1. **When and by which path a parking is reported does not change** (ADR-0033). The loss is only read when a parking is
   reported.
1. **The car park must be near.** `CarParkRule` needs a published car park within 150 m of the place of the loss. It
   names the car park only when the second one is at least 50 m farther. Being near a car park is never enough.
1. **The saved place is the place of the loss**, with its accuracy. It is closer to the entrance than the place where
   the signal came back.
1. **A guess keeps the rules of the street.** The app says "probably in a car park" and shows "If you are on the
   street: ..." with the usual answer. Only the driver's own word hides the rules.
1. **The driver has the last word.** The Car tab has "The car is in a car park" and "The car is on the street".
1. **Nothing is shared for a car in a car park**, guessed or confirmed: no anonymous stop or departure (ADR-0045), no
   choice of a space and no occupied space (ADR-0054). When the driver corrects a guess to the street, the stop is not
   reported afterwards.
1. **The state travels with the car.** `placeKind` of `/me/parking-session` is `CarParkGuessed`, `CarParkConfirmed` or
   absent. The server refuses other codes, and a car park together with `spaceConfirmed`. An app that does not know a
   code reads it as the street, where the rules are shown.
1. **The list is read ahead, for the whole region.** While the parking alerts run, each phone reads the same 16 tiles
   once a day, and again after 15 minutes when a reading failed. The rhythm does not follow the trips. A list with a
   missing tile is not used. It stays in memory only. Without a list the parking is handled as on the street.
1. **A car in a car park is recognised within 300 m** instead of 150 m when a trip begins, because the exit can be on
   another side of the block than the entrance.

## Consequences

### Positive

- The driver finds the garage again by name or by its entrance, not by the pedestrian exit.
- The app no longer reports a space on the street as taken or freed when the car was in a garage.
- A tunnel, a traffic jam and a street next to a car park keep today's behaviour.

### Negative

- Open-air car parks, roofs and garages with reception are not recognised. The button covers them.
- A private garage near a published car park gets the wrong name or a wrong guess. One that is not near any is treated as
  the street.
- A driver who loses the signal in a narrow street or a short tunnel next to a car park and parks right there gets a
  wrong guess. The rules of the street are still shown for that reason.
- A bus boarded between 150 m and 300 m from the garage is now read as the car.
- The thresholds come from recorded shapes of trips, not from measurements in garages. The phone test must confirm them.
- Every phone with alerts on sends 16 more requests a day, and the car parks can be a day old.
- A phone that has no list yet, for example after a restart without a connection, makes no guess.

## Alternatives considered

- **The nearest car park, without a lost signal** - rejected. Streets with paid parking run past every car park, so most
  guesses would be wrong.
- **Only a button** - rejected as the only means. The owner wants the app to notice it.
- **Barometer or light sensor** - rejected. Not every phone has a barometer, weather and hills change the pressure, and
  a phone in a pocket sees no light.
- **Ask the server for the car parks near the phone at the moment of parking** - rejected. It would tell the server where
  and when somebody parked, and needs a connection inside a garage.
- **Hide the rules on a guess** - rejected. A wrong guess could cost the driver a fine.

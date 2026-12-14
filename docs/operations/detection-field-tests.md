# Detection field tests: protocol and accuracy measure

Run this protocol to measure how well the phone detects parkings and departures on real trips (T9, ADR-0046). The
detector decides in the phone and sends nothing to the server, so you keep the results on a paper or manual log sheet.
The phone-side checks of a single change are in [phone test: parking detection](phone-test-parking-detection.md); this
page covers the two-week measure.

## Before you start

1. Install the release APK on one phone and keep that version for all 14 days. A threshold change restarts the days.
2. Sign in, save a parking card, turn on parking alerts, and allow location all the time, notifications and
   **Physical activity**.
3. Open **Account**, then **Detection diagnostics**, and switch on **Record detection events**. The events stay in the
   memory of the app, without any position, and are erased when you switch off or the app stops. Switch it on again
   after each restart of the phone or the app.
4. Prepare the log sheet: one line per trip with the columns below.

| Column | What you write |
| --- | --- |
| Date, time | When you stopped or left |
| Kind | Parking, departure, ride (bus, tram, metro, taxi, passenger), walk or bicycle |
| Expected | What the app should do: "parked", "drove away" or "nothing" |
| What the app did | The notification and its minute, or "nothing" |
| Place error | Distance in metres between the saved car and the real car, estimated on the map |
| Remark | Anything unusual: tunnel, jam, no network, phone left in the car |

## Daily use

Use the app as you normally do for 14 consecutive days. At each trip, fill one line when you arrive: do not rely on
memory the next day. When the result looks wrong, open the diagnostics view before anything else and note the last
lines (state changes, the vehicle decision and the distance it used) in the Remark column; they are lost after a
restart.

## Scripted trips

Do each of these at least once, in the 14 days, and log them.

1. Trip under 3 minutes.
2. A long traffic jam.
3. An underground car park.
4. A fuel stop with the car left for a minute.
5. A passenger in another person's car.
6. A bus or tram ride with the car parked near the stop (within 150 m), and again with it parked far (over 300 m).
   Expected far: no "You drove away", no parking saved at the end of the ride, the car still shown as parked.
7. A metro ride.
8. A bicycle ride.
9. A walk past the car.
10. The phone left in the car while you walk away.
11. A parking with no network.
12. A parking with the activity permission refused.

## The measure

Count from the log sheet after the 14 days. The sample needs at least 30 real parkings and 5 transit rides.

| Measure | Definition | Target (to be accepted by the owner) |
| --- | --- | --- |
| Recall | Correct reports / real parkings | At least 95 % |
| False alarms | Reports with no parking (rides, jams) | At most 1 per week |
| Place | Correct reports within 30 m of the car | At least 90 % |
| Delay | Exit to report | Median 3 minutes or less, 95th percentile 6 minutes or less |
| Departures | "You drove away" correct; none during a ride | At least 95 %, zero false |

A report counts as correct when a parking was real and the saved place is within 30 m of the car. The delay is the time
between the moment you left the car and the notification.

## Reviews and changes

Review the log sheet once a week with the diagnostics lines of the wrong trips. A threshold change is a pull request
that cites the trips it fixes and restarts the 14 days. The thresholds that field data may tune are `StillFor`,
`LeftCarAfter`, `WalkAwayDistance`, `MinimumStop`, `DepartureDistance`, `CarOriginRadius`, `TripDistance`,
`ActivityTripDrivingTime` and `Cooldown`, all constants in the Domain.

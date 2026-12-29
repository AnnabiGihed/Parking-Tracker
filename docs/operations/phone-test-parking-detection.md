# Phone test: parking detection, vibration and battery

An emulator cannot reproduce real motion, GPS drift or activity transitions, so run this test on a real Android phone
after each change to parking detection (ADR-0033). It takes one normal day plus one short drive.

## Before you start

1. Install the release APK, sign in, save a parking card, and turn on parking alerts.
2. Allow location **all the time**, notifications, and **Physical activity** when the app asks.
3. In Android settings, note the app's battery use (Settings > Battery > App usage) and reset it if the phone allows.

## Checks

1. **Sitting still, app on screen.** Open the map, let it follow you, and sit indoors for 15 minutes.
   Expected: at most one vibration, when the first spot check finishes, and no "parked" message.
2. **Phone in your pocket.** With the app in the background, sit or walk at home for an hour.
   Expected: no vibration and no notification apart from the permanent "Watching where you park" notice.
3. **Walking outside.** Walk for 10 minutes past paid and free streets.
   Expected: no parking alert. With the app on screen, a vibration only when you clearly cross from a free to a paid
   zone (or back), at most one a minute.
4. **Drive, then park.** Drive at least 1 km, stop at a few traffic lights, then park and walk away.
   Expected: no alert at the lights; one "parked" notification about a minute after you walk away, or after 3 minutes
   if you stay in the car; the car icon is where you parked.
5. **Staying near the car.** Stay within a few streets of the car for 30 minutes after check 4.
   Expected: no second notification.
6. **Short trip.** Drive for about 2 minutes (about 800 m) and park again.
   Expected: one new notification for the new place.
7. **Battery.** At the end of the day, open the battery screen.
   Expected: Parking Tracker is not among the top consumers.
8. **Without the activity permission.** Refuse "Physical activity" (Settings > Apps > Parking Tracker > Permissions)
   and repeat check 4.
   Expected: parking is still detected, possibly later, and never twice.

9. **Drive away from the car.** After check 4, with the car saved, get in the car and drive more than 200 m, with the app
   in the background or on screen.
   Expected: one "You drove away" notification (a message on screen when the app is open); the car chip and the timer
   are gone, and no reminder of the timer comes afterwards.
10. **Walk away, no ride.** Leave the car, walk 300 m and come back without any vehicle.
    Expected: the car stays saved. With the parking alerts off nothing is detected: use "I left".

11. **Bus far from the car.** After check 4, walk to a stop more than 300 m from the car and ride a bus or tram for
    a few stops, then get off.
    Expected: no "You drove away" and no new parking; the car stays saved (ADR-0046). A bus boarded within 150 m of
    the car, or a car of someone else taken from the car's place, is still read as the car (known limit).
12. **Choose the space.** Park in a street with marked spaces and open the app from "Choose space" on the notification.
    Expected: the map opens near the car with the spaces as white dots and one highlighted. Note whether it is the right
    one, and otherwise how many dots away it was. Tap the right dot and confirm: the car moves to it, and the parking
    time and the timer do not change.
13. **Leave after choosing.** Drive away after check 12.
    Expected: "You drove away" as in check 9.
14. **Show the space to others.** With two signed-in accounts: on the first, switch on "Show my exact parking space to
    other users" in Account, park, and confirm the space.
    Expected: within about two minutes the point is red on the second phone, and no name or time is shown.
15. **Leave again.** Drive away with the first phone.
    Expected: the point is white again on the second phone within about two minutes after "You drove away".
16. **Withdraw.** Repeat check 14, then switch the option off.
    Expected: the point is white on the second phone within about a minute.
17. **Underground car park.** Drive into a public underground car park, park and walk out.
    Expected: "Parked, probably in a car park" (with its name when no other is near), followed by "If you are on the
    street: ...". The car icon is near the entrance.
18. **Correct the app.** On the Car tab tap "The car is on the street", then "The car is in a car park".
    Expected: the first shows the rules of the street again, the second hides them and the button for the exact space.
19. **Street next to a car park.** Park on the street within 100 m of a public car park and walk into a building.
    Expected: a normal parking alert that does not mention a car park.
20. **Leave the car park.** Drive out after check 17.
    Expected: "You drove away", as in check 9.

21. **Alert before paid hours.** Outside the paid hours, park or save the car in a paid street that your card does not
    cover, with notifications allowed.
    Expected: the Car tab says when the paid hours start and when you are warned, and the "Paid hours start soon" notification
    comes 30 minutes before the start.
22. **Timer beside the alert.** After check 21, start and stop a parking timer.
    Expected: the alert of check 21 still comes, and the timer reminders do not remove it.
23. **Restart.** With an alert planned, restart the phone, wait for the connection and open the app.
    Expected: the line on the Car tab is back and the alert still comes.
24. **Clear the car.** With an alert planned, tap "I left, clear my car".
    Expected: no alert comes, also not the next day.
25. **Card saved.** The expiry reminders come at 10:00, so checks 25 to 29 start before 10:00; put the real dates of your
    card back afterwards. Save a card whose last valid day is today, with notifications not yet allowed.
    Expected: the app asks for the permission; at 10:00 "Your resident card expires today" comes, with the date in the
    text and no card number, plate or sector.
26. **A week ahead.** Before 10:00, save a card whose last valid day is 7 days ahead.
    Expected: at 10:00 "Your resident card expires soon".
27. **Renewed card.** Save a card that expires today, then save it again with a last valid day next year.
    Expected: no reminder comes at 10:00.
28. **Restart and language.** Save a card that expires today, restart the phone and switch the app to French.
    Keep the phone connected: without a connection the reminder returns when you open the app.
    Expected: the reminder still comes at 10:00, in French.
29. **Sign out.** Save a card that expires today and sign out before 10:00.
    Expected: no reminder comes.

30. **Low-emission zone.** In Account, Vehicle, choose diesel and Euro 5, then Euro 6, then electric.
    Expected: not allowed, then allowed until 31 December 2027, then allowed; each time the day of the rules shows below.
31. **Zone link.** Tap "Check on lez.brussels" with the app in French.
    Expected: the French page of lez.brussels opens in the browser.
32. **Vehicle row.** Save a petrol Euro 5 car and go back to Account.
    Expected: the vehicle row says "LEZ: allowed until 31 December 2029".

33. **Place the widget.** Long-press the home screen, add "Parked car" from Parking Tracker, then resize it.
    Expected: it shows "No parked car", or your car with the street without house number; light and dark themes and a
    large font size stay readable, and TalkBack reads it as one sentence.
34. **Park and clear.** Save the car with the app, look at the home screen, then clear the car.
    Expected: the widget shows the street and the status, then "No parked car".
35. **Timer and paid hours.** Start a timer, then stop it outside the paid hours, with the car
    on a paid street.
    Expected: "Timer until ..." with a clock time, then "Paid hours start ..." with the weekday when it is not today.
36. **Tap.** With the app closed, tap the widget; then go to another tab, press home and tap it again.
    Expected: the app opens on the Car tab both times.
37. **Sign out.** Sign out, then sign in again.
    Expected: "Sign in to see your car" at once, then your car again.
38. **Restart and language.** Restart the phone, then switch the app to Dutch.
    Expected: the widget is filled again and then shows Dutch.
39. **No connection.** Switch on flight mode, restart the phone and wait for the widget to update.
    Expected: "Open the app to check", never "free".
40. **Share and join (ADR-0058).** Checks 40 to 50 need two phones (A and B), two accounts, the same new release on
    both and `CarSharing:Enabled` on ([runbook](runbook.md#switch-the-shared-car-on)). A is the phone of the person who
    shares. Save a parking card on A, and turn on parking alerts on both. After a change on one phone, wait 30 seconds
    and open the Car tab on the other.
    Save a car on B. On A, in Account, under "Shared car", tap "Share my car". On B, tap "Enter a code", type the code,
    and confirm.
    Expected: B asks "Clear my car and continue", then both show who can do what. The Car tab of both has the chip
    "Shared car", and B shows A's car.
41. **Used code.** On B, stop sharing, then enter the same code again.
    Expected: "That code does not work". Share again with a new code for the next checks.
42. **Move.** Park the car elsewhere with B and walk away.
    Expected: B saves the place and notifies you. A shows the new place and its own verdict for it.
43. **I left.** On A, tap "I left, clear my car".
    Expected: B shows no car. Save a car on B, and A shows it.
44. **Timer.** Set a timer on B, then change it on A.
    Expected: each phone shows the other's timer at its next refresh. A timer stopped on one phone can still ring on the
    other.
45. **Answer against the owner's phone.** Park in a place where A's card makes parking free, and in a paid place.
    Expected: A says "Free for you here" where B says "Free here". Both agree on free or pay, and B shows no card
    number, plate or reason.
46. **Driving another vehicle.** With B, ride a bus or another car that starts away from the shared car, and get out.
    Expected: the shared car keeps its place. At most "Did you park the shared car?", never a save by itself.
47. **No connection.** On B, switch on flight mode and open the Car tab.
    Expected: "Could not check the shared car. Follow the signs." or "can't verify", never free.
48. **Stop by the second person.** Tap "Stop sharing" on B and confirm.
    Expected: B no longer shows A's car. A keeps it and shows no chip.
49. **Stop by the owner.** Share again, then tap "Stop sharing" on A.
    Expected: B no longer shows the car after its next refresh.
50. **Language.** While the car is shared, switch B to Dutch, then to French.
    Expected: the chip, the Account section, the answer and new notifications are in that language.

## If a check fails

Note the check number, the time, roughly where you were and whether you were walking, sitting or driving, and take a
screenshot of the notifications. That is enough to replay the case in a test of the decision logic.

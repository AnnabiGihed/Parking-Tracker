# Approved privacy notice text: widget and shared car

**Approved, not published yet.** The controller approved this text on 2026-12-29.

This page holds the text that was added to the [privacy notice](../../deploy/site/privacy-notice.html) for the home screen
widget and the shared car ([ADR-0058](../adr/0058-share-one-parked-car-between-two-accounts-through-a-link.md)).

- Date: 2026-12-29
- Controller: Gihed Annabi
- Status: approved by the controller and added to `deploy/site/privacy-notice.html`; not published, not reviewed by a
  lawyer

The shared car stays switched off until its part is published. The runbook describes how to switch it on.

## Text for the widget

Added to "What stays on your phone":

> If you add the Parking Tracker widget to your home screen, it shows the street of your parked car without the house
> number, whether you may park there and until when. Anyone who can see your home screen can read it. Android keeps the
> text shown by the widget until it changes. Remove the widget to stop this.

## Text for the shared car

This section comes after "Showing your exact parking space":

> **Sharing your car with one other person (only if you both set it up)**
>
> You can share your parked car with one other person who uses the app. You show them a code in the app, and they enter
> it on their phone.
>
> - **What the other person sees.** Where the car is parked and how accurate that position is, whether it is in a car
>   park, when it was parked, the address, the parking timer, whether the car may stay there and the parking hours. They
>   do not see your parking card, plate, vehicle, name or account.
> - **What the other person can do.** They can save a new place for the car, change the timer and say that the car
>   left. You then see where they parked, just as they see where you parked.
> - **What they can work out.** The answer uses the parking card of the person who shares the car. From the answers,
>   the other person can work out where that card is valid, and whether there is a valid card at all. If you both
>   drive the car, each of you can see where the other has been with it.
> - **What our server stores.** While a code is open, a hash of the code and its end time with the account of the person
>   who shares. Once the other person joins, a link between your two scrambled account identifiers and the day they
>   joined. The code works once and expires after 15 minutes; expired codes are deleted daily.
> - **Where the car is kept.** The parked car stays with the account of the person who shared it, also when the other
>   person saved it. It stays there when you stop sharing, or when the other person deletes their account.
> - **Why we may do this.** To provide the service you both asked for (performance of the contract).
> - **Exact parking space.** While you share the car, its exact space is not shown to other users, even if you switched
>   that on.
> - **Stopping.** Either of you can stop at any time in Account while sharing is available. The second person then no
>   longer sees the car. Signing out does not stop sharing. If we switch sharing off, neither of you sees the other's
>   car any more. We then keep the link, and sharing continues when we switch it on again; to have the link removed
>   before that, contact us or delete your account.
> - **How long.** The link stays until one of you stops sharing, or an account is deleted by you or after 24 months without
>   any use. Server backups may keep the link for up to 6 months.

These parts change too:

| Part of the notice | Change |
| --- | --- |
| Last updated | The day of publication |
| What our server stores | Add "If you share your car: the link to the other account and the day it was made, or the hash of an open code" |
| Your choices and rights | Add "Stop sharing your car in Account" |

## Decisions for the controller

1. Approved on 2026-12-29: the legal basis is the performance of the service that both people asked for.
1. Approved on 2026-12-29: a person who shares may see where the other person parks, and both are told so before they
   start.
1. Open: the notice says that the phone stores "the timer reminders you set". It does not name the reminders before
   the paid hours start or before the parking card expires, which also stay on the phone.
   Decide whether to add them. The app plans no reminder for the low-emission zone.

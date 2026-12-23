# Occupied parking spaces: data protection impact assessment

This page is the Data Protection Impact Assessment (DPIA) under Article 35 of the General Data Protection Regulation
(GDPR) for showing occupied parking spaces
([ADR-0054](../adr/0054-show-the-exact-space-of-a-consenting-drivers-car-to-signed-in-users.md)).

- Date: 2026-12-23
- Controller: Gihed Annabi
- Status: drafted for the controller's decision; not reviewed by a lawyer or a data protection officer

## Why an assessment is needed

The [screening of spot availability](availability-dpia-screening.md) asks for a new screening when a position is shared.
This processing meets two criteria of guideline WP248 rev.01, which is the usual threshold for a full assessment:

- **Highly personal data**: the space of a car tells where a person is, and its end tells when that person left.
- **Systematic monitoring**: the app follows the stops and departures of a consenting driver, and other people can watch
  the result.

## The processing

| Question | Answer |
| --- | --- |
| Purpose | Show drivers which marked parking spaces are taken |
| Who is concerned | Signed-in drivers who switch it on, and people who use the same car |
| Who sees the result | Every signed-in user of the app |
| Data shown | The position of the space, and nothing else |
| Data not shown | Account, name, plate, vehicle, time of parking, end time, number of cars |
| Stored for the points | A random number, the position of the space and an end time, without an account |
| Stored with the account | The consent, its day and the notice version; the random number inside the encrypted parked car |
| Lawful basis | Consent, GDPR Article 6(1)(a) |
| Retention | Until the car leaves; at the latest 72 hours after the last save, rounded up to the hour, plus at most one hour for the clean-up |
| Backups | Up to 6 months |
| Processor | OVHcloud, in the European Union |

## Necessity and proportionality

| Question | Assessment |
| --- | --- |
| Is the exact space needed? | Yes for this purpose: a street or an area does not tell which space is taken |
| Is there a milder way? | The anonymous counts of ADR-0045 remain available. They do not serve this purpose, because they never show a space |
| Is the consent free? | Yes: the app works the same without it, and the anonymous sharing is a separate choice |
| Is the consent informed? | A sheet in three languages says what others see, the risk, the duration and how to stop, each time the switch is turned on |
| Can it be withdrawn as readily as given? | Yes: one switch in Account, and the point disappears at once. It needs a connection, like switching it on |
| Is less data possible? | The time of parking, the end time and the number of cars are left out of the answer |

## Risks and measures

| Risk | Measure | What remains | Level |
| --- | --- | --- | --- |
| Someone who knows where a driver parks sees that the car left, so that the home may be empty | Separate consent, off by default, with this risk written in the sheet; withdrawal at any time | The measure informs but does not prevent it | Medium |
| A user follows a driver by reading the points again and again | Sign-in required; no identifier in the answer; a limit on the size of the box and on the number of requests | Patient reading of one street stays possible, above all with few users | Medium |
| A database copy shows who parks where | No account in the table; the link is inside an encrypted document | Someone with the database and the key can make the link. So can someone with direct access to the running database or its files, without the key, because both rows carry the same transaction number; backups do not hold it. Only the administrator has that access | Low |
| The point stays after the car left | Alerts required; 72-hour end; ends with sign-out, withdrawal and erasure | Without a connection, a departure or a sign-out does not reach the server: up to 72 hours of a wrong point, which gives no true information about the driver | Low |
| Another person drives the same car | The sheet speaks of the car, not of the person | Other drivers of the car are not asked; the consenting driver must tell them | Low to medium |
| Someone shows a false space | The server accepts only published spaces, one per account, at most 10 new ones an hour | Several accounts could still mark several spaces | Low |
| Old positions in backups | No account next to the position; backups expire after 6 months | As for a database copy | Low |

## Rights of the drivers

- **Access and correction**: the driver sees the own parked car in the app and can choose another space.
- **Erasure**: clearing the car, switching the consent off, signing out or deleting the account removes the point, as
  soon as the server hears of it.
- **Withdrawal**: does not affect what others saw before. The privacy notice says so.

The drivers were not consulted beforehand: the app has no user group to ask. Remarks go to the address in the privacy
notice.

## Outcome

Proposed outcome: the processing may start with the measures above. The remaining risk is medium and is accepted by an
informed driver for the own car. If the controller judges the remaining risk to be high, GDPR Article 36 requires a
consultation of the Belgian Data Protection Authority before the start.

The controller accepts this assessment by merging this page. Merging also switches the feature on, so the
[privacy notice](../../deploy/site/privacy-notice.html) must be live before the merge; the
[runbook](runbook.md#occupied-parking-spaces) gives the steps.

## When to assess again

Assess again before any of these changes:

- the points become visible without signing in, or the answer gains a time, a vehicle or an account;
- a space is kept longer than 72 hours, or a history of spaces is kept;
- the feature is switched on by default, or without a confirmed space;
- more than 1,000 sharing accounts, or use outside the Brussels region;
- a report of someone being followed with the help of the points.

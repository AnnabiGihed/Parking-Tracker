# Spot availability: data protection impact screening

This page records whether the sharing of spot availability
([ADR-0045](../adr/0045-share-spot-availability-as-thresholded-counts-per-street-segment.md)) needs a full Data
Protection Impact Assessment (DPIA) under Article 35 of the General Data Protection Regulation (GDPR).

- Date: 2026-12-19
- Controller: Gihed Annabi
- Status: drafted for the controller's decision; not reviewed by a lawyer or a data protection officer
- Proposed outcome: no full DPIA now; screen again when one of the [triggers](#when-to-screen-again) occurs

## The processing

| Question | Answer |
| --- | --- |
| Purpose | Show drivers where a parking spot was freed recently |
| Who | Signed-in drivers who switch sharing on; off by default |
| Data sent | A street segment key and `Parked` or `Left`, after a random wait of 30 to 180 seconds |
| Data not sent | Position, plate, vehicle, time, session or device id |
| Seen at receipt | The account of the request, to check consent, limits and double counting |
| Stored | Counters per segment and 10 minutes, without an account; daily totals for the whole region |
| Shown to others | "A spot was freed here recently", never a count, only from three distinct drivers in 30 minutes |
| Lawful basis | Consent, GDPR Article 6(1)(a) |
| Retention | Counters 24 hours plus at most one hour; region totals 30 days; link to the account 30 minutes, in memory |
| Backups | Up to 6 months |
| Processor | OVHcloud, in the European Union |

## Screening against the criteria

The European data protection authorities list nine criteria in guideline WP248 rev.01. As a rule of thumb, a processing
that meets two of them needs a DPIA.

| Criterion | Met? | Why |
| --- | --- | --- |
| Evaluation or scoring of people | No | Streets are evaluated, not drivers |
| Automated decision with a legal or similar effect | No | The hint never changes the answer of a spot check |
| Systematic monitoring | Partly | Detection follows the stops of a consenting driver; only the segment and the kind leave the phone |
| Sensitive or highly personal data | Yes | A departure from a street can tell when a person leaves home; location counts as highly personal |
| Large scale | No | A small number of drivers in one region |
| Matching or combining datasets | No | The event is not joined to the parking session or to another dataset |
| Vulnerable people | No | The app is not aimed at them |
| Innovative use of technology | No | Counting with a minimum group size is established practice |
| Prevents people from using a right or a service | No | The app works the same without sharing |

One criterion is met and one partly. This is close to the threshold, so the measures below are part of the outcome.

## Risks and measures

| Risk | Measure | What remains |
| --- | --- | --- |
| Other drivers learn when one person left | Three distinct drivers, publication every 10 minutes, nothing shown below 50 sharing accounts | Low |
| The server builds a history of a person | No table holds an account next to a segment; the link lives 30 minutes in memory | An operator with full access could compare the time of a request with the saved parked car |
| A database copy exposes movements | Counters without account, deleted after 24 hours | Low counts in a backup could still point to a person who knows the street |
| Someone shares without knowing | Off by default, a sheet in three languages, the server refuses an event without consent | Low |
| Someone fakes availability | One voice per account and segment, a 7-day wait for new accounts, 20 events per hour | A group of old accounts could still do it |

## Outcome

The controller accepts or rejects the proposed outcome by merging this page. Before `Availability:Enabled` is set, the
[privacy notice](../../deploy/site/privacy-notice.html) with the section on sharing must be live; the
[runbook](runbook.md#spot-availability) gives the steps.

The points of occupied spaces have an assessment of their own:
[Occupied parking spaces](occupied-spaces-dpia.md).

## When to screen again

Screen again before any of these changes:

- a lower minimum number of drivers, or a lower activation count;
- counters kept longer than 24 hours, or a long-term profile per street;
- a position, time, vehicle or account added to what is sent or stored;
- sharing switched on by default;
- more than 1,000 sharing accounts, or use outside the Brussels region.

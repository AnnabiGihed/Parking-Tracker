# ADR-0048: Pick the car model from the RDW register

- Status: Accepted
- Date: 2026-12-22
- Deciders: Gihed Annabi
- Supersedes in part: ADR-0042 (the EEA source and the variant model)

## Context

ADR-0042 chose the EEA monitoring data (Regulation (EU) 2019/631) and Open EV Data as the sources of a catalogue of
every make, model and variant, with the fuel, battery and plugs of a variant filled in once the user picks one.
Neither part was built. The EEA Discodata service has answered `503` since 2026-12-06, and the owner chose not to wait
for it. ADR-0042 stays Accepted for what this record does not replace: the vehicle kept with the account, the fuel
types and the Euro class hint.

The Vehicle screen picks the make from the reference data (ADR-0043), but the model is a free text field, and the
owner wants the model chosen from a list, for every kind of car.

Forces:

- The owner wants a source that is reliable and covers every type of car, with a list that stays up to date.
- The Dutch vehicle register of the RDW (Rijksdienst voor het Wegverkeer) is open data on `opendata.rdw.nl`
  (dataset `m9d7-ebf2`, Public Domain). It answers one aggregate query for all passenger cars in about 25 seconds
  (4,657 make and model groups with at least 50 cars on 2026-12-22), and it needs no key; an optional application
  token only raises its rate limit.
- The register is the Dutch fleet. A model that is sold only in Belgium, or only a few times in the Netherlands, is not
  in it or has fewer than 50 cars.
- The second RDW dataset with fuel, battery and power (`8ys7-d773`) is keyed by licence plate, so it cannot be joined
  to a make and model group without reading millions of rows.
- The make codes of ADR-0031 are stored with the accounts and are never renamed or removed.
- ADR-0011 already gives versioned snapshots, a publication guard, run history and cleanup, and ADR-0043 gives a
  reference data table and a route for the makes.

## Decision

1. **Models from the RDW register.** We add a monthly job `refresh:vehicle-models` to the `region` area. It sends one
   aggregate query to the RDW (passenger cars grouped by make and commercial name, at least 50 cars per group, ordered,
   limit 50,000), keeps the models of the curated makes, and publishes them as the source `VehicleModels` (number 15)
   in the table `reference_vehicle_models`. The first run is queued at start-up when no models are published. The
   usual guard, content hash, cleanup and dead-man ping apply, and the models stay fresh for 62 days.
1. **Curated makes stay the key.** The makes stay the curated list of `vehicle-makes.json`, which we extend with the
   makes that the register lists in volume (77 makes) and whose spellings we add as aliases. The job never publishes
   the vehicle makes. A row of a make that is not curated is dropped and its largest makes are logged, so a person
   decides whether to add one. A published make code is never removed or renamed.
1. **Normalisation.** The job removes the make from the front of a model name, merges the spellings of one model (case,
   punctuation, spacing) by a text key, sums the registrations, keeps the earliest and latest year, and shows the
   spelling that most cars carry. The registrations only order the list.
1. **Route.** `GET /api/v1/vehicle-catalogue/makes/{makeCode}/models` answers the models of a make, the most
   registered first, each with its first and last year, and the moment of the last check. It needs a sign-in, shares
   the `data` rate limit, answers `private, max-age=3600` with a strong entity tag (the snapshot and the make code),
   and `304` for a matching tag. A well-formed code without models, such as `other`, and models never published are
   `200` with an empty list. A code that is not lower-case letters, digits and single hyphens is `400`.
1. **Phone.** After the make is chosen, the model field is an auto-complete that suggests the models of the make, the
   ones on the road in the model year first, and keeps free text. The model is still saved as text and `/me/vehicle`
   does not change. The suggestions come from memory for an hour; an unreachable API leaves the field as it is, with
   no error. The form credits "Team Open Data RDW" under the field.
1. **Fuel, battery and plugs are not filled in.** We keep `CatalogueVariantId` and the Open EV Data parser, which
   nothing calls, for the later step that picks a variant. We start that step when a source with the fuel and battery
   of a model can be read (for example when the EEA service answers again, or when the second RDW dataset can be
   joined), and then write a new ADR.

## Consequences

### Positive

- The model list comes from a maintained public register that covers every type of car sold in the Netherlands,
  without waiting for the EEA service.
- One small request a month replaces the large yearly CSV files, so the jobs host (288 MB of memory) has no memory
  problem.
- The phone keeps working without the list: the field stays free text.
- The existing machinery (snapshots, guard, freshness, dead-man ping, reference data table and grants) is reused.

### Negative

- The list is the Dutch fleet. A model sold only in Belgium, and a rare model with fewer than 50 cars, is not
  suggested, and the user types it.
- The register writes some models in more than one way. The merge by text key catches case, punctuation and the make
  in front, but not every variant: for example `DS 3` becomes `3` while `DS3` stays a separate model.
- Fuel, battery, plugs and the variant are not filled in yet, so ADR-0042 is only half replaced.
  `CatalogueVariantId` and the unwired Open EV Data parser stay in the code until that step.
- A make that the register lists but the curated list does not have gets no suggestions until a person adds it with a
  new code, and its models come with the next monthly run, not when the makes are published again.
- The monthly job and the table add a source to the freshness checks, the admin page and the grants.
- The job depends on the RDW service, whose address, field names and 50,000-row limit we do not control. A change makes
  the job fail with a bad response and leaves the published models in place.

## Alternatives considered

- **Wait for the EEA service** - rejected. The outage has lasted since 2026-12-06 with no date for the repair, and the
  EEA files have no battery or plugs anyway.
- **Open EV Data only** - rejected. It lists about 1,300 electric vehicles, so it covers no petrol or diesel car, and
  its repository is archived.
- **A curated model list in the repository** - rejected. It is a data file to maintain by hand for every make and
  model, and the owner rules (R13) allow data files only to seed the reference tables.
- **Makes from the RDW too** - rejected. A make code made from the register would be a slug of its spelling, and a
  later curated alias could rename or merge it, which breaks the codes stored with the accounts.

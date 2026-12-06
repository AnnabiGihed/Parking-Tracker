# ADR-0042: Keep the vehicle with the account and pick it from a server catalogue of EEA and Open EV Data

- Status: Proposed
- Date: 2026-12-06
- Deciders: Gihed Annabi
- Supersedes: ADR-0031, on acceptance
- Supersedes in part: ADR-0032 (the vehicle section of the profile document), on acceptance

## Context

ADR-0031 kept one vehicle on the phone with a hand-maintained list of 39 makes and a free-text model. ADR-0032 then
synchronised it as a section of the encrypted profile document. The owner now wants:

- a catalogue of every car make and model with energy type, battery, charging type and similar specifications, kept
  on the server and refreshed by a job from free open data;
- the user's vehicle stored only with the account on the server, with no copy on the phone, so seeing or changing it
  needs the network;
- the Vehicle screen picking the make, then the model and variant, from the API.

Forces:

- No single free source has both what is on sale and how it charges. The EEA monitoring data of Regulation (EU)
  2019/631 lists every new car registered in the EU since 2010 (make, commercial name, fuel, power, electric range,
  consumption) under CC BY 4.0, but has no battery, plugs or Euro class. Open EV Data has usable battery, AC and DC
  plugs and power for about 1,300 electric vehicles under MIT with an attribution requirement, but has been archived
  since April 2025.
- The jobs host has 288 MB of memory and a memory-backed `/tmp`; the yearly EEA CSV files are far larger.
- The phone writes the profile document whole from its local data; a section it does not hold would be cleared.
- ADR-0011 already gives versioned snapshots, a publication guard, run history, approval and cleanup.

## Decision

1. **Catalogue as published data.** We add a monthly job `refresh:vehicle-catalogue` to the `region` area, with three
   sources: `VehicleRegistrations` (aggregated rows from the EEA Discodata endpoint, EU-wide, years 2010 to the latest
   table), `EvSpecifications` (the Open EV Data file pinned to commit `32d7dc59`) and `VehicleCatalogue` (variants
   derived from both by a pure domain service). We publish the derived source only when both inputs are published or
   unchanged. The usual guard, content hash, approval and cleanup apply. We serve a stale catalogue with its `asOf`.
   The job gets a dead-man ping secret, like the other jobs.
2. **Normalisation.** We build make and model keys as upper-case ASCII text with punctuation folded. A curated
   `vehicle-makes.json` maps aliases to stable make codes, seeded with the codes of ADR-0031, which we never rename.
   We give other makes and models with at least 10 registrations (EU-wide, all years) a deterministic slug code and
   drop rarer ones. A variant is a group of make, model, fuel, fuel mode, engine size, power and electric range, with
   the id `v1-` plus a hash of that key. We enrich electric and plug-in variants from Open EV Data by make, model key,
   year and range; without a match we estimate the battery from consumption and range and mark it as estimated. We
   accept Open EV Data as it is, frozen at April 2025, and leave a newer source for later.
3. **Fuel and Euro class.** We add `Hydrogen` and `FlexFuel` to `FuelType`, appended so that no number changes. We
   derive the Euro class as a hint from the first registration year, and the user always confirms it, because the
   low-emission zone depends on the class on the registration certificate.
4. **API.** We expose signed-in routes under `/api/v1/vehicle-catalogue` (about and attribution, makes, models of a
   make, variants of a model, one variant) with `ETag`, `304` and `private, max-age=3600`, on the `data` rate limit.
5. **The vehicle with the account only.** We store the vehicle as its own resource `/api/v1/me/vehicle` (`GET`, `PUT`
   with `If-Match` or `If-None-Match: *`, `DELETE` with `If-Match`) on the `profile` rate limit, in `account_vehicles`,
   encrypted with the profile key and an associated-data purpose of its own, and deleted with the account. It keeps the
   catalogue variant id, the values the user confirmed, and the AC and DC maximum charging power. The first access
   migrates the vehicle section of the profile document, and from then on `PUT /me/profile` keeps the stored vehicle
   section and ignores the client's.
6. **Phone.** We keep no vehicle on the phone's disk. The phone moves an existing local vehicle to the server once, and
   a later release drops the `vehicles` table. The Vehicle screen needs the network and says so when offline. A later
   feature may keep the vehicle in memory for the app session, never on disk. We raise `minimumAppVersion` only after
   the release is published.
7. **Attribution.** We credit the EEA (CC BY 4.0, data aggregated and normalised) and Open EV Data (MIT with
   attribution) in a footnote on the vehicle screen, the privacy notice, the README, `THIRD-PARTY-NOTICES.md` and the
   about route.

## Not verified yet

The EEA online services were down on 2026-12-06: the SDI catalogue answered 503, Discodata answered a "Temporary
disruption" page and the datahub timed out. These points are therefore not verified:

- the column codes of the dataset, including the fuel mode value for plug-in hybrids and the absence of a Euro class
  column;
- the Discodata paging parameters and limits, and whether `INFORMATION_SCHEMA` can list the yearly tables;
- the licence named by the dataset's own catalogue record, and the exact attribution wording;
- the row counts per year and the size of the catalogue.

They are checked, and the findings recorded here, before the code pull request (number 2 of the delivery in
[architecture-v2.md](../architecture-v2.md#510-vehicle-catalogue-and-the-account-vehicle)). If they differ from the
design, this ADR changes before any parser is written.

## Consequences

### Positive

- Every make and model registered in the EU since 2010 can be picked; no app release is needed for a new brand.
- Battery, plugs and charging power come from data rather than typing, ready for charging suggestions.
- Places and card sync are untouched; the vehicle needs no merge.
- The import reuses the tested snapshot pipeline, its admin screens and its health checks.

### Negative

- The Vehicle screen and any future feature that reads the vehicle need the network.
- Commercial names are noisy; some models appear twice or under odd names until the alias file is extended.
- EV specifications are frozen at April 2025; newer EVs get an estimated battery and no plugs until another source is
  chosen.
- Discodata is a single upstream for the registrations; a long EEA outage leaves the catalogue as it was.
- Old app versions lose vehicle edits until the minimum app version is raised.
- Two more tables of snapshot rows and one table of encrypted rows to grant, back up and clean.
- A new Compose secret for the dead-man ping needs the compose check allow-list and provisioning.

## Alternatives considered

- **Keep the vehicle in the profile document.** Rejected: the phone would have to keep the section on disk to write
  the document whole.
- **A separate catalogue aggregate.** Rejected: it duplicates the snapshot, guard and cleanup machinery.
- **Download the yearly EEA CSV files.** Rejected for now: the archives do not fit the jobs host's memory; a disk
  volume would be an infrastructure change.
- **Belgian registrations only.** Rejected by the owner: the list would miss imported cars.
- **A commercial vehicle database or a plate lookup.** Rejected: not free, and a plate lookup sends personal data to
  a third party (ADR-0031).
- **Ship the catalogue in the app.** Rejected: contradicts the owner's decision and needs an app release per refresh.

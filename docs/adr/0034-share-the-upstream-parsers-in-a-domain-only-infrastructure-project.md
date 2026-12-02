# ADR-0034: Share the upstream parsers in a domain-only infrastructure project

- Status: Proposed
- Date: 2026-12-01
- Deciders: Gihed Annabi

## Context

Stage S6 adds a jobs host that reads the same upstream services as the phone: zones, reserved spaces, mailles, address
points, parking rules, roadworks, car parks and chargers. It stores what it reads, and the API serves it. API-mode parity
(ADR-0025) holds only if the server reads every source exactly as the phone does.

Today all of this lives in `ParkingTracker.Infrastructure` and is `internal`:

- the parsers;
- the JSON helpers (`GeoJson`, `JsonValues`, `FeatureFilter`);
- the failure codes (`SourceFailures`);
- the WFS request builders (`SourceRequests`);
- `SourceHttp`.

That project references the phone's `ParkingTracker.Application`, and it also holds phone-only adapters: the session
and profile clients, Nominatim and the legacy storage readers. ADR-0021 keeps the phone and server Application projects
apart, so a server host must not reference it.

Three more forces shape the choice:

- **Time filtering.** `ParkingRuleParser.Parse` and the two `WorkItemParser` methods drop what is not in force at
  `now`. The server stores a dataset once and answers requests at other moments, so it needs the full validity periods.
- **Paging.** The phone asks for one bounding box with a `count` limit. A municipality-wide refresh needs WFS 2.0
  paging (`startIndex` with a stable `sortBy`) and tiles.
- **Naming.** The infrastructure enum `SourceKind` (ParkingBrussels, Urbis, Mobility, …) names the upstream service. It
  collides with the domain `SourceKind` of architecture-v2 §5.1, which names a dataset kind (Zones, Spaces, …).

Options:

1. Make the internals of `ParkingTracker.Infrastructure` public and let the server reference that project.
2. Add `InternalsVisibleTo` for the server projects.
3. Move the parsing code into a new project that references only the Domain.

## Decision

We move the upstream parsing code into a new project, `src/Infrastructure/ParkingTracker.Infrastructure.Upstream`. It
references only `ParkingTracker.Domain` and `Pivot.Framework.Domain`.

1. **What moves, made public:** the nine parsers, `GeoJson`, `JsonValues`, `FeatureFilter`, `SourceFailures`,
   `SourceCall`, `SourceResponse`, `SourceTimeouts`, the WFS and rules request builders, and `SourceHttp.GetAsync`.
2. **What stays phone-side** in `ParkingTracker.Infrastructure`, because it depends on phone Application types:
   - the clients, which keep implementing the phone ports and call the shared parsers;
   - Nominatim and its request;
   - `SourceHttp.HeadAsync` for the City documents;
   - the session and profile clients;
   - the legacy readers.
3. **Rename:** the infrastructure enum `SourceKind` becomes `UpstreamService`. Its members keep their names, so failure
   codes such as `ParkingBrussels.Timeout` stay identical.
4. **Time filtering:** each parser that filters by time splits into `ParseCandidates(json)`, which keeps every candidate
   with its validity, and `InForce(candidates, now)`, which applies today's rule.
   - The phone calls both, so its answers do not change.
   - The server stores the candidates and applies the same `InForce` at request time.
   - Roadworks sites are compared by the local date of `now`, so the server passes `now` with the Brussels offset
     (`BrusselsTime`), never a UTC value: around midnight a UTC date picks a different day than the phone.
5. **Paging:** paged WFS builders (`startIndex`, `sortBy`, tiles) are added to the shared project. The phone does not
   use them.
6. **Commits:** the move with the rename, the split and the paging are separate commits. The parity suite, the domain tests
   and the emulator test stay green at each one.
   - This is the one exception to §5.2's rule that no type the parity tests touch is renamed. The types keep their
     shape; only their namespace and assembly change.

## Consequences

**Positive**

- The server parses with the very code the phone runs, which is what API-mode parity measures.
- The jobs host and the API stay free of phone Application, Nominatim and the legacy readers (ADR-0021).
- The two `SourceKind` names no longer collide.
- Storing validity periods lets `/parking-rules?at=` and `/works?at=` answer for any moment.

**Negative**

- The APK gains one more assembly.
- About twenty types become public, and their signatures are now a contract between the phone and the server.
- The split of the time filter touches the parity-tested parsers. Characterisation tests per parser and the parity
  suite at every commit carry that risk.
- The parser tests move to a new test project, which adds one project to CI.

## Alternatives considered

- **Make the internals public and reference `ParkingTracker.Infrastructure` from the server.** Rejected: the server
  would depend on phone Application, Nominatim, the session and profile clients and the legacy readers, against
  ADR-0021.
- **`InternalsVisibleTo` for the server projects.** Rejected: it hides a real dependency and gives the server access to
  every phone internal, not only the parsers.
- **Copy the parsers into the server.** Rejected: two copies drift, and parity would no longer prove that the server
  reads the sources as the phone does.

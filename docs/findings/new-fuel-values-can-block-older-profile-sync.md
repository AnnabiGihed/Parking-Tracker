# New fuel values can block profile sync on older phones

- **Original priority** P1
- **Status** Mitigated in `ed70ab5`. Compatibility still matters before exposing the new fuel options.

## Finding

The profile document stores fuel types by name. An older phone rejects unfamiliar values such as
`Hydrogen` and `FlexFuel`. In the version reviewed before the catalogue merge, a vehicle mapping failure
aborted the entire local profile update, so the phone also missed unrelated changes to saved places or the
resident card.

## Current behavior

The catalogue merge added the enum values while keeping them out of the phone's fuel picker. It also updated
profile sync to skip an unreadable vehicle section and continue applying saved places and the resident card.
Phones running the older code retain the original behavior.

## Release criteria

Before a release writes either new fuel name to a shared profile, verify that supported older phones can
still apply other profile sections and that their writes preserve the newer vehicle value. Otherwise, keep
the values out of the shared profile until the affected app versions are outside the supported range.

[Fuel picker][picker] · [Profile mapping][mapping] · [Local profile store][store]

[picker]: ../../src/Containers/UI/Core/ParkingTracker.ViewModels/Features/Vehicles/VehicleOptions.cs
[mapping]: ../../src/Core/ParkingTracker.Application/Features/ProfileSync/Services/ProfileMapping.cs
[store]: ../../src/Infrastructure/ParkingTracker.Persistence.Device/Features/ProfileSync/ProfileLocalStore.cs

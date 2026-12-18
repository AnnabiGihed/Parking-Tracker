namespace ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One entry of the curated vehicle makes, which the server publishes as reference data (ADR-0042, ADR-0043): the stable
///              code, the display name and the spellings (aliases) that the sources use for the make. Brand names are the same in
///              every language, so the name is not translated.
/// </summary>
/// <param name="Code">The stable code, for example <c>mercedes-benz</c>; never renamed or removed once released (ADR-0031).</param>
/// <param name="Name">The display name, for example <c>Mercedes-Benz</c>; the phone shows it as published.</param>
/// <param name="Aliases">The other spellings of the make; the code and the name count as spellings too. They stay on the server: the phone's entries have none.</param>
public sealed record VehicleMakeEntry(string Code, string Name, IReadOnlyList<string> Aliases);

namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One curated vehicle make of the reference data (ADR-0042). The spellings that the catalogue sources use for the make
///              (its aliases) stay on the server: the phone only lists the make and stores its code.
/// </summary>
/// <param name="Code">The stable code, in lower case with dashes, for example <c>mercedes-benz</c>; never renamed once released. The code <c>other</c> is not listed: the phone adds it itself.</param>
/// <param name="Name">The brand name, for example <c>Mercedes-Benz</c>; the same in every language.</param>
public sealed record ReferenceVehicleMakeResponse(string Code, string Name);

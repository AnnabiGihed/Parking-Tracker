namespace ParkingTracker.Contracts.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One car model of a make in the RDW register (ADR-0048), as the phone lists it. The registrations decide the order of the
///              list and stay on the server.
/// </summary>
/// <param name="Name">The model as the register writes it, with the make removed from the front, for example <c>MODEL Y</c>.</param>
/// <param name="FirstYear">The year of the first registration in the Netherlands, or <see langword="null"/> when the register has no date.</param>
/// <param name="LastYear">The year of the last registration in the Netherlands, or <see langword="null"/> when the register has no date.</param>
public sealed record VehicleModelResponse(string Name, int? FirstYear, int? LastYear);

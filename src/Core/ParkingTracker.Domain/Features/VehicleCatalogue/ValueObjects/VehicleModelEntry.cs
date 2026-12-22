namespace ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One car model of a curated make as the vehicle catalogue publishes it (ADR-0048): the display name the user picks, the
///              first and last year cars of the model were registered, and how many were registered, which orders the models of a
///              make on the phone. The years and the count come from the RDW register of the Netherlands and are a hint, not a fact
///              about Belgium.
/// </summary>
/// <param name="MakeCode">The stable code of the curated make, for example <c>volkswagen</c>.</param>
/// <param name="Name">The display name of the model, without the make, for example <c>GOLF</c>.</param>
/// <param name="FirstYear">The year of the first registration, or <see langword="null"/> when the register has none.</param>
/// <param name="LastYear">The year of the last registration, or <see langword="null"/> when the register has none.</param>
/// <param name="Registrations">The number of cars registered with the model; at least the threshold of the source.</param>
public sealed record VehicleModelEntry(string MakeCode, string Name, int? FirstYear, int? LastYear, int Registrations);

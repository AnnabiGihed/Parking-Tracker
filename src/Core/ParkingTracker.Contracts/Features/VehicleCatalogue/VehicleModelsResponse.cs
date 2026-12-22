namespace ParkingTracker.Contracts.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The car models of one make (ADR-0048), the most registered first, and when they were last verified against the RDW register.
///              The list is empty for a make with no model in the register and while the models were never published.
/// </summary>
/// <param name="Models">The models, the most registered first.</param>
/// <param name="AsOf">When the models were last verified against the register, in UTC; <see langword="null"/> while they were never published.</param>
public sealed record VehicleModelsResponse(IReadOnlyList<VehicleModelResponse> Models, DateTimeOffset? AsOf);

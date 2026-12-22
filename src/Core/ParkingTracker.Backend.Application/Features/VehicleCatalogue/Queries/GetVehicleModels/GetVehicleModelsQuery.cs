using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Backend.Application.Features.VehicleCatalogue.Queries.GetVehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the car models of one make, as the monthly job last published them from the RDW register (ADR-0048), the most
///              registered first.
/// </summary>
/// <param name="MakeCode">The stable code of the make, for example <c>tesla</c> or <c>mercedes-benz</c>.</param>
public sealed record GetVehicleModelsQuery(string? MakeCode) : IQuery<DataAnswer<VehicleModelEntry>>;

using ParkingTracker.Domain.Features.Zones.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Asks for the on-street parking spaces around a place, so that the driver can say which one the car is in.
/// </summary>
/// <param name="Latitude">The latitude in degrees of the place.</param>
/// <param name="Longitude">The longitude in degrees of the place.</param>
public sealed record FindNearbySpacesQuery(double Latitude, double Longitude) : IQuery<IReadOnlyList<ReservedSpace>>;

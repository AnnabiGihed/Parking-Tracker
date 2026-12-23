using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="FindNearbySpacesQuery"/>: reads the spaces of the grid cell that holds the place, the same box a
///              segment lookup reads (<see cref="SegmentLookup.BoxFor"/>) so that the request does not tell where in the cell the car is,
///              and keeps those within <see cref="RadiusMetres"/>, nearest first. A failed read is returned, never an empty list.
/// </summary>
public sealed class FindNearbySpacesQueryHandler : IQueryHandler<FindNearbySpacesQuery, IReadOnlyList<ReservedSpace>>
{
	#region Constants
	/// <summary>
	/// The distance in metres from the place within which a space is offered.
	/// </summary>
	public const double RadiusMetres = 60;
	#endregion

	#region Fields
	/// <summary>
	/// The port that reads the parking spaces.
	/// </summary>
	private readonly IParkingBrusselsClient parking;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FindNearbySpacesQueryHandler"/> class.
	/// </summary>
	/// <param name="parking">The port that reads the parking spaces.</param>
	public FindNearbySpacesQueryHandler(IParkingBrusselsClient parking)
	{
		this.parking = parking;
	}
	#endregion

	#region IQueryHandler Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ReservedSpace>>> Handle(FindNearbySpacesQuery request, CancellationToken cancellationToken)
	{
		var place = new GeoPoint(request.Latitude, request.Longitude);
		var read = await parking.GetSpacesAsync(SegmentLookup.BoxFor(place), cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			return Result.Failure<IReadOnlyList<ReservedSpace>>(read.Error);
		}

		IReadOnlyList<ReservedSpace> near =
		[
			.. read.Value
				.Select(space => (Space: space, Metres: GeoMath.Distance(place, space.Point)))
				.Where(candidate => candidate.Metres <= RadiusMetres)
				.OrderBy(candidate => candidate.Metres)
				.Select(candidate => candidate.Space),
		];
		return Result.Success(near);
	}
	#endregion
}

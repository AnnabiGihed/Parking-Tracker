using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Queries.ReadAvailableSegments;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.Availability.Queries.GetAvailableSurfaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetAvailableSurfacesQuery"/>: reads the available segments of the box and, only when some are listed,
///              the zone surfaces of the box, keeping those whose segment is listed. The zones are never read for an area without a signal.
/// </summary>
public sealed class GetAvailableSurfacesQueryHandler : IQueryHandler<GetAvailableSurfacesQuery, AvailableSurfaces>
{
	#region Fields
	/// <summary>
	/// Sends the read of the available segments.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// The port that reads the zone surfaces.
	/// </summary>
	private readonly IParkingBrusselsClient zones;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetAvailableSurfacesQueryHandler"/> class.
	/// </summary>
	/// <param name="sender">Sends the read of the available segments.</param>
	/// <param name="zones">The port that reads the zone surfaces.</param>
	public GetAvailableSurfacesQueryHandler(ISender sender, IParkingBrusselsClient zones)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(zones);
		this.sender = sender;
		this.zones = zones;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<AvailableSurfaces>> Handle(GetAvailableSurfacesQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var segments = await sender.Send(new ReadAvailableSegmentsQuery(request.South, request.West, request.North, request.East), cancellationToken).ConfigureAwait(false);
		if (segments.IsFailure)
		{
			return Result.Failure<AvailableSurfaces>(segments.Error);
		}

		var answer = segments.Value;
		if (answer.State != AvailabilityLayerState.Showing)
		{
			return Result.Success(new AvailableSurfaces(answer.State, [], answer.Lifetime));
		}

		var read = await zones.GetZonesAsync(new GeoBox(request.South, request.West, request.North, request.East), cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			return Result.Failure<AvailableSurfaces>(read.Error);
		}

		var listed = read.Value.Where(surface => surface.Segment is { } key && answer.Keys.Contains(key)).ToList();
		return Result.Success(new AvailableSurfaces(answer.State, listed, answer.Lifetime));
	}
	#endregion
}

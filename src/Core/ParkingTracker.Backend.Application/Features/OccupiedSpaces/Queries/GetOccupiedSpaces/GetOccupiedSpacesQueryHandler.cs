using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Queries.GetOccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetOccupiedSpacesQuery"/> (ADR-0054): reads the occupied spaces of the box, or none while the feature is off.
/// </summary>
public sealed class GetOccupiedSpacesQueryHandler : IQueryHandler<GetOccupiedSpacesQuery, IReadOnlyList<GeoPoint>>
{
	#region Fields
	/// <summary>
	/// The switch of the feature.
	/// </summary>
	private readonly IOccupiedSpaceSettings settings;

	/// <summary>
	/// The occupied spaces.
	/// </summary>
	private readonly IOccupiedSpaceStore spaces;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetOccupiedSpacesQueryHandler"/> class.
	/// </summary>
	/// <param name="settings">The switch of the feature.</param>
	/// <param name="spaces">The occupied spaces.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetOccupiedSpacesQueryHandler(IOccupiedSpaceSettings settings, IOccupiedSpaceStore spaces, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(clock);
		this.settings = settings;
		this.spaces = spaces;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<GeoPoint>>> Handle(GetOccupiedSpacesQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var box = BoundingBoxText.Parse(request.BoundingBox);
		if (box.IsFailure)
		{
			return Result.Failure<IReadOnlyList<GeoPoint>>(box.Error, box.ResultExceptionType);
		}

		if (!settings.Enabled)
		{
			return Result.Success<IReadOnlyList<GeoPoint>>([]);
		}

		// One more than the limit tells that the box holds too many, like the other layers.
		var found = await spaces.ReadAsync(box.Value, clock.GetUtcNow(), RowCaps.Layer + 1, cancellationToken).ConfigureAwait(false);
		return found.Count > RowCaps.Layer
			? Result.Failure<IReadOnlyList<GeoPoint>>(PublishedDataErrors.BoxTooLarge)
			: Result.Success(found);
	}
	#endregion
}

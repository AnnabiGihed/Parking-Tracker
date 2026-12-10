using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReservedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetReservedSpacesQuery"/>: reads the published reserved on-street spaces that intersect the box from the datasets
///              of the areas the box touches, and lets <see cref="PublishedDataComposer"/> check the freshness of the outlines and of those areas and build the answer.
/// </summary>
public sealed class GetReservedSpacesQueryHandler : IQueryHandler<GetReservedSpacesQuery, DataAnswer<ReservedSpace>>
{
	#region Fields
	/// <summary>
	/// Reads the published rows.
	/// </summary>
	private readonly IPublishedDataReader reader;

	/// <summary>
	/// Checks the freshness and builds the answer.
	/// </summary>
	private readonly PublishedDataComposer composer;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetReservedSpacesQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetReservedSpacesQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		this.reader = reader;
		this.composer = composer;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<ReservedSpace>>> Handle(GetReservedSpacesQuery request, CancellationToken cancellationToken)
	{
		var box = BoundingBoxText.Parse(request.BoundingBox);
		if (box.IsFailure)
		{
			return Result.Failure<DataAnswer<ReservedSpace>>(box.Error, box.ResultExceptionType);
		}

		var touched = await reader.ReadTouchedAreasAsync(box.Value, cancellationToken).ConfigureAwait(false);
		var read = await reader.ReadReservedSpacesAsync(new DataQuery(Box: box.Value, RowLimit: RowCaps.Layer, Areas: touched.Areas), cancellationToken).ConfigureAwait(false);
		if (read.Exceeded)
		{
			return Result.Failure<DataAnswer<ReservedSpace>>(PublishedDataErrors.BoxTooLarge);
		}

		return await composer.ComposeForAreasAsync(SourceKind.Spaces, touched, read.Sources, read.Rows, BoundingBoxText.Format(box.Value), cancellationToken).ConfigureAwait(false);
	}
	#endregion
}

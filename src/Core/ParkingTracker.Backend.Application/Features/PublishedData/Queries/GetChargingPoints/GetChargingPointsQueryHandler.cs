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

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetChargingPoints;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetChargingPointsQuery"/>: reads the published charging points that intersect the box and lets
///              <see cref="PublishedDataComposer"/> check the freshness of the datasets and build the answer.
/// </summary>
public sealed class GetChargingPointsQueryHandler : IQueryHandler<GetChargingPointsQuery, DataAnswer<ChargingPoint>>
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
	/// Initializes a new instance of the <see cref="GetChargingPointsQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetChargingPointsQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		this.reader = reader;
		this.composer = composer;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<ChargingPoint>>> Handle(GetChargingPointsQuery request, CancellationToken cancellationToken)
	{
		var box = BoundingBoxText.Parse(request.BoundingBox);
		if (box.IsFailure)
		{
			return Result.Failure<DataAnswer<ChargingPoint>>(box.Error, box.ResultExceptionType);
		}

		var read = await reader.ReadChargingPointsAsync(new DataQuery(Box: box.Value, RowLimit: RowCaps.Layer), cancellationToken).ConfigureAwait(false);
		if (read.Exceeded)
		{
			return Result.Failure<DataAnswer<ChargingPoint>>(PublishedDataErrors.BoxTooLarge);
		}

		return await composer.ComposeAsync(SourceKind.Chargers, read.Sources, read.Rows, BoundingBoxText.Format(box.Value), null, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}

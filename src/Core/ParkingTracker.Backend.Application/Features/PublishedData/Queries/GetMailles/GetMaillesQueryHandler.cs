using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetMaillesQuery"/>: reads the published mailles that intersect the box from the dataset
///              of the region (the mailles are a region source, because their codes cross the borders of the municipalities), and lets
///              <see cref="PublishedDataComposer"/> check its freshness and build the answer.
/// </summary>
public sealed class GetMaillesQueryHandler : IQueryHandler<GetMaillesQuery, DataAnswer<SectorMaille>>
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
	/// Initializes a new instance of the <see cref="GetMaillesQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetMaillesQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		this.reader = reader;
		this.composer = composer;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<SectorMaille>>> Handle(GetMaillesQuery request, CancellationToken cancellationToken)
	{
		var box = BoundingBoxText.Parse(request.BoundingBox);
		if (box.IsFailure)
		{
			return Result.Failure<DataAnswer<SectorMaille>>(box.Error, box.ResultExceptionType);
		}

		var read = await reader.ReadSectorMaillesAsync(new DataQuery(Area: AreaCode.Region, Box: box.Value, RowLimit: RowCaps.Layer), cancellationToken).ConfigureAwait(false);
		if (read.Exceeded)
		{
			return Result.Failure<DataAnswer<SectorMaille>>(PublishedDataErrors.BoxTooLarge);
		}

		return await composer.ComposeAsync(SourceKind.Mailles, read.Sources, read.Rows, BoundingBoxText.Format(box.Value), null, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}

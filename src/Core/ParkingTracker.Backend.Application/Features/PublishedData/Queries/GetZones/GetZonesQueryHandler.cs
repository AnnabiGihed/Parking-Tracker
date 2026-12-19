using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetZones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetZonesQuery"/>: reads the published street surfaces that intersect the box from the datasets
///              of the areas the box touches, and lets <see cref="PublishedDataComposer"/> check the freshness of the outlines and of those areas and build the answer. The tag also covers the segment keys of the rows, which a rebuild changes without a new snapshot.
/// </summary>
public sealed class GetZonesQueryHandler : IQueryHandler<GetZonesQuery, DataAnswer<ZoneSurface>>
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
	/// Initializes a new instance of the <see cref="GetZonesQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetZonesQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		this.reader = reader;
		this.composer = composer;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<ZoneSurface>>> Handle(GetZonesQuery request, CancellationToken cancellationToken)
	{
		var box = BoundingBoxText.Parse(request.BoundingBox);
		if (box.IsFailure)
		{
			return Result.Failure<DataAnswer<ZoneSurface>>(box.Error, box.ResultExceptionType);
		}

		var touched = await reader.ReadTouchedAreasAsync(box.Value, cancellationToken).ConfigureAwait(false);
		var read = await reader.ReadZoneSurfacesAsync(new DataQuery(Box: box.Value, RowLimit: RowCaps.Zones, Areas: touched.Areas), cancellationToken).ConfigureAwait(false);
		if (read.Exceeded)
		{
			return Result.Failure<DataAnswer<ZoneSurface>>(PublishedDataErrors.BoxTooLarge);
		}

		var variant = $"{BoundingBoxText.Format(box.Value)}|{SegmentsTag(read.Rows)}";
		return await composer.ComposeForAreasAsync(SourceKind.Zones, touched, read.Sources, read.Rows, variant, cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Hashes the segment keys the answer carries, in row order. A rebuild of the segments changes the keys without a new snapshot, so the
	/// tag of the answer must change with them, or a phone holding the old tag would keep its old keys on a 304.
	/// </summary>
	/// <param name="rows">The surfaces of the answer.</param>
	/// <returns>The hash, in hexadecimal.</returns>
	private static string SegmentsTag(IReadOnlyList<ZoneSurface> rows)
	{
		var text = string.Join('\n', rows.Select(row => row.Segment ?? string.Empty));
		return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
	}
	#endregion
}

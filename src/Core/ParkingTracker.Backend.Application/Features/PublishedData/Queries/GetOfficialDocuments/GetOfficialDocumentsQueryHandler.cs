using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetOfficialDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetOfficialDocumentsQuery"/>: reads the published fingerprints and lets
///              <see cref="PublishedDataComposer"/> check that the last check is within seven hours. Whether a fingerprint equals the one
///              the phone lists were built from is for the phone to decide, because the server has no such baseline; documents that
///              were not checked in time are the stale error, which the phone reads as unverified.
/// </summary>
public sealed class GetOfficialDocumentsQueryHandler : IQueryHandler<GetOfficialDocumentsQuery, DataAnswer<SourceFingerprint>>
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
	/// Initializes a new instance of the <see cref="GetOfficialDocumentsQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetOfficialDocumentsQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		this.reader = reader;
		this.composer = composer;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<SourceFingerprint>>> Handle(GetOfficialDocumentsQuery request, CancellationToken cancellationToken)
	{
		var read = await reader.ReadOfficialDocumentsAsync(new DataQuery(), cancellationToken).ConfigureAwait(false);
		return await composer.ComposeAsync(SourceKind.CityDocuments, read.Sources, read.Rows, string.Empty, null, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}

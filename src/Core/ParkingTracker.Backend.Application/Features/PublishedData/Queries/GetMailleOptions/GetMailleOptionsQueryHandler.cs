using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetMailleOptions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetMailleOptionsQuery"/>: reads the published mailles of the region (a region source, because their codes
///              cross the borders of the municipalities) and keeps one option per zone code, ordered by code; the caller keeps the codes of its
///              municipality. The municipality is only checked to be a valid area code. No published mailles is missing data, like any unknown area.
/// </summary>
public sealed class GetMailleOptionsQueryHandler : IQueryHandler<GetMailleOptionsQuery, DataAnswer<MailleOption>>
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
	/// Initializes a new instance of the <see cref="GetMailleOptionsQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetMailleOptionsQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		this.reader = reader;
		this.composer = composer;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<MailleOption>>> Handle(GetMailleOptionsQuery request, CancellationToken cancellationToken)
	{
		var code = AreaCode.Create(request.Municipality);
		if (code.IsFailure)
		{
			return Result.Failure<DataAnswer<MailleOption>>(code.Error, ResultExceptionType.ValidationError);
		}

		var read = await reader.ReadSectorMaillesAsync(new DataQuery(Area: AreaCode.Region), cancellationToken).ConfigureAwait(false);
		var options = read.Rows
			.GroupBy(maille => maille.ZoneCode, StringComparer.Ordinal)
			.OrderBy(group => group.Key, StringComparer.Ordinal)
			.Select(group => new MailleOption(group.Key, group.Select(maille => maille.NameFrench).FirstOrDefault(name => !string.IsNullOrEmpty(name))))
			.ToList();
		return await composer.ComposeAsync(SourceKind.Mailles, read.Sources, options, $"municipality={code.Value}", null, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}

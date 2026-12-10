using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetWorks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetWorksQuery"/>: reads the published works inside the box and keeps what is active at the moment
///              with the filters the phone applies (ADR-0034): roadworks by the local Brussels date of the moment, events by their
///              start and end instants. The tag changes with the minute when the caller names no moment.
/// </summary>
public sealed class GetWorksQueryHandler : IQueryHandler<GetWorksQuery, DataAnswer<WorkItem>>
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

	/// <summary>
	/// The clock that gives now.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetWorksQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <param name="clock">The clock that gives now.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetWorksQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		ArgumentNullException.ThrowIfNull(clock);
		this.reader = reader;
		this.composer = composer;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<WorkItem>>> Handle(GetWorksQuery request, CancellationToken cancellationToken)
	{
		var box = BoundingBoxText.Parse(request.BoundingBox);
		if (box.IsFailure)
		{
			return Result.Failure<DataAnswer<WorkItem>>(box.Error, box.ResultExceptionType);
		}

		if (!BrusselsMoment.TryParse(request.At, out var requested))
		{
			return Result.Failure<DataAnswer<WorkItem>>(PublishedDataErrors.MomentInvalid, ResultExceptionType.ValidationError);
		}

		var at = BrusselsMoment.Resolve(requested, clock);
		var read = await reader.ReadWorksAsync(new DataQuery(Box: box.Value, RowLimit: RowCaps.Layer), cancellationToken).ConfigureAwait(false);
		if (read.Exceeded)
		{
			return Result.Failure<DataAnswer<WorkItem>>(PublishedDataErrors.BoxTooLarge);
		}

		var roadworks = read.Rows.Where(entry => entry.Item.Kind == WorkKind.Works).Select(ToCandidate).ToList();
		var events = read.Rows.Where(entry => entry.Item.Kind == WorkKind.Event).Select(ToCandidate).ToList();
		var active = WorkItemParser.RoadworksInForce(roadworks, at).Concat(WorkItemParser.EventsInForce(events, at)).ToList();
		var variant = $"{BoundingBoxText.Format(box.Value)}|at={BrusselsMoment.ToTagText(requested, at)}";
		return await composer.ComposeAsync(SourceKind.Works, read.Sources, active, variant, at, cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Turns a stored work into the candidate the shared filters read.
	/// </summary>
	/// <param name="entry">The stored work.</param>
	/// <returns>The candidate.</returns>
	private static WorkItemCandidate ToCandidate(WorkEntry entry) => new(entry.Item, entry.StartsAt, entry.EndsAt);
	#endregion
}

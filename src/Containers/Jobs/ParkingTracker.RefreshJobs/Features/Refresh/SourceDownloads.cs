using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Infrastructure.Upstream.Features.Areas;
using ParkingTracker.Infrastructure.Upstream.Features.PaidHours;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the download of each region source (architecture 5.6, section 6.2 of the design): the rules from the rules API
///              (pages of 500), the car parks and the chargers from their layers, the outlines of the municipalities from UrbIS
///              (refused unless all 19 come exactly once), and the works from the roadworks layer followed by the traffic events
///              layer, in one dataset. The envelope is cut into tiles with the shared tiler; at the default span the
///              region is one tile, so no feature can come twice. A download is new for every run and must not be reused.
/// </summary>
public sealed class SourceDownloads
{
	#region Constants
	/// <summary>
	/// The page size of the rules API.
	/// </summary>
	private const int RulesPageSize = 500;
	#endregion

	#region Fields
	/// <summary>
	/// Reads one page.
	/// </summary>
	private readonly UpstreamPageReader reader;

	/// <summary>
	/// The limits of time of the sources.
	/// </summary>
	private readonly SourceTimeouts timeouts;

	/// <summary>
	/// The settings of the upstream reads.
	/// </summary>
	private readonly RefreshJobsOptions.UpstreamSettings settings;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SourceDownloads"/> class.
	/// </summary>
	/// <param name="reader">Reads one page.</param>
	/// <param name="timeouts">The limits of time of the sources.</param>
	/// <param name="options">The settings of the host.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SourceDownloads(UpstreamPageReader reader, SourceTimeouts timeouts, IOptions<RefreshJobsOptions> options)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(timeouts);
		ArgumentNullException.ThrowIfNull(options);
		this.reader = reader;
		this.timeouts = timeouts;
		settings = options.Value.Upstream;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates the download of a source.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The source is not a region source.</exception>
	public IDatasetDownload Create(SourceKind source)
	{
		var tiles = GeoBoxTiles.Split(RefreshPlan.RegionEnvelope, settings.TileSpanDegrees);
		return source switch
		{
			SourceKind.Rules => Rules(),
			SourceKind.CarParks => Tiled(source, WfsLayer.CarParks, UpstreamService.Mobility, CarParkParser.What, CarParkParser.Parse, tiles, (stager, id, rows, token) => stager.StageCarParksAsync(id, rows, token)),
			SourceKind.Chargers => Tiled(source, WfsLayer.Chargers, UpstreamService.Mobility, ChargingPointParser.What, ChargingPointParser.Parse, tiles, (stager, id, rows, token) => stager.StageChargingPointsAsync(id, rows, token)),
			SourceKind.Works => Works(tiles),
			SourceKind.AreaOutlines => AreaOutlines(),
			_ => throw new ArgumentOutOfRangeException(nameof(source), source, "Only the region sources are downloaded here."),
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the download of the parking rules.
	/// </summary>
	/// <returns>The download.</returns>
	private PagedDownload<ParkingRuleEntry> Rules()
	{
		var layer = new PagedLayer<ParkingRuleEntry>(
			new SourceCall(UpstreamService.ParkingRules, ParkingRuleParser.What, timeouts.Request),
			RulesPageSize,
			SourceRequests.RulesPage,
			body => Map(ParkingRuleParser.ParseCandidates(body), candidate => new ParkingRuleEntry(candidate.Code, candidate.Rule, candidate.ActiveFrom, candidate.DisabledOn)));
		return new PagedDownload<ParkingRuleEntry>(SourceKind.Rules, [layer], reader, settings.MaxPages, (stager, id, rows, token) => stager.StageParkingRulesAsync(id, rows, token));
	}

	/// <summary>
	/// Creates the download of the municipality outlines: the whole envelope in one layer, never in tiles, because a municipality
	/// that crosses a tile edge would come twice and be one outline too many.
	/// </summary>
	/// <returns>The download.</returns>
	private PagedDownload<AreaOutline> AreaOutlines()
	{
		var layer = Layer(WfsLayer.AreaOutlines, RefreshPlan.RegionEnvelope, UpstreamService.Urbis, AreaOutlineParser.What, AreaOutlineParser.Parse);
		return new PagedDownload<AreaOutline>(SourceKind.AreaOutlines, [layer], reader, settings.MaxPages, (stager, id, rows, token) => stager.StageAreaOutlinesAsync(id, rows, token), AreaOutlineParser.CheckComplete);
	}

	/// <summary>
	/// Creates the download of the works: the roadworks of every tile, then the traffic events of every tile.
	/// </summary>
	/// <param name="tiles">The tiles of the envelope.</param>
	/// <returns>The download.</returns>
	private PagedDownload<WorkEntry> Works(IReadOnlyList<GeoBox> tiles)
	{
		var roadworks = tiles.Select(tile => Layer(
			WfsLayer.Roadworks, tile, UpstreamService.Mobility, WorkItemParser.RoadworksWhat,
			body => Map(WorkItemParser.ParseRoadworkCandidates(body), candidate => new WorkEntry(candidate.Item, candidate.StartsAt, candidate.EndsAt))));
		var events = tiles.Select(tile => Layer(
			WfsLayer.TrafficEvents, tile, UpstreamService.Mobility, WorkItemParser.EventsWhat,
			body => Map(WorkItemParser.ParseEventCandidates(body), candidate => new WorkEntry(candidate.Item, candidate.StartsAt, candidate.EndsAt))));
		return new PagedDownload<WorkEntry>(SourceKind.Works, [.. roadworks, .. events], reader, settings.MaxPages, (stager, id, rows, token) => stager.StageWorksAsync(id, rows, token));
	}

	/// <summary>
	/// Creates the download of a source with one layer, read tile by tile.
	/// </summary>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <param name="source">The source.</param>
	/// <param name="layer">The layer.</param>
	/// <param name="service">The service, for the failure code.</param>
	/// <param name="what">The name of the data in failure messages.</param>
	/// <param name="parse">Reads the rows of a body.</param>
	/// <param name="tiles">The tiles of the envelope.</param>
	/// <param name="stage">Writes the rows with the stager.</param>
	/// <returns>The download.</returns>
	private PagedDownload<TRow> Tiled<TRow>(
		SourceKind source,
		WfsLayer layer,
		UpstreamService service,
		string what,
		Func<string, Result<IReadOnlyList<TRow>>> parse,
		IReadOnlyList<GeoBox> tiles,
		Func<ISnapshotRowStager, ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates.DatasetSnapshotId, IAsyncEnumerable<TRow>, CancellationToken, Task<StagedRows>> stage)
	{
		var layers = tiles.Select(tile => Layer(layer, tile, service, what, parse)).ToList();
		return new PagedDownload<TRow>(source, layers, reader, settings.MaxPages, stage);
	}

	/// <summary>
	/// Describes a layer of one tile.
	/// </summary>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <param name="layer">The layer.</param>
	/// <param name="tile">The tile.</param>
	/// <param name="service">The service, for the failure code.</param>
	/// <param name="what">The name of the data in failure messages.</param>
	/// <param name="parse">Reads the rows of a body.</param>
	/// <returns>The paged layer.</returns>
	private PagedLayer<TRow> Layer<TRow>(WfsLayer layer, GeoBox tile, UpstreamService service, string what, Func<string, Result<IReadOnlyList<TRow>>> parse)
	{
		return new PagedLayer<TRow>(
			new SourceCall(service, what, timeouts.Request),
			settings.PageSize,
			(start, size) => SourceRequests.Page(layer, tile, start, size),
			parse);
	}

	/// <summary>
	/// Maps the candidates of a parser to the rows of a table.
	/// </summary>
	/// <typeparam name="TCandidate">The type the parser gives.</typeparam>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <param name="candidates">The result of the parser.</param>
	/// <param name="map">Maps one candidate.</param>
	/// <returns>The rows, or the failure of the parser.</returns>
	private static Result<IReadOnlyList<TRow>> Map<TCandidate, TRow>(Result<IReadOnlyList<TCandidate>> candidates, Func<TCandidate, TRow> map)
	{
		return candidates.IsFailure
			? Result.Failure<IReadOnlyList<TRow>>(candidates.Error, candidates.ResultExceptionType)
			: Result.Success<IReadOnlyList<TRow>>(candidates.Value.Select(map).ToList());
	}
	#endregion
}

using System.Globalization;
using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Infrastructure.Upstream.Features.Areas;
using ParkingTracker.Infrastructure.Upstream.Features.PaidHours;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;
using ParkingTracker.RefreshJobs.Features.CitySectors;
using ParkingTracker.RefreshJobs.Features.Hosting;
using ParkingTracker.RefreshJobs.Features.Refresh;
using ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;
using ParkingTracker.RefreshJobs.Features.Upstream;
using ParkingTracker.RefreshJobs.Features.VehicleModels;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the download of each source (architecture 5.6, section 6.2 of the design). Region sources: the rules from the rules API
///              (pages of 500), the car parks and the chargers from their layers, the outlines of the municipalities from UrbIS
///              (refused unless all 19 come exactly once), and the works from the roadworks layer followed by the traffic events
///              layer, in one dataset, and the mailles in one untiled layer. The City documents of the City of Brussels are read one by one and fingerprinted, from the delivery of the admin's phone when there is one (ADR-0053). Municipality sources: the zones, the spaces and the address points, each one
///              layer filtered on the server by the municipality, with no box. The envelope is cut into tiles with the shared tiler; at the default span the
///              region is one tile, so no feature can come twice. A download is new for every run and must not be reused.
/// </summary>
public sealed class SourceDownloads
{
	#region Constants
	/// <summary>
	/// The page size of the rules API.
	/// </summary>
	private const int RulesPageSize = 500;

	/// <summary>
	/// The code of the City of Brussels, the area of the City documents.
	/// </summary>
	private const string BruxellesCode = "bruxelles";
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
	/// Lists the City documents from the published City sectors.
	/// </summary>
	private readonly CityDocumentSources cityDocuments;

	/// <summary>
	/// Chooses between the delivery of the admin's phone and the City's website.
	/// </summary>
	private readonly CityDeliveries deliveries;

	/// <summary>
	/// Reads the published City sectors, which the City sector builder rebuilds.
	/// </summary>
	private readonly PublishedCitySectors citySectors;

	/// <summary>
	/// Makes the download of the car models.
	/// </summary>
	private readonly VehicleModelsDownloads vehicleModels;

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
	/// <param name="cityDocuments">Lists the City documents from the published City sectors.</param>
	/// <param name="citySectors">Reads the published City sectors, which the City sector builder rebuilds.</param>
	/// <param name="deliveries">Chooses between the delivery of the admin's phone and the City's website.</param>
	/// <param name="vehicleModels">Makes the download of the car models.</param>
	/// <param name="options">The settings of the host.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SourceDownloads(UpstreamPageReader reader, SourceTimeouts timeouts, CityDocumentSources cityDocuments, PublishedCitySectors citySectors, CityDeliveries deliveries, VehicleModelsDownloads vehicleModels, IOptions<RefreshJobsOptions> options)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(timeouts);
		ArgumentNullException.ThrowIfNull(cityDocuments);
		ArgumentNullException.ThrowIfNull(citySectors);
		ArgumentNullException.ThrowIfNull(deliveries);
		ArgumentNullException.ThrowIfNull(vehicleModels);
		ArgumentNullException.ThrowIfNull(options);
		this.reader = reader;
		this.timeouts = timeouts;
		this.cityDocuments = cityDocuments;
		this.citySectors = citySectors;
		this.deliveries = deliveries;
		this.vehicleModels = vehicleModels;
		settings = options.Value.Upstream;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates the download of a source of an area: a region source for the region, a municipality source for a municipality.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="source">The source.</param>
	/// <param name="cancellationToken">Cancels the read of the City document list.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="areaCode"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The source is not downloaded for the area, or the area is not the region or one of the 19 municipalities.</exception>
	/// <exception cref="InvalidOperationException">The source is the City documents and no City sectors are published, or the car models and no vehicle makes are published.</exception>
	public async Task<IDatasetDownload> CreateAsync(string areaCode, SourceKind source, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(areaCode);
		if (source == SourceKind.CityDocuments)
		{
			return await CityDocumentsAsync(areaCode, cancellationToken).ConfigureAwait(false);
		}

		var area = AreaCode.Create(areaCode);
		if (area.IsFailure)
		{
			throw new ArgumentOutOfRangeException(nameof(areaCode), areaCode, "The area code is not valid.");
		}

		if (source == SourceKind.CitySectors)
		{
			return await CitySectorsAsync(area.Value, cancellationToken).ConfigureAwait(false);
		}

		if (source == SourceKind.VehicleModels)
		{
			return await VehicleModelsAsync(area.Value, cancellationToken).ConfigureAwait(false);
		}

		return area.Value.IsRegion ? CreateRegion(source) : CreateMunicipality(area.Value, source);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the download of the City documents, the documents of the City of Brussels only.
	/// </summary>
	/// <param name="areaCode">The code of the area.</param>
	/// <param name="cancellationToken">Cancels the read of the document list.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The area is not the City of Brussels.</exception>
	/// <exception cref="InvalidOperationException">No City sectors are published.</exception>
	private async Task<CityDocumentsDownload> CityDocumentsAsync(string areaCode, CancellationToken cancellationToken)
	{
		if (!string.Equals(areaCode, BruxellesCode, StringComparison.Ordinal))
		{
			throw new ArgumentOutOfRangeException(nameof(areaCode), areaCode, "The City documents are only downloaded for the City of Brussels.");
		}

		var urls = await cityDocuments.ReadUrlsAsync(cancellationToken).ConfigureAwait(false);
		var documents = await deliveries.OpenReaderAsync(cancellationToken).ConfigureAwait(false);
		return new CityDocumentsDownload(urls, documents, timeouts.Download);
	}

	/// <summary>
	/// Creates the download of the City sectors, which only the region has.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <param name="cancellationToken">Cancels the read of the published sectors.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The area is not the region.</exception>
	/// <exception cref="InvalidOperationException">No City sectors are published.</exception>
	private async Task<CitySectorsDownload> CitySectorsAsync(AreaCode area, CancellationToken cancellationToken)
	{
		if (!area.IsRegion)
		{
			throw new ArgumentOutOfRangeException(nameof(area), area.Value, "The City sectors are only rebuilt for the region.");
		}

		var published = await citySectors.ReadAsync(cancellationToken).ConfigureAwait(false);
		var documents = await deliveries.OpenReaderAsync(cancellationToken).ConfigureAwait(false);
		return new CitySectorsDownload(published, documents, timeouts.Download);
	}

	/// <summary>
	/// Creates the download of the car models, which only the region has.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <param name="cancellationToken">Cancels the read of the published makes.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The area is not the region.</exception>
	/// <exception cref="InvalidOperationException">No vehicle makes are published.</exception>
	private async Task<VehicleModelsDownload> VehicleModelsAsync(AreaCode area, CancellationToken cancellationToken)
	{
		return area.IsRegion
			? await vehicleModels.CreateAsync(cancellationToken).ConfigureAwait(false)
			: throw new ArgumentOutOfRangeException(nameof(area), area.Value, "The car models are only rebuilt for the region.");
	}

	/// <summary>
	/// Creates the download of a region source.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The source is not a region source.</exception>
	private IDatasetDownload CreateRegion(SourceKind source)
	{
		var tiles = GeoBoxTiles.Split(RefreshPlan.RegionEnvelope, settings.TileSpanDegrees);
		return source switch
		{
			SourceKind.Rules => Rules(),
			SourceKind.CarParks => Tiled(source, WfsLayer.CarParks, UpstreamService.Mobility, CarParkParser.What, CarParkParser.Parse, tiles, (stager, id, rows, token) => stager.StageCarParksAsync(id, rows, token)),
			SourceKind.Chargers => Tiled(source, WfsLayer.Chargers, UpstreamService.Mobility, ChargingPointParser.What, ChargingPointParser.Parse, tiles, (stager, id, rows, token) => stager.StageChargingPointsAsync(id, rows, token)),
			SourceKind.Works => Works(tiles),
			SourceKind.AreaOutlines => AreaOutlines(),
			SourceKind.Mailles => Mailles(),
			_ => throw new ArgumentOutOfRangeException(nameof(source), source, "Only the region sources are downloaded for the region."),
		};
	}

	/// <summary>
	/// Creates the download of a municipality source: one layer filtered on the server by the municipality, read page by page. The
	/// layers carry no usable box for a municipality, so the filter is the municipality attribute of each layer: the zone name of the
	/// zones, the national code of the spaces and the UrbIS identifier of the address points.
	/// </summary>
	/// <param name="area">The municipality.</param>
	/// <param name="source">The source.</param>
	/// <returns>The new download.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The source is not a municipality source, or the area is not one of the 19 municipalities.</exception>
	private IDatasetDownload CreateMunicipality(AreaCode area, SourceKind source)
	{
		var zoneName = ZoneMunicipalityNames.Find(area);
		if (zoneName is null || area.NationalCode is null || area.UrbisId is null)
		{
			throw new ArgumentOutOfRangeException(nameof(area), area.Value, "The area is not one of the municipalities of the region.");
		}

		return source switch
		{
			SourceKind.Zones => Filtered(source, WfsLayer.Zones, $"mu_name_fr='{zoneName}'", UpstreamService.ParkingBrussels, ZoneSurfaceParser.What, ZoneSurfaceParser.Parse, (stager, id, rows, token) => stager.StageZoneSurfacesAsync(id, rows, token)),
			SourceKind.Spaces => Filtered(source, WfsLayer.Spaces, $"muniscode='{area.NationalCode}'", UpstreamService.ParkingBrussels, ReservedSpaceParser.What, ReservedSpaceParser.Parse, (stager, id, rows, token) => stager.StageReservedSpacesAsync(id, rows, token)),
			SourceKind.AddressPoints => Filtered(source, WfsLayer.AddressPoints, $"mu_id={area.UrbisId.Value.ToString(CultureInfo.InvariantCulture)}", UpstreamService.Urbis, AddressPointParser.What, AddressPointParser.Parse, (stager, id, rows, token) => stager.StageAddressPointsAsync(id, rows, token)),
			_ => throw new ArgumentOutOfRangeException(nameof(source), source, "Only the municipality sources are downloaded for a municipality."),
		};
	}

	/// <summary>
	/// Creates the download of a source with one layer filtered on the server.
	/// </summary>
	/// <typeparam name="TRow">The type of the rows.</typeparam>
	/// <param name="source">The source.</param>
	/// <param name="layer">The layer.</param>
	/// <param name="filter">The CQL filter.</param>
	/// <param name="service">The service, for the failure code.</param>
	/// <param name="what">The name of the data in failure messages.</param>
	/// <param name="parse">Reads the rows of a body.</param>
	/// <param name="stage">Writes the rows with the stager.</param>
	/// <returns>The download.</returns>
	private PagedDownload<TRow> Filtered<TRow>(
		SourceKind source,
		WfsLayer layer,
		string filter,
		UpstreamService service,
		string what,
		Func<string, Result<IReadOnlyList<TRow>>> parse,
		Func<ISnapshotRowStager, DatasetSnapshotId, IAsyncEnumerable<TRow>, CancellationToken, Task<StagedRows>> stage)
	{
		var paged = new PagedLayer<TRow>(
			new SourceCall(service, what, timeouts.Request),
			settings.PageSize,
			(start, size) => SourceRequests.FilteredPage(layer, filter, start, size),
			parse);
		return new PagedDownload<TRow>(source, [paged], reader, settings.MaxPages, stage);
	}

	/// <summary>
	/// Creates the download of the mailles: the whole envelope in one layer, never in tiles, because a maille that crosses a tile
	/// edge would come twice.
	/// </summary>
	/// <returns>The download.</returns>
	private PagedDownload<SectorMaille> Mailles()
	{
		var layer = Layer(WfsLayer.Mailles, RefreshPlan.RegionEnvelope, UpstreamService.ParkingBrussels, SectorMailleParser.What, SectorMailleParser.Parse);
		return new PagedDownload<SectorMaille>(SourceKind.Mailles, [layer], reader, settings.MaxPages, (stager, id, rows, token) => stager.StageSectorMaillesAsync(id, rows, token));
	}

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
		Func<ISnapshotRowStager, DatasetSnapshotId, IAsyncEnumerable<TRow>, CancellationToken, Task<StagedRows>> stage)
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

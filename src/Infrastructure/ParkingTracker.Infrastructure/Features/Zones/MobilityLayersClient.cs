using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Zones;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Reads the Brussels Mobility layers over HTTP: the roadworks and traffic events (asked at the same time, as the
///              first version of the app did, and both must be readable), the public car parks and the charging points.
/// </summary>
internal sealed class MobilityLayersClient : IMobilityLayersClient
{
	#region Fields
	/// <summary>
	/// HTTP client the source requests go through.
	/// </summary>
	private readonly HttpClient client;

	/// <summary>
	/// Time limits applied to each request.
	/// </summary>
	private readonly SourceTimeouts timeouts;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MobilityLayersClient"/> class.
	/// </summary>
	/// <param name="client">The HTTP client of the service.</param>
	/// <param name="timeouts">The limits of time.</param>
	public MobilityLayersClient(HttpClient client, SourceTimeouts timeouts)
	{
		this.client = client;
		this.timeouts = timeouts;
	}
	#endregion

	#region IMobilityLayersClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<WorkItem>>> GetWorksAsync(GeoBox box, DateTimeOffset now, CancellationToken cancellationToken)
	{
		var sitesCall = SourceHttp.GetAsync(client, Call(WorkItemParser.RoadworksWhat), SourceRequests.Roadworks(box), json => WorkItemParser.ParseRoadworks(json, now), cancellationToken);
		var eventsCall = SourceHttp.GetAsync(client, Call(WorkItemParser.EventsWhat), SourceRequests.TrafficEvents(box), json => WorkItemParser.ParseEvents(json, now), cancellationToken);
		var results = await Task.WhenAll(sitesCall, eventsCall).ConfigureAwait(false);
		var failed = results.FirstOrDefault(result => result.IsFailure);
		return failed is not null
			? Result.Failure<IReadOnlyList<WorkItem>>(failed.Error)
			: Result.Success<IReadOnlyList<WorkItem>>([.. results[0].Value, .. results[1].Value]);
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<CarPark>>> GetCarParksAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return SourceHttp.GetAsync(client, Call(CarParkParser.What), SourceRequests.CarParks(box), CarParkParser.Parse, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ChargingPoint>>> GetChargersAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return SourceHttp.GetAsync(client, Call(ChargingPointParser.What), SourceRequests.Chargers(box), ChargingPointParser.Parse, cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Describes a call to Brussels Mobility with its timeout.
	/// </summary>
	/// <param name="what">Short description of the request, used in error messages.</param>
	/// <returns>The call description.</returns>
	private SourceCall Call(string what) => new(UpstreamService.Mobility, what, timeouts.Request);
	#endregion
}

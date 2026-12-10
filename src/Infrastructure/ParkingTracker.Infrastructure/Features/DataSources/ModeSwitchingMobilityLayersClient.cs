using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IMobilityLayersClient"/> that the decision engine uses on the phone: it hands each call to the upstream client or to the
///              parking data API client according to the data source mode and the decision that is running (see <see cref="DataSourceRouter"/>).
/// </summary>
internal sealed class ModeSwitchingMobilityLayersClient : IMobilityLayersClient
{
	#region Fields
	/// <summary>
	/// The client of the live upstream services.
	/// </summary>
	private readonly IMobilityLayersClient upstream;

	/// <summary>
	/// The client of the parking data API.
	/// </summary>
	private readonly IMobilityLayersClient api;

	/// <summary>
	/// Picks the path of each call.
	/// </summary>
	private readonly DataSourceRouter router;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ModeSwitchingMobilityLayersClient"/> class.
	/// </summary>
	/// <param name="upstream">The client of the live upstream services.</param>
	/// <param name="api">The client of the parking data API.</param>
	/// <param name="router">Picks the path of each call.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public ModeSwitchingMobilityLayersClient(IMobilityLayersClient upstream, IMobilityLayersClient api, DataSourceRouter router)
	{
		ArgumentNullException.ThrowIfNull(upstream);
		ArgumentNullException.ThrowIfNull(api);
		ArgumentNullException.ThrowIfNull(router);
		this.upstream = upstream;
		this.api = api;
		this.router = router;
	}
	#endregion

	#region IMobilityLayersClient Implementation
	/// <inheritdoc />
	public Task<Result<IReadOnlyList<WorkItem>>> GetWorksAsync(GeoBox box, DateTimeOffset now, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.GetWorksAsync(box, now, cancellationToken), () => api.GetWorksAsync(box, now, cancellationToken));
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<CarPark>>> GetCarParksAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.GetCarParksAsync(box, cancellationToken), () => api.GetCarParksAsync(box, cancellationToken));
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ChargingPoint>>> GetChargersAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.GetChargersAsync(box, cancellationToken), () => api.GetChargersAsync(box, cancellationToken));
	}
	#endregion
}

using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IParkingBrusselsClient"/> that the decision engine uses on the phone: it hands each call to the upstream client or to the
///              parking data API client according to the data source mode and the decision that is running (see <see cref="DataSourceRouter"/>).
///              The maille options always come from the upstream services until the port carries the municipality the API endpoint needs.
/// </summary>
internal sealed class ModeSwitchingParkingBrusselsClient : IParkingBrusselsClient
{
	#region Fields
	/// <summary>
	/// The client of the live upstream services.
	/// </summary>
	private readonly IParkingBrusselsClient upstream;

	/// <summary>
	/// The client of the parking data API.
	/// </summary>
	private readonly IParkingBrusselsClient api;

	/// <summary>
	/// Picks the path of each call.
	/// </summary>
	private readonly DataSourceRouter router;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ModeSwitchingParkingBrusselsClient"/> class.
	/// </summary>
	/// <param name="upstream">The client of the live upstream services.</param>
	/// <param name="api">The client of the parking data API.</param>
	/// <param name="router">Picks the path of each call.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public ModeSwitchingParkingBrusselsClient(IParkingBrusselsClient upstream, IParkingBrusselsClient api, DataSourceRouter router)
	{
		ArgumentNullException.ThrowIfNull(upstream);
		ArgumentNullException.ThrowIfNull(api);
		ArgumentNullException.ThrowIfNull(router);
		this.upstream = upstream;
		this.api = api;
		this.router = router;
	}
	#endregion

	#region IParkingBrusselsClient Implementation
	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ZoneSurface>>> GetZonesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.GetZonesAsync(box, cancellationToken), () => api.GetZonesAsync(box, cancellationToken));
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ReservedSpace>>> GetSpacesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.GetSpacesAsync(box, cancellationToken), () => api.GetSpacesAsync(box, cancellationToken));
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<SectorMaille>>> GetMaillesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.GetMaillesAsync(box, cancellationToken), () => api.GetMaillesAsync(box, cancellationToken));
	}

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<MailleOption>>> GetMailleOptionsAsync(CancellationToken cancellationToken)
	{
		// The API has no endpoint that takes the municipality from the port, so these options always come from the upstream services.
		return upstream.GetMailleOptionsAsync(cancellationToken);
	}
	#endregion
}

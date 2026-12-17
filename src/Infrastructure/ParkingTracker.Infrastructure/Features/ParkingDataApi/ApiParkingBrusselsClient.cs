using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.ParkingDataApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IParkingBrusselsClient"/> that the decision engine uses on the phone: the zones, spaces and mailles come from the
///              parking data API client. The maille options of the card form still come from the upstream client, because the API endpoint
///              needs the municipality and the port does not carry it yet; this is the one call of the phone that does not go through the API.
/// </summary>
internal sealed class ApiParkingBrusselsClient : IParkingBrusselsClient
{
	#region Fields
	/// <summary>
	/// The client of the parking data API.
	/// </summary>
	private readonly IParkingBrusselsClient api;

	/// <summary>
	/// The client of the upstream service, used for the maille options only.
	/// </summary>
	private readonly IParkingBrusselsClient upstream;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ApiParkingBrusselsClient"/> class.
	/// </summary>
	/// <param name="api">The client of the parking data API.</param>
	/// <param name="upstream">The client of the upstream service, used for the maille options only.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public ApiParkingBrusselsClient(IParkingBrusselsClient api, IParkingBrusselsClient upstream)
	{
		ArgumentNullException.ThrowIfNull(api);
		ArgumentNullException.ThrowIfNull(upstream);
		this.api = api;
		this.upstream = upstream;
	}
	#endregion

	#region IParkingBrusselsClient Implementation
	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ZoneSurface>>> GetZonesAsync(GeoBox box, CancellationToken cancellationToken) => api.GetZonesAsync(box, cancellationToken);

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<ReservedSpace>>> GetSpacesAsync(GeoBox box, CancellationToken cancellationToken) => api.GetSpacesAsync(box, cancellationToken);

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<SectorMaille>>> GetMaillesAsync(GeoBox box, CancellationToken cancellationToken) => api.GetMaillesAsync(box, cancellationToken);

	/// <inheritdoc />
	public Task<Result<IReadOnlyList<MailleOption>>> GetMailleOptionsAsync(CancellationToken cancellationToken) => upstream.GetMailleOptionsAsync(cancellationToken);
	#endregion
}

using ParkingTracker.Application.Features.Sectors.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.DataSources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ICityDocumentsClient"/> that the decision engine uses on the phone: it hands each call to the upstream client or to the
///              parking data API client according to the data source mode and the decision that is running (see <see cref="DataSourceRouter"/>).
/// </summary>
internal sealed class ModeSwitchingCityDocumentsClient : ICityDocumentsClient
{
	#region Fields
	/// <summary>
	/// The client of the live upstream services.
	/// </summary>
	private readonly ICityDocumentsClient upstream;

	/// <summary>
	/// The client of the parking data API.
	/// </summary>
	private readonly ICityDocumentsClient api;

	/// <summary>
	/// Picks the path of each call.
	/// </summary>
	private readonly DataSourceRouter router;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ModeSwitchingCityDocumentsClient"/> class.
	/// </summary>
	/// <param name="upstream">The client of the live upstream services.</param>
	/// <param name="api">The client of the parking data API.</param>
	/// <param name="router">Picks the path of each call.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public ModeSwitchingCityDocumentsClient(ICityDocumentsClient upstream, ICityDocumentsClient api, DataSourceRouter router)
	{
		ArgumentNullException.ThrowIfNull(upstream);
		ArgumentNullException.ThrowIfNull(api);
		ArgumentNullException.ThrowIfNull(router);
		this.upstream = upstream;
		this.api = api;
		this.router = router;
	}
	#endregion

	#region ICityDocumentsClient Implementation
	/// <inheritdoc />
	public Task<Result<DocumentHeaders>> GetHeadersAsync(string url, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.GetHeadersAsync(url, cancellationToken), () => api.GetHeadersAsync(url, cancellationToken));
	}

	/// <inheritdoc />
	public Task<Result<DownloadedDocument>> DownloadAsync(string url, CancellationToken cancellationToken)
	{
		return router.RouteAsync(() => upstream.DownloadAsync(url, cancellationToken), () => api.DownloadAsync(url, cancellationToken));
	}
	#endregion
}

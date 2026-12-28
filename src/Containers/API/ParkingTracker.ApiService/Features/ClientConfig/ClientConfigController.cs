using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ParkingTracker.ApiService.Features.CityDocuments;
using ParkingTracker.ApiService.Features.RateLimiting;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Contracts.Features.ClientConfig;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Containers.API.Abstractions;

namespace ParkingTracker.ApiService.Features.ClientConfig;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The configuration of the phone (architecture 3.15, ADR-0039): the data source mode, the minimum app version, the
///              maximum age of each source and the capability flag <c>accountResources</c> (ADR-0043). It needs a valid access token (the
///              fallback policy of the host) and is limited per account. The mode is <c>Api</c> for every account; the field stays in
///              the answer because earlier app versions read it. The answer is never cached and varies with the token.
/// </summary>
[Route("api/v{version:apiVersion}/client-config")]
[ApiVersion(1.0)]
[EnableRateLimiting(RateLimitSettings.AccountPolicyName)]
[Tags("Client configuration")]
public sealed class ClientConfigController : ApiController
{
	#region Fields
	/// <summary>
	/// The client settings.
	/// </summary>
	private readonly ClientConfigOptions options;

	/// <summary>
	/// The clock that decides whether a dated minimum version applies.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The kill switch of spot availability, which the answer tells the phone.
	/// </summary>
	private readonly IAvailabilitySettings availability;

	/// <summary>
	/// The switch of the occupied spaces, which the answer tells the phone.
	/// </summary>
	private readonly IOccupiedSpaceSettings occupiedSpaces;

	/// <summary>
	/// The City documents to ask the caller's phone for.
	/// </summary>
	private readonly CityDocumentsWanted cityDocuments;

	/// <summary>
	/// The setting of the shared car.
	/// </summary>
	private readonly ICarSharingSettings carSharing;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ClientConfigController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	/// <param name="options">The client settings.</param>
	/// <param name="clock">The clock that decides whether a dated minimum version applies.</param>
	/// <param name="availability">The kill switch of spot availability, which the answer tells the phone.</param>
	/// <param name="occupiedSpaces">The switch of the occupied spaces, which the answer tells the phone.</param>
	/// <param name="cityDocuments">The City documents to ask the caller's phone for.</param>
	/// <param name="carSharing">The setting of the shared car.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ClientConfigController(ISender sender, IOptions<ClientConfigOptions> options, TimeProvider clock, IAvailabilitySettings availability, IOccupiedSpaceSettings occupiedSpaces, CityDocumentsWanted cityDocuments, ICarSharingSettings carSharing)
		: base(sender)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(availability);
		ArgumentNullException.ThrowIfNull(occupiedSpaces);
		ArgumentNullException.ThrowIfNull(cityDocuments);
		ArgumentNullException.ThrowIfNull(carSharing);
		this.options = options.Value;
		this.clock = clock;
		this.availability = availability;
		this.occupiedSpaces = occupiedSpaces;
		this.cityDocuments = cityDocuments;
		this.carSharing = carSharing;
	}
	#endregion

	#region Endpoints
	/// <summary>
	/// Reads the configuration of the phone.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>200 with the configuration, 401 without a valid access token, 429 beyond the limit.</returns>
	[HttpGet]
	[EndpointName("getClientConfig")]
	[EndpointSummary("Get the configuration of the phone")]
	[EndpointDescription("Returns the minimum app version in force today (a dated minimum applies from its day, ADR-0043) and the maximum age in seconds of each source. dataSourceMode (always Api) and accountResources (always true, because this server holds the card, places, parking session and preferences of the account) stay only for earlier app versions; the current app ignores them (ADR-0043). availability is true while spot availability is switched on (ADR-0045): the phone sends and shows it only then. occupiedSpaces is true while drivers can show the exact space of their car to every signed-in user (ADR-0054): the phone offers it and draws the occupied spaces only then. carSharing is true while a car can be shared with a second account (ADR-0058) and is left out otherwise. cityDocumentsWanted lists the City documents the server asks this phone to deliver (ADR-0053); it is left out unless the account is on the admin allow-list, the server could not read the City's website and documents are still missing. It is sent with Cache-Control: private, no-cache and Vary: Authorization. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<ClientConfigResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Get(CancellationToken cancellationToken)
	{
		var maximumAges = FreshnessPolicy.Default.MaximumAges.ToDictionary(pair => pair.Key.ToString(), pair => (int)pair.Value.TotalSeconds, StringComparer.Ordinal);
		Response.Headers.CacheControl = "private, no-cache";
		Response.Headers.Vary = "Authorization";
		var wanted = await cityDocuments.FindAsync(User, cancellationToken).ConfigureAwait(false);
		return Ok(new ClientConfigResponse(ClientConfigOptions.Api, options.MinimumAppVersionAt(clock.GetUtcNow()), maximumAges, AccountResources: true, Availability: availability.Enabled, CityDocumentsWanted: wanted, OccupiedSpaces: occupiedSpaces.Enabled, CarSharing: carSharing.Enabled));
	}
	#endregion
}

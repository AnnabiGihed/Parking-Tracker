using Asp.Versioning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using ParkingTracker.ApiService.Features.Authentication;
using ParkingTracker.ApiService.Features.RateLimiting;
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
///              maximum age of each source and the capability flag <c>accountResources</c> (ADR-0043). It needs a valid access token (the fallback policy of the host) and is limited per account.
///              An account on the admin allow-list gets the owner mode; an unknown account or a <c>sub</c> that is no account identifier
///              gets the ordinary mode, never an error. The answer is never cached and varies with the token.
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
	/// The shared allow-list check.
	/// </summary>
	private readonly AdminAllowListCheck allowListCheck;

	/// <summary>
	/// The clock that decides whether a dated minimum version applies.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ClientConfigController"/> class.
	/// </summary>
	/// <param name="sender">Sends the queries to their handlers.</param>
	/// <param name="options">The client settings.</param>
	/// <param name="allowListCheck">The shared allow-list check.</param>
	/// <param name="clock">The clock that decides whether a dated minimum version applies.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ClientConfigController(ISender sender, IOptions<ClientConfigOptions> options, AdminAllowListCheck allowListCheck, TimeProvider clock)
		: base(sender)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(allowListCheck);
		ArgumentNullException.ThrowIfNull(clock);
		this.options = options.Value;
		this.allowListCheck = allowListCheck;
		this.clock = clock;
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
	[EndpointDescription("Returns the data source mode (Upstream, ApiWithUpstreamFallback or Api), the minimum app version in force today (a dated minimum applies from its day, ADR-0043), the maximum age in seconds of each source and accountResources, which is true because this server holds the card, places, parking session and preferences of the account (ADR-0043). The mode depends on the account; the answer says nothing about why. It is sent with Cache-Control: private, no-cache and Vary: Authorization. Limited per account: 120 requests per minute with a burst of 30.")]
	[ProducesResponseType<ClientConfigResponse>(StatusCodes.Status200OK, "application/json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
	[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
	public async Task<IActionResult> Get(CancellationToken cancellationToken)
	{
		var owner = await allowListCheck.IsAllowListedAsync(User, cancellationToken).ConfigureAwait(false);
		var maximumAges = FreshnessPolicy.Default.MaximumAges.ToDictionary(pair => pair.Key.ToString(), pair => (int)pair.Value.TotalSeconds, StringComparer.Ordinal);
		Response.Headers.CacheControl = "private, no-cache";
		Response.Headers.Vary = "Authorization";
		return Ok(new ClientConfigResponse(owner ? options.OwnerDataSourceMode : options.DataSourceMode, options.MinimumAppVersionAt(clock.GetUtcNow()), maximumAges, AccountResources: true));
	}
	#endregion
}

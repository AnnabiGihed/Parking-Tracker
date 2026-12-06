namespace ParkingTracker.Application.Features.ClientConfig.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Where the phone's decision engine reads its parking data from (ADR-0016, architecture 5.9): the live upstream services,
///              the parking data API with the upstream services as the fallback, or the API alone. The server picks the mode per account
///              through <c>GET client-config</c>; a build that has not heard from the server uses <see cref="Upstream"/>.
/// </summary>
public enum DataSourceMode
{
	/// <summary>
	/// Every source is read from the live upstream services, as before the parking data API existed.
	/// </summary>
	Upstream = 0,

	/// <summary>
	/// Every source is read from the API; when any source of a decision is out of date or unavailable, the whole decision is made
	/// again on the upstream services, so that one decision never mixes the two.
	/// </summary>
	ApiWithUpstreamFallback = 1,

	/// <summary>
	/// Every source is read from the API; a source that is out of date or unavailable makes the answer "can't verify".
	/// </summary>
	Api = 2,
}

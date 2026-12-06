using ParkingTracker.Application.Features.AddressSearch.Abstractions;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using ParkingTracker.Infrastructure.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.AddressSearch;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Suggests addresses while the user types with the komoot Photon service over HTTP (ADR-0041), limited to the box of the
///              Brussels-Capital Region, one attempt with a limit of time. The service is fair use without a guarantee, so the caller
///              treats a failure as "no suggestion". The request carries the typed text and the generic product name only.
/// </summary>
internal sealed class PhotonClient : IAddressSuggestions
{
	#region Constants
	/// <summary>
	/// How many times more results are asked than shown, so that the repeated street segments the parser drops still leave a full list.
	/// </summary>
	private const int RequestedPerShown = 3;
	#endregion

	#region Fields
	/// <summary>
	/// HTTP client the requests go through.
	/// </summary>
	private readonly HttpClient client;

	/// <summary>
	/// Time limits applied to each request.
	/// </summary>
	private readonly SourceTimeouts timeouts;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PhotonClient"/> class.
	/// </summary>
	/// <param name="client">The HTTP client of the service.</param>
	/// <param name="timeouts">The limits of time.</param>
	public PhotonClient(HttpClient client, SourceTimeouts timeouts)
	{
		this.client = client;
		this.timeouts = timeouts;
	}
	#endregion

	#region IAddressSuggestions Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<AddressMatch>>> SuggestAsync(string text, int limit, CancellationToken cancellationToken)
	{
		var call = new SourceCall(UpstreamService.Photon, PhotonSuggestionParser.What, timeouts.Request);
		var matches = await SourceHttp.GetAsync(client, call, PhotonRequests.Suggestions(text, limit * RequestedPerShown), PhotonSuggestionParser.Parse, cancellationToken).ConfigureAwait(false);
		return matches.IsFailure ? matches : Result.Success<IReadOnlyList<AddressMatch>>([.. matches.Value.Take(limit)]);
	}
	#endregion
}

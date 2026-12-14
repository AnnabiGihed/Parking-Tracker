using System.Net.Http.Json;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parking session of the account, with its timer, over <c>/api/v1/me/parking-session</c> (ADR-0043). The timer routes need the
///              revision of the session in <c>If-Match</c>.
/// </summary>
internal sealed class ParkingSessionClient : AccountResourceClient<ParkingSessionDocument>, IParkingSessionClient
{
	#region Constants
	/// <summary>
	/// The route of the timer.
	/// </summary>
	private const string TimerRoute = "api/v1/me/parking-session/timer";
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingSessionClient"/> class.
	/// </summary>
	/// <param name="http">The client of the API.</param>
	public ParkingSessionClient(HttpClient http)
		: base(http, "api/v1/me/parking-session", AccountResourceJsonContext.Default.ParkingSessionDocument)
	{
	}
	#endregion

	#region IParkingSessionClient Implementation
	/// <inheritdoc />
	public async Task<Result<ResourceWrite>> PutTimerAsync(TimerDocument timer, long ifMatchRevision, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(timer);
		using var request = new HttpRequestMessage(HttpMethod.Put, TimerRoute) { Content = JsonContent.Create(timer, AccountResourceJsonContext.Default.TimerDocument) };
		request.Headers.IfMatch.Add(Tag(ifMatchRevision));
		return await SendAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<Result<ResourceWrite>> DeleteTimerAsync(long ifMatchRevision, CancellationToken cancellationToken = default)
	{
		using var request = new HttpRequestMessage(HttpMethod.Delete, TimerRoute);
		request.Headers.IfMatch.Add(Tag(ifMatchRevision));
		return await SendAsync(request, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}

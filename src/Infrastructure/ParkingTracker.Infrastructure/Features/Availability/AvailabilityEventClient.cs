using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Contracts.Features.Availability;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Infrastructure.Features.Accounts;

namespace ParkingTracker.Infrastructure.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The phone's adapter for <c>POST /api/v1/availability/events</c>: the body holds the kind and the segment key and nothing
///              else, the <c>X-App-Version</c> header holds the version of the app, as the server expects. It tells a request that never
///              left the phone (no connection) from every other end, because only the first may be sent again. Nothing is logged.
/// </summary>
internal sealed class AvailabilityEventClient : IAvailabilityEventClient
{
	#region Constants
	/// <summary>
	/// The name of the HTTP client of both availability adapters.
	/// </summary>
	public const string ClientName = "availability";

	/// <summary>
	/// The header that carries the version of the app.
	/// </summary>
	public const string AppVersionHeader = "X-App-Version"; // not-user-text: an HTTP header name

	/// <summary>
	/// The route of the events, relative to the address of the API.
	/// </summary>
	private const string Route = "api/v1/availability/events";
	#endregion

	#region Static Instances
	/// <summary>
	/// The socket errors of the connect phase: the connection was never made, so the request cannot have reached the server. A reset, an abort or a
	/// time-out can also happen after the request was sent, so they are not in the set and the event is not sent again.
	/// </summary>
	private static readonly HashSet<SocketError> ConnectFailures =
	[
		SocketError.ConnectionRefused,
		SocketError.HostUnreachable,
		SocketError.NetworkUnreachable,
		SocketError.NetworkDown,
		SocketError.HostNotFound,
		SocketError.HostDown,
		SocketError.NoData,
		SocketError.AddressNotAvailable,
	];
	#endregion

	#region Fields
	/// <summary>
	/// Creates the HTTP client, which adds the sign-in and the language of the app.
	/// </summary>
	private readonly IHttpClientFactory clients;

	/// <summary>
	/// The version of the running app.
	/// </summary>
	private readonly IAppVersion appVersion;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityEventClient"/> class.
	/// </summary>
	/// <param name="clients">Creates the HTTP client, which adds the sign-in and the language of the app.</param>
	/// <param name="appVersion">The version of the running app.</param>
	public AvailabilityEventClient(IHttpClientFactory clients, IAppVersion appVersion)
	{
		ArgumentNullException.ThrowIfNull(clients);
		ArgumentNullException.ThrowIfNull(appVersion);
		this.clients = clients;
		this.appVersion = appVersion;
	}
	#endregion

	#region IAvailabilityEventClient Implementation
	/// <inheritdoc />
	public async Task<AvailabilityPostOutcome> PostEventAsync(ContributionKind kind, string segment, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(segment);
		using var http = clients.CreateClient(ClientName);
		using var request = new HttpRequestMessage(HttpMethod.Post, Route)
		{
			Content = JsonContent.Create(new AvailabilityEventRequest(kind.ToString(), segment), AvailabilityJsonContext.Default.AvailabilityEventRequest),
		};
		request.Headers.TryAddWithoutValidation(AppVersionHeader, appVersion.Current.ToString());
		try
		{
			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			return response.StatusCode == HttpStatusCode.Accepted ? AvailabilityPostOutcome.Accepted : AvailabilityPostOutcome.NotDelivered;
		}
		catch (HttpRequestException exception)
		{
			return DidNotLeave(exception) ? AvailabilityPostOutcome.NotReached : AvailabilityPostOutcome.NotDelivered;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The time limit of the client ran out: the server may have the event, so it is not sent again.
			return AvailabilityPostOutcome.NotDelivered;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a failed request never left the phone: no connection could be made, or the sign-in could not be refreshed for lack of one.
	/// </summary>
	/// <param name="exception">The failure.</param>
	/// <returns><see langword="true"/> when sending the event again cannot count it twice.</returns>
	private static bool DidNotLeave(HttpRequestException exception)
	{
		if (exception is TokenRefreshException refresh)
		{
			return string.Equals(refresh.Error.Code, AccountErrors.NetworkCode, StringComparison.Ordinal);
		}

		return exception.HttpRequestError switch
		{
			HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError => true,
			HttpRequestError.ConnectionError => exception.InnerException is SocketException socket && ConnectFailures.Contains(socket.SocketErrorCode),
			_ => false,
		};
	}
	#endregion
}

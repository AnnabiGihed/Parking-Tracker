using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Components.Authorization;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Authentication.Tokens;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The HTTP implementation of <see cref="IAdminApiClient"/>, in the pattern of the phone's typed API client. For each call it
///              takes the session id of the signed-in user, asks the <see cref="IAdminTokenBroker"/> for the access token (which refreshes
///              it under the session lock when it is near its end), sends the request with the token and X-Forwarded-For set to the
///              visitor's address, and on a 401 refreshes once and sends it again; a second 401 is a refusal. The proxy key is a
///              default header of the HTTP client. The client is built in the scope of the circuit or request that uses it, so the
///              visitor address and the user are those of the caller. The HTTP client carries no retry handler: the requests change
///              data and the refresh token is single use.
/// </summary>
public sealed class AdminApiClient : IAdminApiClient
{
	#region Fields
	/// <summary>
	/// The HTTP client, with the base address and the proxy key.
	/// </summary>
	private readonly HttpClient http;

	/// <summary>
	/// Gives the signed-in user of the circuit or request.
	/// </summary>
	private readonly AuthenticationStateProvider authentication;

	/// <summary>
	/// Gives and renews the access token.
	/// </summary>
	private readonly IAdminTokenBroker broker;

	/// <summary>
	/// The address of the visitor.
	/// </summary>
	private readonly VisitorAddress visitor;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminApiClient"/> class.
	/// </summary>
	/// <param name="http">The HTTP client, with the base address and the proxy key.</param>
	/// <param name="authentication">Gives the signed-in user.</param>
	/// <param name="broker">Gives and renews the access token.</param>
	/// <param name="visitor">The address of the visitor.</param>
	public AdminApiClient(HttpClient http, AuthenticationStateProvider authentication, IAdminTokenBroker broker, VisitorAddress visitor)
	{
		this.http = http;
		this.authentication = authentication;
		this.broker = broker;
		this.visitor = visitor;
	}
	#endregion

	#region IAdminApiClient Implementation
	/// <inheritdoc />
	public Task<Result<AdminAreasResponse>> GetAreasAsync(CancellationToken cancellationToken) => GetAsync<AdminAreasResponse>("admin/areas", cancellationToken);

	/// <inheritdoc />
	public Task<Result<AdminAlertsResponse>> GetAlertsAsync(CancellationToken cancellationToken) => GetAsync<AdminAlertsResponse>("admin/alerts", cancellationToken);

	/// <inheritdoc />
	public Task<Result<RefreshRunsResponse>> GetRunsAsync(RunFilter filter, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(filter);
		var query = Query(("area", filter.Area), ("status", filter.Status), ("from", Moment(filter.From)), ("to", Moment(filter.To)), ("page", filter.Page.ToString(CultureInfo.InvariantCulture)));
		return GetAsync<RefreshRunsResponse>("admin/refresh-runs" + query, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<RefreshRunDetailResponse>> GetRunAsync(Guid id, CancellationToken cancellationToken) => GetAsync<RefreshRunDetailResponse>($"admin/refresh-runs/{id:D}", cancellationToken);

	/// <inheritdoc />
	public Task<Result<DatasetSnapshotsResponse>> GetDatasetsAsync(DatasetFilter filter, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(filter);
		return GetAsync<DatasetSnapshotsResponse>("admin/datasets" + Query(("area", filter.Area), ("source", filter.Source), ("status", filter.Status)), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result> ApproveDatasetAsync(Guid id, CancellationToken cancellationToken) => SendWithoutValueAsync(HttpMethod.Post, $"admin/datasets/{id:D}/approval", null, cancellationToken);

	/// <inheritdoc />
	public Task<Result> DiscardDatasetAsync(Guid id, CancellationToken cancellationToken) => SendWithoutValueAsync(HttpMethod.Delete, $"admin/datasets/{id:D}", null, cancellationToken);

	/// <inheritdoc />
	public Task<Result<SourceHealthReportResponse>> GetSourceHealthAsync(int days, CancellationToken cancellationToken)
	{
		return GetAsync<SourceHealthReportResponse>("admin/sources/health" + Query(("days", days.ToString(CultureInfo.InvariantCulture))), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<AvailabilityTotalsResponse>> GetAvailabilityTotalsAsync(int days, CancellationToken cancellationToken)
	{
		return GetAsync<AvailabilityTotalsResponse>("admin/availability/totals" + Query(("days", days.ToString(CultureInfo.InvariantCulture))), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result> ChangeScheduleAsync(string areaCode, string job, ChangeScheduleRequest request, CancellationToken cancellationToken)
	{
		return SendWithoutValueAsync(HttpMethod.Put, $"admin/areas/{Uri.EscapeDataString(areaCode)}/schedules/{Uri.EscapeDataString(job)}", request, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result> RequestRefreshAsync(string areaCode, RequestRefreshRequest request, CancellationToken cancellationToken)
	{
		return SendWithoutValueAsync(HttpMethod.Post, $"admin/areas/{Uri.EscapeDataString(areaCode)}/refresh-requests", request, cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sends a GET and reads a value.
	/// </summary>
	/// <typeparam name="T">The contract record of the answer.</typeparam>
	/// <param name="route">The route after the version prefix, with its query.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The value, or the failure.</returns>
	private async Task<Result<T>> GetAsync<T>(string route, CancellationToken cancellationToken)
		where T : class
	{
		var (response, error) = await SendAsync(HttpMethod.Get, route, null, cancellationToken).ConfigureAwait(false);
		if (response is null)
		{
			return AdminApiErrors.Failure<T>(error!);
		}

		using (response)
		{
			return await ApiAnswers.ReadAsync<T>(response, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Sends a request whose answer has no value.
	/// </summary>
	/// <param name="method">The HTTP method.</param>
	/// <param name="route">The route after the version prefix.</param>
	/// <param name="body">The JSON body, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>Success, or the failure.</returns>
	private async Task<Result> SendWithoutValueAsync(HttpMethod method, string route, object? body, CancellationToken cancellationToken)
	{
		var (response, error) = await SendAsync(method, route, body, cancellationToken).ConfigureAwait(false);
		if (response is null)
		{
			return AdminApiErrors.Failure(error!);
		}

		using (response)
		{
			return await ApiAnswers.ReadNothingAsync(response, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Sends a request with the bearer token, and once more with a renewed token after a 401.
	/// </summary>
	/// <param name="method">The HTTP method.</param>
	/// <param name="route">The route after the version prefix.</param>
	/// <param name="body">The JSON body, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The answer the caller disposes, or the error when there was no answer.</returns>
	private async Task<(HttpResponseMessage? Response, Error? Error)> SendAsync(HttpMethod method, string route, object? body, CancellationToken cancellationToken)
	{
#pragma warning disable BL0013 // Each request reads the current state and holds no authentication state between calls. Gihed Annabi, 2026-12-09.
		var sessionId = (await authentication.GetAuthenticationStateAsync().ConfigureAwait(false)).User.FindFirst(AdminClaims.SessionId)?.Value;
#pragma warning restore BL0013
		if (string.IsNullOrEmpty(sessionId))
		{
			return (null, AdminApiErrors.SignedOut());
		}

		var token = await broker.GetAccessTokenAsync(sessionId, visitor.Current, cancellationToken).ConfigureAwait(false);
		if (token.IsFailure)
		{
			return (null, token.Error);
		}

		var first = await TrySendOnceAsync(method, route, body, token.Value, cancellationToken).ConfigureAwait(false);
		if (first is null || first.StatusCode != HttpStatusCode.Unauthorized)
		{
			return first is null ? (null, AdminApiErrors.Unavailable()) : (first, null);
		}

		first.Dispose();
		var renewed = await broker.RefreshAfterRejectionAsync(sessionId, token.Value, visitor.Current, cancellationToken).ConfigureAwait(false);
		if (renewed.IsFailure)
		{
			return (null, renewed.Error);
		}

		var second = await TrySendOnceAsync(method, route, body, renewed.Value, cancellationToken).ConfigureAwait(false);
		return second is null ? (null, AdminApiErrors.Unavailable()) : (second, null);
	}

	/// <summary>
	/// Sends one request, answering <see langword="null"/> when the network failed.
	/// </summary>
	/// <param name="method">The HTTP method.</param>
	/// <param name="route">The route after the version prefix.</param>
	/// <param name="body">The JSON body, or <see langword="null"/>.</param>
	/// <param name="token">The access token.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The answer, or <see langword="null"/> when there was none.</returns>
	private async Task<HttpResponseMessage?> TrySendOnceAsync(HttpMethod method, string route, object? body, string token, CancellationToken cancellationToken)
	{
		try
		{
			using var request = ApiRequests.Create(method, route, visitor.Current, token, body);
			return await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}

	/// <summary>
	/// Builds a query string from the pairs that have a value.
	/// </summary>
	/// <param name="pairs">The names and values; a pair without a value is left out.</param>
	/// <returns>The query with its leading question mark, or an empty string.</returns>
	private static string Query(params (string Name, string? Value)[] pairs)
	{
		var parts = pairs.Where(pair => !string.IsNullOrWhiteSpace(pair.Value)).Select(pair => $"{pair.Name}={Uri.EscapeDataString(pair.Value!)}").ToList();
		return parts.Count == 0 ? string.Empty : "?" + string.Join('&', parts);
	}

	/// <summary>
	/// Formats a moment as ISO 8601 for a query.
	/// </summary>
	/// <param name="moment">The moment, or <see langword="null"/>.</param>
	/// <returns>The text, or <see langword="null"/>.</returns>
	private static string? Moment(DateTimeOffset? moment) => moment?.ToString("O", CultureInfo.InvariantCulture);
	#endregion
}

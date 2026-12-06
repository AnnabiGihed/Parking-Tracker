using ParkingTracker.Contracts.Features.Sessions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The HTTP implementation of <see cref="ISessionApi"/>. Every failure is a <see cref="Result"/>: a refusal (401, 403) is
///              <see cref="AdminApiErrors.RefusedCode"/>, a network failure or a timeout is <see cref="AdminApiErrors.UnavailableCode"/>.
///              The HTTP client carries no retry handler: a refresh token is single use, so a repeated request would revoke the session.
/// </summary>
public sealed class SessionApiClient : ISessionApi
{
	#region Fields
	/// <summary>
	/// The HTTP client, with the base address and the proxy key.
	/// </summary>
	private readonly HttpClient http;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SessionApiClient"/> class.
	/// </summary>
	/// <param name="http">The HTTP client, with the base address and the proxy key.</param>
	public SessionApiClient(HttpClient http)
	{
		this.http = http;
	}
	#endregion

	#region ISessionApi Implementation
	/// <inheritdoc />
	public Task<Result<SignInChallengeResponse>> CreateChallengeAsync(string? visitorAddress, CancellationToken cancellationToken)
	{
		return CallAsync(() => ApiRequests.Create(HttpMethod.Post, "sessions/challenges", visitorAddress, null), ApiAnswers.ReadAsync<SignInChallengeResponse>, Fail<SignInChallengeResponse>, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<SessionResponse>> ExchangeAsync(string idToken, string? visitorAddress, CancellationToken cancellationToken)
	{
		return CallAsync(() => ApiRequests.Create(HttpMethod.Post, "sessions", visitorAddress, null, new CreateSessionRequest(idToken)), ApiAnswers.ReadAsync<SessionResponse>, Fail<SessionResponse>, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<SessionResponse>> RefreshAsync(string refreshToken, string? visitorAddress, CancellationToken cancellationToken)
	{
		return CallAsync(() => ApiRequests.Create(HttpMethod.Post, "sessions/refresh", visitorAddress, null, new RefreshSessionRequest(refreshToken)), ApiAnswers.ReadAsync<SessionResponse>, Fail<SessionResponse>, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result> RevokeCurrentAsync(string accessToken, string? visitorAddress, CancellationToken cancellationToken)
	{
		return CallAsync(() => ApiRequests.Create(HttpMethod.Delete, "sessions/current", visitorAddress, accessToken), ApiAnswers.ReadNothingAsync, Fail, cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Sends one request and reads its answer, turning a network failure into the failure result.
	/// </summary>
	/// <typeparam name="TResult">The type of the result.</typeparam>
	/// <param name="build">Builds the request.</param>
	/// <param name="read">Reads the answer.</param>
	/// <param name="fail">Builds the result of a call that got no answer.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The result of the call.</returns>
	private async Task<TResult> CallAsync<TResult>(Func<HttpRequestMessage> build, Func<HttpResponseMessage, CancellationToken, Task<TResult>> read, Func<TResult> fail, CancellationToken cancellationToken)
	{
		try
		{
			using var request = build();
			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			return await read(response, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
		{
			return fail();
		}
	}

	/// <summary>
	/// Builds the failure of a call without a value that got no answer.
	/// </summary>
	/// <returns>The failure.</returns>
	private static Result Fail() => AdminApiErrors.Failure(AdminApiErrors.Unavailable());

	/// <summary>
	/// Builds the failure of a call with a value that got no answer.
	/// </summary>
	/// <typeparam name="T">The type of the value.</typeparam>
	/// <returns>The failure.</returns>
	private static Result<T> Fail<T>() => AdminApiErrors.Failure<T>(AdminApiErrors.Unavailable());
	#endregion
}

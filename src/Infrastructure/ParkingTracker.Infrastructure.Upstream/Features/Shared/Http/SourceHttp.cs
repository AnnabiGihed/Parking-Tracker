using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The HTTP calls every live source client makes, with the rules of the first version of the app: one attempt, a
///              limit of time, no cache, and a failure instead of an exception for everything the network can do. The caller's
///              cancellation is the one exception: it is never turned into a failure.
/// </summary>
public static class SourceHttp
{
	#region Public Methods
	/// <summary>
	/// Asks for data and reads it with a parser when the status is a success.
	/// </summary>
	/// <typeparam name="T">The parsed type.</typeparam>
	/// <param name="client">The client of the service.</param>
	/// <param name="call">The service, the name of the data and the limit of time.</param>
	/// <param name="address">The request address.</param>
	/// <param name="parse">Reads the body.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The parsed value, or a <c>Timeout</c>, <c>Unavailable</c> or <c>BadResponse</c> failure.</returns>
	public static Task<Result<T>> GetAsync<T>(HttpClient client, SourceCall call, string address, Func<string, Result<T>> parse, CancellationToken cancellationToken)
	{
		return RunAsync(call, async token =>
		{
			using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				return Result.Failure<T>(SourceFailures.HttpStatus(call.Source, call.What, (int)response.StatusCode));
			}

			var body = await response.Content.ReadAsStringAsync(token).ConfigureAwait(false);
			return parse(body);
		}, cancellationToken);
	}

	/// <summary>
	/// Runs a call with its timeout and turns every failure into a result.
	/// </summary>
	/// <typeparam name="T">The type of the converted value.</typeparam>
	/// <param name="call">Describes the source and the request, for error messages and the time limit.</param>
	/// <param name="send">Performs the request with the token that enforces the time limit.</param>
	/// <param name="cancellationToken">Cancels the request when the time limit is reached.</param>
	/// <returns>The result of the call.</returns>
	public static async Task<Result<T>> RunAsync<T>(SourceCall call, Func<CancellationToken, Task<Result<T>>> send, CancellationToken cancellationToken)
	{
		using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(call.Timeout);
		try
		{
			return await send(limit.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// Only the limit fired, not the caller: that is a slow service, not a cancelled check.
			return Result.Failure<T>(SourceFailures.TimedOut(call.Source, call.What));
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException)
		{
			// A connection torn down by the limit surfaces as a network exception, but it is still a slow service.
			return limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested
				? Result.Failure<T>(SourceFailures.TimedOut(call.Source, call.What))
				: Result.Failure<T>(SourceFailures.Unreachable(call.Source, call.What));
		}
	}
	#endregion
}

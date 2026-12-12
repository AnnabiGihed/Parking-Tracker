using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The client of the preferences endpoint (ADR-0044) over the HTTP client of the signed-in user, which refreshes the access
///              token and retries once on a 401. A read answers 200 with the language, or null when the account never chose one; a write
///              answers 204. A 400 is a refused value, a 401 a lost session, a network error or timeout is a network failure and any other
///              status is a server failure. The language is never written to a log or to a failure message.
/// </summary>
internal sealed class PreferencesClient : IPreferencesClient
{
	#region Constants
	/// <summary>
	/// The route of the preferences.
	/// </summary>
	private const string Route = "api/v1/me/preferences";
	#endregion

	#region Fields
	/// <summary>
	/// The HTTP client of the signed-in user.
	/// </summary>
	private readonly HttpClient http;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PreferencesClient"/> class.
	/// </summary>
	/// <param name="http">The HTTP client of the signed-in user, with the authentication handler.</param>
	/// <exception cref="ArgumentNullException"><paramref name="http"/> is <see langword="null"/>.</exception>
	public PreferencesClient(HttpClient http)
	{
		ArgumentNullException.ThrowIfNull(http);
		this.http = http;
	}
	#endregion

	#region IPreferencesClient Implementation
	/// <inheritdoc />
	public async Task<Result<PreferencesDocument>> GetAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			using var response = await http.GetAsync(Route, cancellationToken).ConfigureAwait(false);
			return await ReadAsync(response, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException exception)
		{
			return Result.Failure<PreferencesDocument>(ErrorOf(exception));
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The time limit of the client ran out; a cancel by the caller is not caught.
			return Result.Failure<PreferencesDocument>(AccountErrors.Network());
		}
		catch (JsonException)
		{
			return Result.Failure<PreferencesDocument>(AccountErrors.Server());
		}
	}

	/// <inheritdoc />
	public async Task<Result> SaveAsync(PreferencesDocument document, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(document);
		try
		{
			using var response = await http.PutAsJsonAsync(Route, document, AccountJsonContext.Default.PreferencesDocument, cancellationToken).ConfigureAwait(false);
			return ResultOf(response.StatusCode);
		}
		catch (HttpRequestException exception)
		{
			return Result.Failure(ErrorOf(exception));
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Result.Failure(AccountErrors.Network());
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Interprets the answer of a read.
	/// </summary>
	/// <param name="response">The answer.</param>
	/// <param name="cancellationToken">Cancels the read of the body.</param>
	/// <returns>A task with the preferences, or the failure.</returns>
	private static async Task<Result<PreferencesDocument>> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		switch (response.StatusCode)
		{
			case HttpStatusCode.OK:
				{
					var document = await response.Content.ReadFromJsonAsync(AccountJsonContext.Default.PreferencesDocument, cancellationToken).ConfigureAwait(false);
					return document is null ? Result.Failure<PreferencesDocument>(AccountErrors.Server()) : document;
				}

			case HttpStatusCode.Unauthorized:
				return Result.Failure<PreferencesDocument>(AccountErrors.NotSignedIn());
			default:
				return Result.Failure<PreferencesDocument>(AccountErrors.Server());
		}
	}

	/// <summary>
	/// Interprets the status of a write.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	/// <returns>A success for 204, otherwise the failure for the status.</returns>
	private static Result ResultOf(HttpStatusCode status)
	{
		return status switch
		{
			HttpStatusCode.NoContent => Result.Success(),
			HttpStatusCode.BadRequest => Result.Failure(AccountErrors.Refused()),
			HttpStatusCode.Unauthorized => Result.Failure(AccountErrors.NotSignedIn()),
			_ => Result.Failure(AccountErrors.Server()),
		};
	}

	/// <summary>
	/// Builds the failure for an exception of the HTTP client: a lost session is reported as it is, anything else is a network problem.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <returns>The error.</returns>
	private static Error ErrorOf(HttpRequestException exception) => exception is TokenRefreshException refresh ? refresh.Error : AccountErrors.Network();
	#endregion
}

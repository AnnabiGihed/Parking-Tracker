using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The HTTP implementation of <see cref="IPreferencesApi"/>, in the pattern of <see cref="SessionApiClient"/>: the request is
///              built by <see cref="ApiRequests"/>, the answer is read by <see cref="ApiAnswers"/>, and a call never throws for a status
///              or a network failure; it returns one of the <see cref="AdminApiErrors"/>. The HTTP client carries no retry handler.
/// </summary>
public sealed class PreferencesApiClient : IPreferencesApi
{
	#region Fields
	/// <summary>
	/// The HTTP client, with the base address and the proxy key.
	/// </summary>
	private readonly HttpClient http;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PreferencesApiClient"/> class.
	/// </summary>
	/// <param name="http">The HTTP client, with the base address and the proxy key.</param>
	public PreferencesApiClient(HttpClient http)
	{
		this.http = http;
	}
	#endregion

	#region IPreferencesApi Implementation
	/// <inheritdoc />
	public async Task<Result<PreferencesDocument>> GetAsync(string accessToken, string? visitorAddress, CancellationToken cancellationToken)
	{
		try
		{
			using var request = ApiRequests.Create(HttpMethod.Get, "me/preferences", visitorAddress, accessToken);
			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			return await ApiAnswers.ReadAsync<PreferencesDocument>(response, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
		{
			return AdminApiErrors.Failure<PreferencesDocument>(AdminApiErrors.Unavailable());
		}
	}

	/// <inheritdoc />
	public async Task<Result> SaveLanguageAsync(string accessToken, string language, string? visitorAddress, CancellationToken cancellationToken)
	{
		try
		{
			using var request = ApiRequests.Create(HttpMethod.Put, "me/preferences", visitorAddress, accessToken, new PreferencesDocument(language));
			using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
			return await ApiAnswers.ReadNothingAsync(response, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
		{
			return AdminApiErrors.Failure(AdminApiErrors.Unavailable());
		}
	}
	#endregion
}

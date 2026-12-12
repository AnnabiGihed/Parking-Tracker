using System.Globalization;
using System.Net.Http.Json;
using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The places of the account over <c>/api/v1/me/places</c> (ADR-0043): one command per change, each with the revision of the
///              places document in <c>If-Match</c>, so that a write changes one item and never replaces the list.
/// </summary>
internal sealed class PlacesClient : AccountResourceClient<PlacesDocument>, IPlacesClient
{
	#region Constants
	/// <summary>
	/// The route of the places.
	/// </summary>
	private const string Route = "api/v1/me/places";
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PlacesClient"/> class.
	/// </summary>
	/// <param name="http">The client of the API.</param>
	public PlacesClient(HttpClient http)
		: base(http, Route, AccountResourceJsonContext.Default.PlacesDocument)
	{
	}
	#endregion

	#region IPlacesClient Implementation
	/// <inheritdoc />
	Task<Result<ResourceRead<PlacesDocument>>> IPlacesClient.GetAsync(long? ifNoneMatchRevision, CancellationToken cancellationToken) => GetAsync(ifNoneMatchRevision, cancellationToken);

	/// <inheritdoc />
	public Task<Result<ResourceWrite>> SetShortcutAsync(bool isHome, PlaceDocument place, long revision, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(place);
		return SendAsync(HttpMethod.Put, ShortcutRoute(isHome), place, revision, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<ResourceWrite>> ClearShortcutAsync(bool isHome, long revision, CancellationToken cancellationToken = default)
	{
		return SendAsync(HttpMethod.Delete, ShortcutRoute(isHome), null, revision, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<ResourceWrite>> AddFavouriteAsync(PlaceDocument place, long revision, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(place);
		return SendAsync(HttpMethod.Post, $"{Route}/favourites", place, revision, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<ResourceWrite>> ReplaceFavouriteAsync(Guid id, PlaceDocument place, long revision, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(place);
		return SendAsync(HttpMethod.Put, FavouriteRoute(id), place, revision, cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result<ResourceWrite>> RemoveFavouriteAsync(Guid id, long revision, CancellationToken cancellationToken = default)
	{
		return SendAsync(HttpMethod.Delete, FavouriteRoute(id), null, revision, cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the route of the home or the work place.
	/// </summary>
	/// <param name="isHome">Whether the home place is meant.</param>
	/// <returns>The route.</returns>
	private static string ShortcutRoute(bool isHome) => isHome ? $"{Route}/home" : $"{Route}/work";

	/// <summary>
	/// Builds the route of a favourite.
	/// </summary>
	/// <param name="id">The id of the favourite.</param>
	/// <returns>The route.</returns>
	private static string FavouriteRoute(Guid id) => $"{Route}/favourites/{id.ToString("D", CultureInfo.InvariantCulture)}";

	/// <summary>
	/// Sends one command with the revision of the places document.
	/// </summary>
	/// <param name="method">The method.</param>
	/// <param name="path">The route.</param>
	/// <param name="place">The body, or <see langword="null"/> for a delete.</param>
	/// <param name="revision">The revision of the places document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The outcome, or the failure of the call.</returns>
	private async Task<Result<ResourceWrite>> SendAsync(HttpMethod method, string path, PlaceDocument? place, long revision, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(method, path);
		if (place is not null)
		{
			request.Content = JsonContent.Create(place, AccountResourceJsonContext.Default.PlaceDocument);
		}

		request.Headers.IfMatch.Add(Tag(revision));
		return await SendAsync(request, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}

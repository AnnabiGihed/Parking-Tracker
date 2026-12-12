using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port of the places of the account: <c>GET /api/v1/me/places</c> and one command per change (ADR-0043). Every command carries the
///              revision of the places document (0 for an account without a row) and changes one item on the server's current document.
/// </summary>
public interface IPlacesClient
{
	#region Methods
	/// <summary>
	/// Reads the places.
	/// </summary>
	/// <param name="ifNoneMatchRevision">The revision the phone holds, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceRead<PlacesDocument>>> GetAsync(long? ifNoneMatchRevision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Sets the home or the work place.
	/// </summary>
	/// <param name="isHome"><see langword="true"/> for home, <see langword="false"/> for work.</param>
	/// <param name="place">The place.</param>
	/// <param name="revision">The revision of the places document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> SetShortcutAsync(bool isHome, PlaceDocument place, long revision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Clears the home or the work place.
	/// </summary>
	/// <param name="isHome"><see langword="true"/> for home, <see langword="false"/> for work.</param>
	/// <param name="revision">The revision of the places document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> ClearShortcutAsync(bool isHome, long revision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Adds a favourite; the server creates its id.
	/// </summary>
	/// <param name="place">The place.</param>
	/// <param name="revision">The revision of the places document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, whose <see cref="ResourceWrite.CreatedId"/> is the new id, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> AddFavouriteAsync(PlaceDocument place, long revision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Replaces a favourite.
	/// </summary>
	/// <param name="id">The id of the favourite.</param>
	/// <param name="place">The new place.</param>
	/// <param name="revision">The revision of the places document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> ReplaceFavouriteAsync(Guid id, PlaceDocument place, long revision, CancellationToken cancellationToken = default);

	/// <summary>
	/// Removes a favourite.
	/// </summary>
	/// <param name="id">The id of the favourite.</param>
	/// <param name="revision">The revision of the places document.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the answer, or the failure of the call.</returns>
	Task<Result<ResourceWrite>> RemoveFavouriteAsync(Guid id, long revision, CancellationToken cancellationToken = default);
	#endregion
}

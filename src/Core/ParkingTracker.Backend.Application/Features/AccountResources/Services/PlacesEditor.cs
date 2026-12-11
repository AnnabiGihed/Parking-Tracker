using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Contracts.Features.AccountResources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Applies one <see cref="PlacesChange"/> to the stored places (ADR-0043). It keeps the rules of the document: one home, one
///              work place, at most <see cref="MaximumFavourites"/> favourites, and an identifier that the server creates for each
///              favourite. It is pure apart from the identifier and the clock it is given, so a change never reads or writes anything
///              but the document it is handed. The coordinates were checked before, by the validator of the command.
/// </summary>
public static class PlacesEditor
{
	#region Constants
	/// <summary>
	/// The most favourite places the server keeps.
	/// </summary>
	public const int MaximumFavourites = 50;
	#endregion

	#region Public Methods
	/// <summary>
	/// Applies a change to the stored places.
	/// </summary>
	/// <param name="current">The stored places.</param>
	/// <param name="change">The change.</param>
	/// <param name="now">The moment of the change, recorded for the part that changes.</param>
	/// <param name="newId">The identifier for an added favourite.</param>
	/// <returns>The new places, or a failure when a favourite is missing or the favourites are full.</returns>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static Result<StoredPlaces> Apply(StoredPlaces current, PlacesChange change, DateTimeOffset now, Guid newId)
	{
		ArgumentNullException.ThrowIfNull(current);
		ArgumentNullException.ThrowIfNull(change);
		var places = current.Places;
		return change switch
		{
			PlacesChange.SetHome set => current with { Places = places with { Home = set.Place }, HomeAt = now },
			PlacesChange.ClearHome => current with { Places = places with { Home = null }, HomeAt = null },
			PlacesChange.SetWork set => current with { Places = places with { Work = set.Place }, WorkAt = now },
			PlacesChange.ClearWork => current with { Places = places with { Work = null }, WorkAt = null },
			PlacesChange.AddFavourite add => AddFavourite(current, add.Place, now, newId),
			PlacesChange.ReplaceFavourite replace => ReplaceFavourite(current, replace, now),
			PlacesChange.RemoveFavourite remove => RemoveFavourite(current, remove.Id, now),
			_ => throw new ArgumentOutOfRangeException(nameof(change), "The change is not one of the known changes."),
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Adds a favourite at the end of the list.
	/// </summary>
	/// <param name="current">The stored places.</param>
	/// <param name="place">The new favourite.</param>
	/// <param name="now">The moment of the change.</param>
	/// <param name="newId">The identifier of the favourite.</param>
	/// <returns>The new places, or <see cref="AccountResourceErrors.TooManyFavourites"/>.</returns>
	private static Result<StoredPlaces> AddFavourite(StoredPlaces current, PlaceDocument place, DateTimeOffset now, Guid newId)
	{
		if (current.Places.Favourites.Count >= MaximumFavourites)
		{
			return Result.Failure<StoredPlaces>(AccountResourceErrors.TooManyFavourites, ResultExceptionType.ValidationError);
		}

		var favourite = new FavouriteDocument(newId, place.Label, place.Latitude, place.Longitude, place.AddressText);
		return WithFavourites(current, [.. current.Places.Favourites, favourite], now);
	}

	/// <summary>
	/// Replaces the content of a favourite, keeping its identifier and position.
	/// </summary>
	/// <param name="current">The stored places.</param>
	/// <param name="replace">The change.</param>
	/// <param name="now">The moment of the change.</param>
	/// <returns>The new places, or <see cref="AccountResourceErrors.FavouriteNotFound"/>.</returns>
	private static Result<StoredPlaces> ReplaceFavourite(StoredPlaces current, PlacesChange.ReplaceFavourite replace, DateTimeOffset now)
	{
		var favourites = current.Places.Favourites.ToList();
		var index = favourites.FindIndex(favourite => favourite.Id == replace.Id);
		if (index < 0)
		{
			return Result.Failure<StoredPlaces>(AccountResourceErrors.FavouriteNotFound, ResultExceptionType.NotFound);
		}

		favourites[index] = new FavouriteDocument(replace.Id, replace.Place.Label, replace.Place.Latitude, replace.Place.Longitude, replace.Place.AddressText);
		return WithFavourites(current, favourites, now);
	}

	/// <summary>
	/// Removes a favourite.
	/// </summary>
	/// <param name="current">The stored places.</param>
	/// <param name="id">The identifier of the favourite.</param>
	/// <param name="now">The moment of the change.</param>
	/// <returns>The new places, or <see cref="AccountResourceErrors.FavouriteNotFound"/>.</returns>
	private static Result<StoredPlaces> RemoveFavourite(StoredPlaces current, Guid id, DateTimeOffset now)
	{
		var favourites = current.Places.Favourites.Where(favourite => favourite.Id != id).ToList();
		return favourites.Count == current.Places.Favourites.Count
			? Result.Failure<StoredPlaces>(AccountResourceErrors.FavouriteNotFound, ResultExceptionType.NotFound)
			: WithFavourites(current, favourites, now);
	}

	/// <summary>
	/// Builds the places with another list of favourites.
	/// </summary>
	/// <param name="current">The stored places.</param>
	/// <param name="favourites">The new favourites.</param>
	/// <param name="now">The moment of the change.</param>
	/// <returns>The new places.</returns>
	private static StoredPlaces WithFavourites(StoredPlaces current, IReadOnlyList<FavouriteDocument> favourites, DateTimeOffset now)
	{
		return current with { Places = current.Places with { Favourites = favourites }, FavouritesAt = now };
	}
	#endregion
}

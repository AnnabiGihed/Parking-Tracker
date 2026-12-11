using System.Globalization;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of reading and writing the account resources (ADR-0043): the card, the places and the parking session. One
///              error for every cause of a refused decryption, so nothing tells which check failed.
/// </summary>
public static class AccountResourceErrors
{
	#region Static Instances
	/// <summary>
	/// The stored resource cannot be read: it is not the document that was stored for this purpose, account and revision.
	/// </summary>
	public static readonly Error Unreadable = new("AccountResource.Unreadable", "The stored resource cannot be read.");

	/// <summary>
	/// The account has no such resource yet.
	/// </summary>
	public static readonly Error NotFound = new("AccountResource.NotFound", "The account has no such resource yet.");

	/// <summary>
	/// The write is not based on what is stored: a create found a row, a replacement names another revision, or another write won the save.
	/// </summary>
	public static readonly Error PreconditionFailed = new("AccountResource.PreconditionFailed", "The stored resource is not the one the write is based on.");

	/// <summary>
	/// The document, as it is stored, is larger than a resource may be.
	/// </summary>
	public static readonly Error TooLarge = new("AccountResource.TooLarge", "The document is too large.");

	/// <summary>
	/// The favourite to change or remove is not in the places.
	/// </summary>
	public static readonly Error FavouriteNotFound = new("Places.Favourite.NotFound", "The favourite place was not found.");

	/// <summary>
	/// The places already hold the most favourites.
	/// </summary>
	public static readonly Error TooManyFavourites = new("Places.Favourites.TooMany", string.Create(CultureInfo.InvariantCulture, $"You can save at most {PlacesEditor.MaximumFavourites} favourite places."));

	/// <summary>
	/// The parking session to change does not exist.
	/// </summary>
	public static readonly Error SessionNotFound = new("ParkingSession.NotFound", "The account has no parking session.");

	/// <summary>
	/// The timer ends at or before the moment the car was parked.
	/// </summary>
	public static readonly Error TimerNotAfterParked = new("ParkingSession.Timer.NotAfterParked", "The timer must end after the car was parked.");
	#endregion
}

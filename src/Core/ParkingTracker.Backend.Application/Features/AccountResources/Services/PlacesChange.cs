using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One change of the places of an account (ADR-0043): set or remove the home or the work place, add a favourite, or replace or
///              remove a favourite. A write carries one change and the server applies it on the current document, so a write never replaces
///              the list. The closed set of changes is the nested records.
/// </summary>
public abstract record PlacesChange
{
	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Sets the home, replacing the one that is there.
	/// </summary>
	/// <param name="Place">The new home.</param>
	public sealed record SetHome(PlaceDocument Place) : PlacesChange;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Removes the home.
	/// </summary>
	public sealed record ClearHome : PlacesChange;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Sets the work place, replacing the one that is there.
	/// </summary>
	/// <param name="Place">The new work place.</param>
	public sealed record SetWork(PlaceDocument Place) : PlacesChange;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Removes the work place.
	/// </summary>
	public sealed record ClearWork : PlacesChange;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Adds a favourite; the server creates its identifier.
	/// </summary>
	/// <param name="Place">The new favourite.</param>
	public sealed record AddFavourite(PlaceDocument Place) : PlacesChange;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Replaces one favourite, keeping its identifier and its position.
	/// </summary>
	/// <param name="Id">The identifier of the favourite.</param>
	/// <param name="Place">The new content.</param>
	public sealed record ReplaceFavourite(Guid Id, PlaceDocument Place) : PlacesChange;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Removes one favourite.
	/// </summary>
	/// <param name="Id">The identifier of the favourite.</param>
	public sealed record RemoveFavourite(Guid Id) : PlacesChange;
	#endregion
}

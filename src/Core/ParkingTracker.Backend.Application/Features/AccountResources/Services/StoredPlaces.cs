using ParkingTracker.Contracts.Features.AccountResources;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The plain document that is encrypted into <c>account_places</c>: the places and the moment each part was last changed.
///              The moments are set by the server on a write, and by the split from the profile sections, so an old app that still
///              reads the composed profile merges each section with the right time.
/// </summary>
/// <param name="Places">The places.</param>
/// <param name="HomeAt">When the home was last changed, or <see langword="null"/> when it is not set.</param>
/// <param name="WorkAt">When the work place was last changed, or <see langword="null"/> when it is not set.</param>
/// <param name="FavouritesAt">When the favourites were last changed, or <see langword="null"/> when they never were.</param>
public sealed record StoredPlaces(PlacesDocument Places, DateTimeOffset? HomeAt, DateTimeOffset? WorkAt, DateTimeOffset? FavouritesAt)
{
	#region Static Instances
	/// <summary>
	/// The places of an account without a row: nothing set.
	/// </summary>
	public static readonly StoredPlaces Empty = new(new PlacesDocument(null, null, []), null, null, null);
	#endregion
}

using System.Security.Cryptography;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Profiles;

namespace ParkingTracker.Backend.Application.Features.Accounts.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps between the profile document that old apps read and write (ADR-0032) and the account resources that replaced its
///              sections (ADR-0043): it composes the document from the card and the places, and splits a document into them. The vehicle
///              has no resource yet, so the composed document takes it from the profile payload while that is kept. A section whose
///              moment is not known gets the Unix epoch, so any real change of an old app wins the merge over it. It holds no state.
/// </summary>
public static class ProfileComposer
{
	#region Public Methods
	/// <summary>
	/// Composes the profile document from the resources.
	/// </summary>
	/// <param name="card">The stored card, or <see langword="null"/> when the account has none.</param>
	/// <param name="places">The stored places, or <see langword="null"/> when the account has none.</param>
	/// <param name="kept">The document of the profile payload while it is kept, or <see langword="null"/>; it supplies the vehicle and the moment of the favourites when the places have none.</param>
	/// <returns>The document, with no cleared sections.</returns>
	public static ProfileDocument Compose(StoredCard? card, StoredPlaces? places, ProfileDocument? kept)
	{
		var stored = places ?? StoredPlaces.Empty;
		var favouritesAt = stored.FavouritesAt ?? kept?.Favourites.UpdatedAt ?? DateTimeOffset.UnixEpoch;
		var favourites = new ProfileFavouritesSection(
			favouritesAt,
			[.. stored.Places.Favourites.Select(favourite => new ProfileFavouritePlace(favourite.Label, favourite.Latitude, favourite.Longitude, favourite.AddressText))]);
		return new ProfileDocument(
			ProfileDocument.SupportedSchemaVersion,
			Section(stored.Places.Home, stored.HomeAt),
			Section(stored.Places.Work, stored.WorkAt),
			favourites,
			kept?.Vehicle,
			card is null ? null : ToSection(card),
			kept?.Cleared?.Vehicle is { } clearedVehicle ? new ProfileClearedSections(null, null, clearedVehicle, null) : null);
	}

	/// <summary>
	/// Builds the revision of a composed profile from the revisions of the three rows it is made of. It is a hash and not a sum, so two
	/// different combinations do not meet in one value (a sum of 1 + 2 and 2 + 1 is the same); it is stable across processes, positive,
	/// and changes whenever one of the three does, because every revision only rises.
	/// </summary>
	/// <param name="profile">The revision of the profile row.</param>
	/// <param name="card">The revision of the card row, 0 for none.</param>
	/// <param name="places">The revision of the places row, 0 for none.</param>
	/// <returns>A positive revision for the entity tag.</returns>
	public static long ComposeRevision(long profile, long card, long places)
	{
		Span<byte> bytes = stackalloc byte[3 * sizeof(long)];
		BitConverter.TryWriteBytes(bytes[..sizeof(long)], profile);
		BitConverter.TryWriteBytes(bytes.Slice(sizeof(long), sizeof(long)), card);
		BitConverter.TryWriteBytes(bytes.Slice(2 * sizeof(long), sizeof(long)), places);
		var hash = SHA256.HashData(bytes);
		return (BitConverter.ToInt64(hash, 0) & long.MaxValue) | 1;
	}

	/// <summary>
	/// Reads the card section of a profile document as a stored card.
	/// </summary>
	/// <param name="section">The section.</param>
	/// <returns>The stored card.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
	public static StoredCard ToStoredCard(ProfileCardSection section)
	{
		ArgumentNullException.ThrowIfNull(section);
		var card = new CardDocument(section.Municipality, section.Sector, section.ValidFrom, section.ValidTo, section.Tolerances, section.Mailles, section.Lims, section.Number, section.Plate);
		return new StoredCard(card, section.UpdatedAt);
	}

	/// <summary>
	/// Reads a place section of a profile document as a place.
	/// </summary>
	/// <param name="section">The section.</param>
	/// <returns>The place.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
	public static PlaceDocument ToPlace(ProfilePlaceSection section)
	{
		ArgumentNullException.ThrowIfNull(section);
		return new PlaceDocument(section.Label, section.Latitude, section.Longitude, section.AddressText);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes a place as a section of the profile document.
	/// </summary>
	/// <param name="place">The place, or <see langword="null"/>.</param>
	/// <param name="at">When it was last changed.</param>
	/// <returns>The section, or <see langword="null"/> when there is no place.</returns>
	private static ProfilePlaceSection? Section(PlaceDocument? place, DateTimeOffset? at)
	{
		return place is null ? null : new ProfilePlaceSection(place.Label, place.Latitude, place.Longitude, place.AddressText, at ?? DateTimeOffset.UnixEpoch);
	}

	/// <summary>
	/// Writes a stored card as the card section of the profile document.
	/// </summary>
	/// <param name="stored">The stored card.</param>
	/// <returns>The section.</returns>
	private static ProfileCardSection ToSection(StoredCard stored)
	{
		var card = stored.Card;
		return new ProfileCardSection(card.Municipality, card.Sector, card.ValidFrom, card.ValidTo, card.Tolerances, card.Mailles, card.Lims, card.Number, card.Plate, stored.UpdatedAt);
	}
	#endregion
}

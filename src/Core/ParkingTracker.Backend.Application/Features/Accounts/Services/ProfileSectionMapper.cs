using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Contracts.Features.Profiles;

namespace ParkingTracker.Backend.Application.Features.Accounts.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Maps the sections of the old profile document (ADR-0032) to the documents of the account resources that replaced them
///              (ADR-0043), for the move of a profile into its resources: the card section becomes the stored card and a place section the
///              place of the places document. It holds no state. The composition of a document from the resources went with
///              <c>/me/profile</c>.
/// </summary>
public static class ProfileSectionMapper
{
	#region Public Methods
	/// <summary>
	/// Maps the card section of a profile document to the stored card, with the moment of the section.
	/// </summary>
	/// <param name="section">The card section.</param>
	/// <returns>The stored card.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
	public static StoredCard ToStoredCard(ProfileCardSection section)
	{
		ArgumentNullException.ThrowIfNull(section);
		var card = new CardDocument(section.Municipality, section.Sector, section.ValidFrom, section.ValidTo, section.Tolerances, section.Mailles, section.Lims, section.Number, section.Plate);
		return new StoredCard(card, section.UpdatedAt);
	}

	/// <summary>
	/// Maps a place section of a profile document to the place of the places document.
	/// </summary>
	/// <param name="section">The place section (home or work).</param>
	/// <returns>The place.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="section"/> is <see langword="null"/>.</exception>
	public static PlaceDocument ToPlace(ProfilePlaceSection section)
	{
		ArgumentNullException.ThrowIfNull(section);
		return new PlaceDocument(section.Label, section.Latitude, section.Longitude, section.AddressText);
	}
	#endregion
}

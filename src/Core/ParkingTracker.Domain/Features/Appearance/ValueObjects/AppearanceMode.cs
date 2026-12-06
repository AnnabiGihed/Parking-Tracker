namespace ParkingTracker.Domain.Features.Appearance.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Which colour scheme the user chose for the screens: the one of the phone, or light or dark whatever the phone uses.
/// </summary>
public enum AppearanceMode
{
	/// <summary>
	/// The scheme the phone is set to (the default).
	/// </summary>
	FollowPhone,

	/// <summary>
	/// Always the light scheme.
	/// </summary>
	Light,

	/// <summary>
	/// Always the dark scheme.
	/// </summary>
	Dark,
}

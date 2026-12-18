namespace ParkingTracker.Domain.Features.Vehicles.ValueObjects.Makes;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The stable code of the make for a vehicle whose make is not in the curated makes. The curated makes themselves are
///              reference data that the server seeds and publishes (ADR-0042, ADR-0043), not a list in the code; only this code is
///              fixed, because the phone adds the entry "Other" itself, in the language of the screen, and the server accepts it
///              whatever it has published. A code is never renamed or removed once released, because the account stores it.
/// </summary>
public static class VehicleMakes
{
	#region Constants
	/// <summary>
	/// The code of the make for a vehicle whose make is not listed.
	/// </summary>
	public const string Other = "other";
	#endregion
}

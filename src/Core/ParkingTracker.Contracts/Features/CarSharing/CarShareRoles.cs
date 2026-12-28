namespace ParkingTracker.Contracts.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The roles of <see cref="CarShareResponse"/>.
/// </summary>
public static class CarShareRoles
{
	#region Constants
	/// <summary>
	/// The car is not shared.
	/// </summary>
	public const string None = "None"; // not-user-text: contract value

	/// <summary>
	/// The account shares its car with a second person.
	/// </summary>
	public const string Owner = "Owner"; // not-user-text: contract value

	/// <summary>
	/// The account uses another account's car.
	/// </summary>
	public const string Member = "Member"; // not-user-text: contract value
	#endregion
}

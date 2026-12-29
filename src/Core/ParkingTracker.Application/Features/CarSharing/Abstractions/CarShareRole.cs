namespace ParkingTracker.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Whether the account shares a car, and which side it is on (ADR-0058).
/// </summary>
public enum CarShareRole
{
	/// <summary>
	/// Nobody else uses the car of this account, and this account uses its own.
	/// </summary>
	None = 0,

	/// <summary>
	/// A second account uses the car of this account.
	/// </summary>
	Owner = 1,

	/// <summary>
	/// This account uses the car of another account.
	/// </summary>
	Member = 2,
}

namespace ParkingTracker.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The codes of the failures of the shared car that the app tells apart: the server's own, and two for a server that asks to
///              wait or cannot answer.
/// </summary>
public static class CarShareFailures
{
	#region Constants
	/// <summary>
	/// The code is unknown, was used or has expired.
	/// </summary>
	public const string CodeInvalid = "CarShare.CodeInvalid"; // not-user-text: contract value

	/// <summary>
	/// The code is the account's own.
	/// </summary>
	public const string OwnCode = "CarShare.OwnCode"; // not-user-text: contract value

	/// <summary>
	/// Somebody already uses the account's car.
	/// </summary>
	public const string AlreadyShared = "CarShare.AlreadyShared"; // not-user-text: contract value

	/// <summary>
	/// The account uses another car, so it cannot offer its own.
	/// </summary>
	public const string MemberCannotShare = "CarShare.MemberCannotShare"; // not-user-text: contract value

	/// <summary>
	/// The account already uses another car.
	/// </summary>
	public const string AlreadyMember = "CarShare.AlreadyMember"; // not-user-text: contract value

	/// <summary>
	/// The account shares its own car, so it cannot join another.
	/// </summary>
	public const string OwnerCannotJoin = "CarShare.OwnerCannotJoin"; // not-user-text: contract value

	/// <summary>
	/// The account still has a parked car of its own.
	/// </summary>
	public const string CarStillSaved = "CarShare.CarStillSaved"; // not-user-text: contract value

	/// <summary>
	/// Sharing is switched off on the server.
	/// </summary>
	public const string SwitchedOff = "CarShare.SwitchedOff"; // not-user-text: contract value

	/// <summary>
	/// Too many requests.
	/// </summary>
	public const string TooManyRequests = "CarShare.TooManyRequests"; // not-user-text: a code of the app

	/// <summary>
	/// The server cannot answer now.
	/// </summary>
	public const string Unavailable = "CarShare.Unavailable"; // not-user-text: a code of the app
	#endregion
}

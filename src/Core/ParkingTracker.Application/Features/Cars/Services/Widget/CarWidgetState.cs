namespace ParkingTracker.Application.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The closed set of things the home screen widget can say (ADR-0057).
/// </summary>
public enum CarWidgetState
{
	/// <summary>
	/// Nobody is signed in.
	/// </summary>
	SignedOut,

	/// <summary>
	/// No car is parked.
	/// </summary>
	NoCar,

	/// <summary>
	/// The car or the answer for its place could not be read, so nothing is said about paying.
	/// </summary>
	Unavailable,

	/// <summary>
	/// A car is parked and the app knows what applies there.
	/// </summary>
	Parked,
}

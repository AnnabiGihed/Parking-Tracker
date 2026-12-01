namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : How closely the background service of the parking alerts follows the position (ADR-0033).
/// </summary>
public enum ParkingTrackingMode
{
	/// <summary>
	/// No position is asked for (or only a low-power one when activity recognition is not allowed): the phone is not on a car trip.
	/// </summary>
	Idle,

	/// <summary>
	/// High-accuracy positions every 2 seconds and a look for a parking every 15 seconds: a car trip is likely or going on.
	/// </summary>
	Active,
}

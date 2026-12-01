namespace ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : What the parking detector knows at one moment, for the logs and the debug hooks: whether the trip is confirmed and how
///              far it got, how long the phone has been still, how old the last fix is, and what the detector still waits for.
/// </summary>
/// <param name="TripConfirmed">Whether the current trip is confirmed.</param>
/// <param name="DrivingSeconds">The time at driving speed collected for the trip, in seconds.</param>
/// <param name="DistanceFromAnchorMetres">The distance of the last fix from where the trip began, or <see langword="null"/> when unknown.</param>
/// <param name="StillAnchorAgeSeconds">How long the phone has stayed within the still radius, from the anchor to the last fix, in seconds.</param>
/// <param name="LastFixAgeSeconds">The age of the last good fix, or <see langword="null"/> when there is none.</param>
/// <param name="LastFixAccuracyMetres">The accuracy of the last good fix, or <see langword="null"/> when there is none.</param>
/// <param name="CooldownRemainingSeconds">How long a report is still held back, in seconds; 0 when it is not.</param>
/// <param name="InVehicle">Whether an in-vehicle transition was entered and not left since.</param>
/// <param name="Waiting">In words, what the detector waits for before it reports a parking.</param>
public sealed record ParkingDetectorSnapshot(
	bool TripConfirmed,
	double DrivingSeconds,
	double? DistanceFromAnchorMetres,
	double? StillAnchorAgeSeconds,
	double? LastFixAgeSeconds,
	double? LastFixAccuracyMetres,
	double CooldownRemainingSeconds,
	bool InVehicle,
	string Waiting);

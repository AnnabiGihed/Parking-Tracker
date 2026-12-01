namespace ParkingTracker.ViewModels.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : What the <c>ptTest.parkingState</c> hook returns: the mode of the background service and what the parking detector
///              knows, so that a run on the emulator or a phone says why a parking was or was not reported.
/// </summary>
/// <param name="Mode">The mode of the background service: <c>Idle</c> or <c>Active</c>.</param>
/// <param name="TripConfirmed">Whether the current trip is confirmed.</param>
/// <param name="DrivingSeconds">The time at driving speed collected for the trip, in seconds.</param>
/// <param name="DistanceFromAnchorMetres">The distance of the last fix from where the trip began, or <see langword="null"/>.</param>
/// <param name="StillAnchorAgeSeconds">How long the phone has stayed at one place, in seconds, or <see langword="null"/>.</param>
/// <param name="LastFixAgeSeconds">The age of the last good fix, or <see langword="null"/> when there is none.</param>
/// <param name="LastFixAccuracyMetres">The accuracy of the last good fix, or <see langword="null"/> when there is none.</param>
/// <param name="CooldownRemainingSeconds">How long a report is still held back, in seconds.</param>
/// <param name="InVehicle">Whether an in-vehicle transition was entered and not left since.</param>
/// <param name="Waiting">In words, what the detector waits for.</param>
public sealed record ParkingStateAnswer(
	string Mode,
	bool TripConfirmed,
	double DrivingSeconds,
	double? DistanceFromAnchorMetres,
	double? StillAnchorAgeSeconds,
	double? LastFixAgeSeconds,
	double? LastFixAccuracyMetres,
	double CooldownRemainingSeconds,
	bool InVehicle,
	string Waiting);

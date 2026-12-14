namespace ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the parking detection knows at one moment, as the input of <c>MobilityStateRule</c>: the facts of the detector, the
///              saved car and the kind of the vehicle of the trip. It is a plain bundle of facts, so the rule stays pure and testable.
/// </summary>
/// <param name="HasEvidence">Whether a fix or an activity transition was seen since the service started.</param>
/// <param name="HasSavedCar">Whether a car is saved.</param>
/// <param name="IsTripConfirmed">Whether the detector confirmed the current trip.</param>
/// <param name="IsInVehicle">Whether an in-vehicle transition was entered and not left.</param>
/// <param name="HasTripAttempt">Whether a trip is being attempted: it has a start, or waits for one, but is not confirmed yet.</param>
/// <param name="Kind">The kind of the vehicle of the current trip.</param>
public readonly record struct MobilityFacts(
	bool HasEvidence,
	bool HasSavedCar,
	bool IsTripConfirmed,
	bool IsInVehicle,
	bool HasTripAttempt,
	VehicleKind Kind);

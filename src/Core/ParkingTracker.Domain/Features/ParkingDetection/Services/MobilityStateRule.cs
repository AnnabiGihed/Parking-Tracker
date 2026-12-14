using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

namespace ParkingTracker.Domain.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Derives the <see cref="MobilityState"/> from <see cref="MobilityFacts"/> (T9, ADR-0046). Pure and without state, so no
///              second state machine duplicates <see cref="ParkingDetector"/>: the first matching row wins. Unknown while nothing was
///              seen and no car is saved; Riding or Driving for a confirmed trip, by the kind of the vehicle; Starting while a
///              vehicle trip may begin; Parked when a car is saved; else Walking.
/// </summary>
public static class MobilityStateRule
{
	#region Public Methods
	/// <summary>
	/// Decides the state.
	/// </summary>
	/// <param name="facts">What the detection knows now.</param>
	/// <returns>The state that the facts describe.</returns>
	public static MobilityState Decide(MobilityFacts facts)
	{
		if (!facts.HasEvidence && !facts.HasSavedCar)
		{
			return MobilityState.Unknown;
		}

		if (facts.IsTripConfirmed)
		{
			return facts.Kind == VehicleKind.Other ? MobilityState.Riding : MobilityState.Driving;
		}

		if (facts.IsInVehicle || facts.HasTripAttempt)
		{
			return MobilityState.Starting;
		}

		return facts.HasSavedCar ? MobilityState.Parked : MobilityState.Walking;
	}
	#endregion
}

using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parked car and the timer as the phone holds them in memory. The timer can exist without a car (the test hook starts one); it is
///              then never written to the server, which keeps a timer only inside a session.
/// </summary>
/// <param name="Car">The parked car, or <see langword="null"/> when none is saved.</param>
/// <param name="Timer">The running timer, or <see langword="null"/> when none runs.</param>
internal sealed record SessionState(ParkedCar? Car, ParkingTimer? Timer)
{
	#region Static Instances
	/// <summary>
	/// No car and no timer.
	/// </summary>
	public static readonly SessionState Empty = new(null, null);
	#endregion
}

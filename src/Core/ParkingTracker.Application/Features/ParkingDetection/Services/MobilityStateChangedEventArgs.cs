using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;

namespace ParkingTracker.Application.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The data of <see cref="ParkingWatcher.StateChanged"/>: the state before, the state after and what made the watcher notice.
/// </summary>
public sealed class MobilityStateChangedEventArgs : EventArgs
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="MobilityStateChangedEventArgs"/> class.
	/// </summary>
	/// <param name="from">The state before.</param>
	/// <param name="to">The state after.</param>
	/// <param name="trigger">What made the watcher evaluate the state.</param>
	public MobilityStateChangedEventArgs(MobilityState from, MobilityState to, MobilityTrigger trigger)
	{
		From = from;
		To = to;
		Trigger = trigger;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the state before the change.
	/// </summary>
	public MobilityState From { get; }

	/// <summary>
	/// Gets the state after the change.
	/// </summary>
	public MobilityState To { get; }

	/// <summary>
	/// Gets what made the watcher evaluate the state.
	/// </summary>
	public MobilityTrigger Trigger { get; }
	#endregion
}

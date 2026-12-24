using ParkingTracker.Domain.Features.Zones.ValueObjects;

namespace ParkingTracker.Application.Features.CarParks.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the published car parks of the whole region in memory (ADR-0055), so that a parking is handled without waiting for
///              the network, and so that asking for them never tells the server where a phone is.
/// </summary>
public interface ICarParkDirectory
{
	#region Properties
	/// <summary>
	/// Gets the last complete list; empty until the first one was read.
	/// </summary>
	IReadOnlyList<CarPark> CarParks { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Starts reading the list now and then once a day, until <see cref="StopReading"/>. Calling it again while it runs does nothing.
	/// </summary>
	void StartReading();

	/// <summary>
	/// Ends the reading and keeps the last complete list.
	/// </summary>
	void StopReading();
	#endregion
}

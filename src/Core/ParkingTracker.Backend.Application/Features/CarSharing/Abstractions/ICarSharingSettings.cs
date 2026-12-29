namespace ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the setting that switches the shared car on (ADR-0058).
/// </summary>
public interface ICarSharingSettings
{
	#region Properties
	/// <summary>
	/// Gets a value indicating whether a car can be shared. Off, every account works on its own car; a share that exists stays, only its
	/// owner sees it, and either of the two can stop it.
	/// </summary>
	bool Enabled { get; }
	#endregion
}

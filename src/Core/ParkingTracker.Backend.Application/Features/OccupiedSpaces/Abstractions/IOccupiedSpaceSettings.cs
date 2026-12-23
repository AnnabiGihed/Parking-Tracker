namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The switch of the occupied spaces (ADR-0054) as the use cases read it. The host binds it from its configuration.
/// </summary>
public interface IOccupiedSpaceSettings
{
	#region Properties
	/// <summary>
	/// Gets a value indicating whether the server takes spaces and shows them; <see langword="false"/> until the owner switches it on.
	/// </summary>
	bool Enabled { get; }
	#endregion
}

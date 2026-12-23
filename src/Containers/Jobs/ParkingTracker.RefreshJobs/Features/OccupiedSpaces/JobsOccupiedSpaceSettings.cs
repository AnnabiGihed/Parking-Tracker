using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;

namespace ParkingTracker.RefreshJobs.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The switch of the occupied spaces in the jobs host, which never takes or shows one: the application registers the handlers of
///              every feature in each host, so the port must exist here, and "off" is the only value that is true for this host.
/// </summary>
public sealed class JobsOccupiedSpaceSettings : IOccupiedSpaceSettings
{
	#region IOccupiedSpaceSettings Implementation
	/// <inheritdoc />
	public bool Enabled => false;
	#endregion
}

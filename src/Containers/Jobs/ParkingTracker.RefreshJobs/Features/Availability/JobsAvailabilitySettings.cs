using ParkingTracker.Backend.Application.Features.Availability.Abstractions;

namespace ParkingTracker.RefreshJobs.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The availability settings of the jobs host, which never takes an event or publishes a state: the application registers the
///              handlers of every feature in each host, so the ports they need must exist here, and "off" is the only value that is true
///              for this host.
/// </summary>
public sealed class JobsAvailabilitySettings : IAvailabilitySettings
{
	#region IAvailabilitySettings Implementation
	/// <inheritdoc />
	public bool Enabled => false;

	/// <inheritdoc />
	public Version MinimumAppVersion { get; } = new(0, 0, 0);
	#endregion
}
